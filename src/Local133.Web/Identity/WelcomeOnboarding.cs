using Local133.Application.Notifications;
using Local133.Domain.Notifications;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Identity;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Identity;

/// <summary>
/// Correo de bienvenida del vendedor nuevo (ajustes 2026-12-02), cuando su cuenta ya sirve: al crearse confirmada
/// (invitación o correo del proveedor) o al confirmar su correo. Así nunca le llegan juntos el de confirmación y este.
/// Sale una sola vez por vendedor (<see cref="MerchantEmails.WelcomeDedupKey"/> en <see cref="INotificationService"/>).
/// Solo al dueño: el vendedor adicional no tiene <c>Merchant</c>. Nunca rompe el alta ni la confirmación.
/// </summary>
public class WelcomeOnboarding(AppDbContext db, INotificationService notifications, ILogger<WelcomeOnboarding> logger)
{
    public async Task SendAsync(ApplicationUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        try
        {
            // Sin filtro de tenant: en el alta y en la confirmación todavía no hay sesión.
            var merchant = await db.Merchants.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.UserId == user.Id)
                .Select(m => new { m.Id, m.OwnerName, m.BusinessName })
                .SingleOrDefaultAsync(cancellationToken);
            if (merchant is null)
            {
                return;
            }

            var message = MerchantEmails.Welcome(Domain.Merchants.Merchant.GreetingNameFor(merchant.OwnerName, merchant.BusinessName));
            await notifications.NotifyAsync(
                new NotificationRequest(
                    merchant.Id, NotificationType.Welcome, message.Title, message.Body, message.Email.ActionPath,
                    MerchantEmails.WelcomeDedupKey, message.Email),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "No se pudo mandar la bienvenida del usuario {UserId}", user.Id);
        }
    }
}
