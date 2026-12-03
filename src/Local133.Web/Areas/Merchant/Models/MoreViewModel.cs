using Local133.Application.Subscriptions;
using Local133.Domain.Subscriptions;

namespace Local133.Web.Areas.Merchant.Models;

/// <summary>
/// «Más» (/app/mas, ajustes 2026-12-02): la etiqueta de «Mi plan» y los días de premio de «Invita y gana». Solo el dueño
/// la llena; el vendedor adicional (8.6) no ve ninguna de las dos (<see cref="Seller"/>).
/// </summary>
/// <param name="PlanLabel">Etiqueta junto a «Mi plan» («Prueba Pro», «Básico», «Pro», «Vencido»); nula en el onboarding.</param>
/// <param name="PlanBadgeClass">Clase de aviso de la etiqueta: <c>text-bg-warning</c> en la gracia, <c>text-bg-danger</c> si venció.</param>
/// <param name="ReferralRewardDays">Días de premio por invitado (<c>SystemSettings.ReferralRewardDays</c>); 0 no se pinta.</param>
public sealed record MoreViewModel(string? PlanLabel, string? PlanBadgeClass, int ReferralRewardDays)
{
    /// <summary>Vendedor adicional: sin plan ni premio (no se consultan).</summary>
    public static readonly MoreViewModel Seller = new(null, null, 0);

    /// <summary>«10 días de premio por invitado» o «1 día de premio por invitado».</summary>
    public string RewardAriaLabel => $"{ReferralRow.DaysText(ReferralRewardDays)} de premio por invitado";

    public static MoreViewModel For(MerchantPlan plan, int referralRewardDays)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var (label, badgeClass) = plan.Tier switch
        {
            PlanTier.Onboarding => (null, null),
            PlanTier.Trial => ("Prueba Pro", null),
            PlanTier.Basic => (SubscriptionPlan.Basic.Label(), null),
            PlanTier.Pro => (SubscriptionPlan.Pro.Label(), null),
            // En la gracia conserva el plan que pagó; el aviso lo da el color (y el banner del layout).
            PlanTier.Grace => (plan.Plan?.Label(), "text-bg-warning"),
            PlanTier.Expired => ("Vencido", "text-bg-danger"),
            _ => ((string?)null, (string?)null),
        };
        return new MoreViewModel(label, badgeClass, referralRewardDays);
    }
}

/// <summary>Un renglón liga de «Más» (parcial <c>Home/_MoreRow</c>).</summary>
/// <param name="Href">Ruta de la app (<c>~/app/…</c>).</param>
/// <param name="Icon">Clave del ícono de <c>Home/_MoreIcon</c>.</param>
/// <param name="DataAttribute">Atributo sin valor que usan las pruebas (<c>data-more-profile</c>…).</param>
public sealed record MoreRowViewModel(
    string Href, string Icon, string Title, string Text, string DataAttribute, string? Badge = null, string? BadgeClass = null);
