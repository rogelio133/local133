using Local133.Domain.Common;

namespace Local133.Domain.Subscriptions;

/// <summary>
/// Si el vendedor puede comprar hoy un plan (<see cref="PurchaseWindow.For"/>, 2026-11-28).
/// </summary>
/// <param name="IsOpen">La ventana de compra está abierta: puede comprar cualquier plan.</param>
/// <param name="OpensOn">Día (en México) en que abre la ventana; <c>null</c> si ya está abierta.</param>
/// <param name="CanUpgradeToPro">Puede comprar Pro aunque la ventana esté cerrada: tiene Básico (en curso o por delante) que no es anual.</param>
/// <param name="IsFirstPurchase">Nunca ha pagado: el botón de «Mi plan» dice «Adquirir plan» en lugar de «Renovar plan».</param>
public sealed record PurchaseAvailability(bool IsOpen, DateOnly? OpensOn, bool CanUpgradeToPro, bool IsFirstPurchase)
{
    /// <summary>Puede comprar <paramref name="plan"/> hoy.</summary>
    public bool Allows(SubscriptionPlan plan) => IsOpen || (plan == SubscriptionPlan.Pro && CanUpgradeToPro);
}

/// <summary>
/// Ventana de compra (2026-11-28): con un plan vigente no se compra cuando sea, solo al acercarse el vencimiento.
/// <list type="bullet">
/// <item>Antes de la prueba (onboarding, ajustes 2026-11-30): siempre. Lo pagado espera a la prueba, que sigue
/// empezando con el primer cobro, y se encadena al terminarla (<c>TrialStarter</c>).</item>
/// <item>En la prueba sin nada pagado por delante, en la gracia y vencido: siempre.</item>
/// <item>Con plan vigente (o la prueba con un pago por delante): desde <see cref="SubscriptionReminders.AnnualNoticeDays"/>
/// días antes del último día de la cadena si el último pago fue anual, y si no desde
/// <see cref="SubscriptionReminders.UpcomingDays"/> días antes (1 mes, días regalados o de transición). Son las mismas
/// ventanas de los avisos de renovar.</item>
/// <item>Excepción: con Básico que no es anual se puede subir a Pro en cualquier momento (sus días de Básico se vuelven
/// Pro 1 a 1, <see cref="Subscription.ConvertBasicToPro"/>). Con Básico anual, solo en su ventana.</item>
/// </list>
/// «Anual» es el paquete del último pago (<see cref="Subscription.LastPackage"/>): los días de premio que se encadenan
/// después no lo cambian. Lo revisa el checkout antes de crear un cargo; el abono de un link pagado no la revisa.
/// </summary>
public static class PurchaseWindow
{
    public static PurchaseAvailability For(Subscription subscription, PlanStatus status, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(status);
        var firstPurchase = subscription.LastPlan is null;
        switch (status.Tier)
        {
            case PlanTier.Onboarding:
                return new PurchaseAvailability(true, null, true, true);
            case PlanTier.Grace or PlanTier.Expired:
                return new PurchaseAvailability(true, null, true, firstPurchase);
            case PlanTier.Trial when !subscription.Periods.Any(p => p.Kind == SubscriptionPeriodKind.Paid && p.EndsAt > now):
                return new PurchaseAvailability(true, null, true, firstPurchase);
        }

        if (status.LastActiveDay is not { } lastDay)
        {
            return new PurchaseAvailability(true, null, true, firstPurchase);
        }

        var annual = subscription.LastPackage == SubscriptionPackage.Annual;
        var opensOn = lastDay.AddDays(-WindowDaysFor(annual));
        var open = MexicoTime.Today(now) >= opensOn;
        // Básico en curso o por delante (también el que pagó en la prueba), si no es anual.
        var upgrade = !annual && subscription.BasicTimeAhead(now) > TimeSpan.Zero;
        return new PurchaseAvailability(open, open ? null : opensOn, open || upgrade, firstPurchase);
    }

    /// <summary>Días antes del último día en que abre la ventana: 15 en el anual, 3 en lo demás.</summary>
    public static int WindowDaysFor(bool annual) =>
        annual ? SubscriptionReminders.AnnualNoticeDays : SubscriptionReminders.UpcomingDays;
}
