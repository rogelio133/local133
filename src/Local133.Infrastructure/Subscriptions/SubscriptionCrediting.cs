using System.Globalization;
using Local133.Application.Admin.Alerts;
using Local133.Application.Subscriptions;
using Local133.Domain.Settings;
using Local133.Domain.Subscriptions;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.Subscriptions;

/// <summary>Lo que dejó un abono, para avisar después del commit.</summary>
/// <param name="Manual">Lo abonó el admin a mano (6.2): no se avisa a los admins (A7, 9.6).</param>
internal sealed record SubscriptionCredit(
    SubscriptionPaymentResult.Credited Result,
    SubscriptionPaymentCredited Payment,
    ReferralQualification? Referral,
    bool Manual = false);

/// <summary>Lo que hizo <see cref="SubscriptionCrediting.ApplyAsync"/> con un cargo pagado.</summary>
internal sealed record AppliedCharge(SubscriptionPeriod Period, BasicToProConversion? Conversion, int? FounderNumber);

/// <summary>
/// Abono de un cargo de la suscripción, compartido por el webhook y la conciliación
/// (<see cref="SubscriptionPaymentRecorder"/>) y por el abono manual del admin (6.2): marca el cargo pagado, asigna el
/// lugar de fundador si quedan, convierte a Pro el Básico que tenga por delante si el pedido es de Pro (5.15), encadena
/// el periodo del plan del cargo desde el momento del pago, congela el anual y califica al referido.
/// Si el vendedor todavía no tiene suscripción (pagó antes de su primer cobro, ajustes 2026-11-30), el cargo queda
/// pagado sin periodo ni fundador: <see cref="TrialStarter"/> lo aplica con <see cref="ApplyAsync"/> al empezar la
/// prueba, encadenado después de ella.
/// No guarda ni hace commit: quien llama abre la transacción y toma el candado (<see cref="LockAsync"/>) antes de leer
/// el cargo. Después del commit, <see cref="NotifyAsync"/> manda el correo, el aviso del referido y, si el pago llegó
/// por webhook o conciliación, el aviso de operación a los admins (A7, 9.6).
/// </summary>
internal sealed class SubscriptionCrediting(
    AppDbContext db,
    ISubscriptionPaymentNotifier notifier,
    ReferralRewardNotifier referralNotifier,
    IAdminOperationAlerts adminAlerts,
    ILogger<SubscriptionCrediting> logger)
{
    /// <summary>
    /// Candado de la suscripción del vendedor: serializa sus abonos (y su encadenamiento). Con <c>HOLDLOCK</c> bloquea
    /// también el rango de la llave cuando todavía no hay fila, así que compite bien con <see cref="TrialStarter"/>.
    /// </summary>
    public Task LockAsync(int merchantId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM [Subscriptions] WITH (UPDLOCK, HOLDLOCK) WHERE [MerchantId] = {merchantId}",
            cancellationToken);

    /// <param name="charge">Cargo sin pagar, con sus <c>Payments</c> cargados.</param>
    /// <param name="manual">Lo abona el admin a mano: se sella <c>CreditedManuallyAt</c>.</param>
    public async Task<SubscriptionCredit> CreditAsync(
        SubscriptionCharge charge, DateTimeOffset now, bool manual, CancellationToken cancellationToken)
    {
        var subscription = await db.Subscriptions.IgnoreQueryFilters()
            .Include(s => s.Periods)
            .SingleOrDefaultAsync(s => s.MerchantId == charge.MerchantId, cancellationToken);
        var settings = await db.SystemSettings.AsNoTracking().SingleAsync(s => s.Id == SystemSettings.SingletonId, cancellationToken);

        // El periodo se encadena desde el momento del pago (no desde que nos enteramos), sin pasar de ahora.
        var paidAt = charge.Payments.Max(p => (DateTimeOffset?)p.PaidAt) is { } last && last < now ? last : now;
        charge.MarkPaid(paidAt, manual ? now : null);

        if (subscription is null)
        {
            // Antes del primer cobro (ajustes 2026-11-30): sin periodo todavía. El referido sí califica ya (es su primer
            // pago abonado), así el descuento de bienvenida no se vuelve a ofrecer.
            var early = await ReferralRewarder.QualifyAsync(db, charge.MerchantId, now, settings, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Cargo {ChargeId} del vendedor {MerchantId} pagado{Manual} antes de su primer cobro: {Plan} {Package} espera a que termine la prueba",
                charge.Id, charge.MerchantId, manual ? " a mano" : string.Empty, charge.Plan, charge.Package);
            LogReferral(early);
            return new SubscriptionCredit(
                new SubscriptionPaymentResult.Credited(charge.Id, null, null, null),
                new SubscriptionPaymentCredited(charge.MerchantId, charge.Id, charge.Plan, charge.Package, charge.Amount,
                    null, null, null, StartsLater: true, null, null),
                early,
                manual);
        }

        var applied = await ApplyAsync(subscription, charge, paidAt, settings, cancellationToken);

        // Primer pago de un referido (5.8): califica y quien lo invitó gana sus días (o quedan pendientes, o se omiten).
        var referral = await ReferralRewarder.QualifyAsync(db, charge.MerchantId, now, settings, cancellationToken);

        await db.SaveChangesAsync(cancellationToken); // para tener el id del periodo

        var period = applied.Period;
        logger.LogInformation("Cargo {ChargeId} del vendedor {MerchantId} abonado{Manual}: {Plan} {Package} de {StartsAt:o} a {EndsAt:o}{Founder}",
            charge.Id, charge.MerchantId, manual ? " a mano" : string.Empty, charge.Plan, charge.Package, period.StartsAt, period.EndsAt,
            applied.FounderNumber is { } n ? $", fundador {n.ToString(CultureInfo.InvariantCulture)}" : string.Empty);
        LogReferral(referral);

        return new SubscriptionCredit(
            new SubscriptionPaymentResult.Credited(charge.Id, period.Id, subscription.ProUntil, applied.FounderNumber),
            new SubscriptionPaymentCredited(charge.MerchantId, charge.Id, charge.Plan, charge.Package, charge.Amount,
                period.StartsAt, period.EndsAt, subscription.ProUntil, StartsLater: period.StartsAt > paidAt, applied.Conversion,
                applied.FounderNumber),
            referral,
            manual);
    }

    /// <summary>
    /// Aplica a la suscripción un cargo ya pagado: el lugar de fundador si se cotizó así y quedan, Básico → Pro si el
    /// cargo es de Pro, el periodo encadenado según <see cref="PlanStatus.NextPeriodStart"/> en <paramref name="at"/> y el
    /// anual congelado. No guarda. Lo usan el abono y <see cref="TrialStarter"/> (los pagos que esperaban la prueba).
    /// </summary>
    public async Task<AppliedCharge> ApplyAsync(
        Subscription subscription, SubscriptionCharge charge, DateTimeOffset at, SystemSettings settings,
        CancellationToken cancellationToken)
    {
        int? founderNumber = null;
        if (charge.IsFounderPrice && !subscription.IsFounder)
        {
            founderNumber = await NextFounderNumberAsync(settings, cancellationToken);
            if (founderNumber is { } number)
            {
                subscription.AssignFounder(number);
            }
            else
            {
                logger.LogWarning("El cargo {ChargeId} del vendedor {MerchantId} se cotizó como fundador pero ya no quedan lugares; se abona sin número",
                    charge.Id, charge.MerchantId);
            }
        }

        // Subir de Básico a Pro (§3 del diseño de planes; 1 a 1 desde el 2026-11-28): el Básico que tiene por delante se
        // vuelve Pro día por día y lo pagado se encadena después. Sin Básico por delante, o en la gracia de Básico, no
        // cambia nada. El abono no revisa la ventana de compra: un link pagado se abona siempre.
        BasicToProConversion? conversion = null;
        if (charge.Plan == SubscriptionPlan.Pro)
        {
            var converted = subscription.ConvertBasicToPro(at);
            conversion = converted.BasicTime > TimeSpan.Zero ? converted : null;
        }

        var period = subscription.AddPaidPeriod(charge.Plan, charge.Package, at, settings.GraceDays, charge.Id);
        if (charge.Package == SubscriptionPackage.Annual)
        {
            subscription.LockAnnualPrice(charge.Plan, charge.ListPrice);
        }

        if (conversion is not null)
        {
            logger.LogInformation("Cargo {ChargeId} del vendedor {MerchantId}: {BasicTime} de Básico se volvieron {ProTime} de Pro",
                charge.Id, charge.MerchantId, conversion.BasicTime, conversion.ProTime);
        }

        return new AppliedCharge(period, conversion, founderNumber);
    }

    /// <summary>
    /// Correo «Recibimos tu pago», aviso a quien invitó y, salvo en el abono manual, A7 a los admins. Nunca lanza (los
    /// notificadores no lanzan).
    /// </summary>
    public async Task NotifyAsync(SubscriptionCredit credit)
    {
        await notifier.PaymentCreditedAsync(credit.Payment, CancellationToken.None);
        if (credit.Referral is not null)
        {
            await referralNotifier.NotifyAsync(credit.Referral, CancellationToken.None);
        }

        if (!credit.Manual)
        {
            await adminAlerts.SubscriptionPaidAsync(credit.Payment, CancellationToken.None);
        }
    }

    private void LogReferral(ReferralQualification? referral)
    {
        if (referral is not null)
        {
            logger.LogInformation("Referido {ReferralId} calificó: premio {Decision} ({Reason}) para el vendedor {ReferrerId}",
                referral.ReferralId, referral.Decision, referral.Reason, referral.ReferrerMerchantId);
        }
    }

    /// <summary>Siguiente lugar de fundador, o <c>null</c> si ya no quedan. Candado de rango sobre los asignados.</summary>
    private async Task<int?> NextFounderNumberAsync(SystemSettings settings, CancellationToken cancellationToken)
    {
        var assigned = (await db.Database.SqlQueryRaw<FounderSlots>(
                "SELECT COUNT(*) AS [Count], MAX([FounderNumber]) AS [MaxNumber] FROM [Subscriptions] WITH (UPDLOCK, HOLDLOCK) WHERE [FounderNumber] IS NOT NULL")
            .ToListAsync(cancellationToken)).Single();
        return assigned.Count < settings.FounderSlots ? (assigned.MaxNumber ?? 0) + 1 : null;
    }

    private sealed record FounderSlots(int Count, int? MaxNumber);
}
