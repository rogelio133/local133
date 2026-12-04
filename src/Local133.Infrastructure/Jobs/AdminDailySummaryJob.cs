using Local133.Application.Admin.Alerts;
using Local133.Domain.Common;
using Local133.Domain.Subscriptions;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Infrastructure.Jobs;

/// <summary>
/// Resumen del día para los admins (Hangfire, 21:00 en México; A11 de la 9.6): altas, cobros (ventas con pagos y su
/// monto, el mismo criterio del tablero) y pagos de la suscripción del día en México. Sale aunque no haya habido nada, así
/// se sabe que el job corrió. Uno por día (la llave lleva el día): correrlo dos veces no repite el aviso.
/// </summary>
public sealed class AdminDailySummaryJob(AppDbContext db, IAdminAlerts alerts, TimeProvider clock)
{
    public const string RecurringJobId = "resumen-admin";

    /// <summary>Todos los días a las 21:00 (el job se programa en hora de México).</summary>
    public const string Cron = "0 21 * * *";

    /// <returns><c>true</c> si se levantó el resumen (con la llave del día ya existente, <c>false</c>).</returns>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = MexicoTime.Today(now);
        var (start, end) = MexicoTime.DayRange(today);

        // El admin (y el job) no tienen tenant; se ignora el filtro por claridad.
        var signups = await db.Merchants.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(m => m.CreatedAt >= start && m.CreatedAt < end, cancellationToken);

        var payments = db.Payments.IgnoreQueryFilters().AsNoTracking().Where(p => p.PaidAt >= start && p.PaidAt < end);
        var collected = await payments.SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
        var paidSales = await payments.Select(p => p.SaleId).Distinct().CountAsync(cancellationToken);

        var charges = db.SubscriptionCharges.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.Status == SubscriptionChargeStatus.Paid && c.PaidAt >= start && c.PaidAt < end);
        var subscriptionAmount = await charges.SumAsync(c => (decimal?)c.Amount, cancellationToken) ?? 0m;
        var subscriptionCharges = await charges.CountAsync(cancellationToken);

        var request = AdminAlertMessages.DailySummary(
            today, signups, paidSales, collected, subscriptionCharges, subscriptionAmount);
        return await alerts.RaiseAsync(request, cancellationToken) is AdminAlertResult.Created;
    }
}
