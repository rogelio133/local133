using Local133.Application.Notifications.Push;
using Local133.Domain.Notifications;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.Notifications.Push;

/// <summary>
/// «Pago recibido» (M1, 9.2). Resuelve aquí los destinatarios y sus preferencias (no en <see cref="PushDelivery"/>)
/// porque el texto cambia por persona («Ocultar montos», «Cobró Juan»), y encola un <see cref="PushAudience.User"/> por
/// cada uno. Sin filtro de tenant: lo llaman el webhook y la conciliación. Nunca lanza.
/// </summary>
internal sealed class PaymentPushNotifier(
    AppDbContext db,
    IPushSender pushSender,
    ILogger<PaymentPushNotifier> logger) : IPaymentPushNotifier
{
    public async Task PaymentReceivedAsync(int saleId, decimal amount, CancellationToken cancellationToken = default)
    {
        try
        {
            var sale = await db.Sales.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.Id == saleId)
                .Select(s => new { s.Id, s.Folio, s.SellerMemberId, s.SellerName, s.MerchantId })
                .SingleOrDefaultAsync(cancellationToken);
            if (sale is null)
            {
                return;
            }

            var ownerUserId = await db.Merchants.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.Id == sale.MerchantId)
                .Select(m => m.UserId)
                .SingleAsync(cancellationToken);

            var member = sale.SellerMemberId is { } memberId
                ? await db.MerchantMembers.IgnoreQueryFilters().AsNoTracking()
                    .Where(m => m.Id == memberId && m.MerchantId == sale.MerchantId)
                    .Select(m => new { m.UserId, m.IsActive })
                    .SingleOrDefaultAsync(cancellationToken)
                : null;

            var userIds = member is null ? new[] { ownerUserId } : [ownerUserId, member.UserId];
            var preferences = await db.NotificationPreferences.AsNoTracking()
                .Where(p => userIds.Contains(p.UserId))
                .ToDictionaryAsync(p => p.UserId, cancellationToken);

            var recipients = PaymentPushRecipients.Resolve(
                ownerUserId,
                preferences.GetValueOrDefault(ownerUserId),
                chargedBySeller: sale.SellerMemberId is not null,
                member is null ? null : new SaleSeller(member.UserId, member.IsActive, preferences.GetValueOrDefault(member.UserId)));

            foreach (var recipient in recipients)
            {
                var message = PaymentReceivedPush.Create(
                    sale.Id, sale.Folio, amount, sale.SellerName, recipient.IsOwnerOfSellerSale, recipient.HideAmounts);
                await pushSender.EnqueueAsync(new PushAudience.User(recipient.UserId), message, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            // El pago ya quedó guardado y la pantalla de la venta lo ve por SignalR o polling.
            logger.LogWarning(ex, "No se pudo encolar el push de pago recibido de la venta {SaleId}", saleId);
        }
    }
}
