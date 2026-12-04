using Local133.Application.Admin.Alerts;
using Local133.Application.Subscriptions;
using Local133.Domain.Waitlist;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.Admin.Alerts;

/// <summary>
/// <see cref="IAdminOperationAlerts"/> (9.6): lee lo que necesita en <b>su propio scope</b> (sin filtro de tenant; quien
/// llama ya hizo commit y su <c>DbContext</c> no se toca) y levanta la alerta con <see cref="IAdminAlerts"/>. Nunca lanza.
/// </summary>
internal sealed class AdminOperationAlerts(
    IServiceScopeFactory scopes,
    IAdminAlerts alerts,
    ILogger<AdminOperationAlerts> logger) : IAdminOperationAlerts
{
    public Task SubscriptionPaidAsync(SubscriptionPaymentCredited payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return RaiseAsync("A7", payment.MerchantId, async db =>
        {
            var name = await MerchantNameAsync(db, payment.MerchantId, cancellationToken);
            return AdminAlertMessages.SubscriptionPaid(
                payment.MerchantId, name, payment.ChargeId, payment.Amount, payment.Plan, payment.Package,
                payment.AwaitingTrial);
        }, cancellationToken);
    }

    public Task WaitlistJoinedAsync(int waitlistEntryId, CancellationToken cancellationToken = default) =>
        RaiseAsync("A8 lista de espera", waitlistEntryId, async db =>
        {
            var entry = await db.WaitlistEntries.AsNoTracking()
                .Where(e => e.Id == waitlistEntryId)
                .Select(e => new { e.Name, e.BusinessType })
                .SingleOrDefaultAsync(cancellationToken);
            if (entry is null)
            {
                return null;
            }

            var pending = await db.WaitlistEntries.CountAsync(e => e.Status == WaitlistStatus.Pending, cancellationToken);
            return AdminAlertMessages.WaitlistJoined(waitlistEntryId, entry.Name, entry.BusinessType, Math.Max(1, pending));
        }, cancellationToken);

    public Task MerchantSignedUpAsync(int merchantId, CancellationToken cancellationToken = default) =>
        RaiseAsync("A8 registro", merchantId, async db =>
        {
            var ownerName = await db.Merchants.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.Id == merchantId)
                .Select(m => m.OwnerName)
                .SingleOrDefaultAsync(cancellationToken);
            return AdminAlertMessages.MerchantSignedUp(merchantId, ownerName);
        }, cancellationToken);

    /// <summary>Negocio; sin él, el nombre de la persona.</summary>
    private static async Task<string?> MerchantNameAsync(AppDbContext db, int merchantId, CancellationToken cancellationToken)
    {
        var merchant = await db.Merchants.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.Id == merchantId)
            .Select(m => new { m.BusinessName, m.OwnerName })
            .SingleOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(merchant?.BusinessName) ? merchant?.OwnerName : merchant.BusinessName;
    }

    private async Task RaiseAsync(
        string what, int id, Func<AppDbContext, Task<AdminAlertRequest?>> build, CancellationToken cancellationToken)
    {
        try
        {
            AdminAlertRequest? request;
            await using (var scope = scopes.CreateAsyncScope())
            {
                request = await build(scope.ServiceProvider.GetRequiredService<AppDbContext>());
            }

            if (request is null)
            {
                logger.LogWarning("Aviso de operación {What} sin datos para {Id}: no se levanta", what, id);
                return;
            }

            await alerts.RaiseAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "No se pudo levantar el aviso de operación {What} para {Id}", what, id);
        }
    }
}
