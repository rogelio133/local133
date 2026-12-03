using Local133.Application.Notifications;
using Local133.Application.Notifications.Push;
using Local133.Domain.Notifications;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Local133.Infrastructure.Notifications;

/// <summary>
/// Guarda el aviso (único por vendedor y <c>DedupKey</c>) y, si lleva correo, lo manda después de guardarlo. El correo
/// sale a lo más una vez: si falla, queda en el log con <c>EmailSentAt</c> nulo y no se reintenta (el aviso ya existe).
/// Nunca loguea el cuerpo ni el destinatario completo. Si el tipo lleva push (9.4, <see cref="NotificationPushPolicy"/>),
/// al final lo encola al dueño según sus preferencias; con <c>AlreadyExists</c> no se encola nada.
/// </summary>
internal sealed class NotificationService(
    AppDbContext db,
    IEmailSender emailSender,
    IPushSender pushSender,
    IOptions<SiteUrlOptions> siteOptions,
    IHostEnvironment environment,
    TimeProvider clock,
    ILogger<NotificationService> logger) : INotificationService
{
    public async Task<NotificationResult> NotifyAsync(NotificationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var exists = await db.Notifications.IgnoreQueryFilters()
            .AnyAsync(n => n.MerchantId == request.MerchantId && n.DedupKey == request.DedupKey, cancellationToken);
        if (exists)
        {
            return new NotificationResult.AlreadyExists();
        }

        var notification = Notification.Create(
            request.MerchantId, request.Type, request.Title, request.Body, request.Url, request.DedupKey, clock.GetUtcNow());
        db.Notifications.Add(notification);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Otra corrida lo guardó entre la búsqueda y el insert.
            db.Entry(notification).State = EntityState.Detached;
            return new NotificationResult.AlreadyExists();
        }

        logger.LogInformation("Aviso {NotificationId} ({Type}) para el vendedor {MerchantId}", notification.Id, notification.Type, notification.MerchantId);
        var emailSent = request.Email is { } email && await SendEmailAsync(notification, email);
        await EnqueueOwnerPushAsync(notification);
        return new NotificationResult.Created(notification.Id, emailSent);
    }

    /// <summary>
    /// Push al dueño (nunca al vendedor adicional) si el tipo lo lleva y sus preferencias lo permiten. Nunca lanza: el
    /// aviso ya quedó guardado.
    /// </summary>
    private async Task EnqueueOwnerPushAsync(Notification notification)
    {
        if (NotificationPushPolicy.CategoryOf(notification.Type) == NoticePushCategory.None)
        {
            return;
        }

        try
        {
            var ownerUserId = await db.Merchants.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.Id == notification.MerchantId)
                .Select(m => m.UserId)
                .SingleAsync(CancellationToken.None);
            var preferences = await db.NotificationPreferences.AsNoTracking()
                                  .SingleOrDefaultAsync(p => p.UserId == ownerUserId, CancellationToken.None)
                              ?? NotificationPreferences.Defaults(ownerUserId);
            if (!NotificationPushPolicy.ShouldPush(notification.Type, preferences))
            {
                return;
            }

            await pushSender.EnqueueAsync(
                new PushAudience.User(ownerUserId),
                NoticePush.Create(notification.Id, notification.Title, notification.Body, notification.Url),
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo encolar el push del aviso {NotificationId} ({Type}) del vendedor {MerchantId}",
                notification.Id, notification.Type, notification.MerchantId);
        }
    }

    private async Task<bool> SendEmailAsync(Notification notification, NotificationEmail email)
    {
        try
        {
            var baseUrl = siteOptions.Value.BaseUrl(environment.IsDevelopment());
            if (baseUrl is null)
            {
                logger.LogError("Sin correo del aviso {NotificationId} ({Type}) del vendedor {MerchantId}: falta App:PublicBaseUrl para armar la liga",
                    notification.Id, notification.Type, notification.MerchantId);
                return false;
            }

            var recipient = await db.Merchants.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.Id == notification.MerchantId)
                .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => u.Email)
                .SingleOrDefaultAsync(CancellationToken.None);
            if (string.IsNullOrWhiteSpace(recipient))
            {
                logger.LogWarning("El vendedor {MerchantId} no tiene correo: el aviso {NotificationId} solo queda en el sitio",
                    notification.MerchantId, notification.Id);
                return false;
            }

            var html = EmailLayout.Render(new EmailContent(
                email.Subject, email.Preheader, email.Title, email.Paragraphs, email.ActionText,
                baseUrl + email.ActionPath, email.Footer, email.Items), baseUrl);
            await emailSender.SendEmailAsync(recipient, email.Subject, html);

            notification.EmailSentAt = clock.GetUtcNow();
            await db.SaveChangesAsync(CancellationToken.None);
            logger.LogInformation("Correo del aviso {NotificationId} ({Type}) enviado a un buzón de {Domain}",
                notification.Id, notification.Type, DomainOf(recipient));
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo mandar el correo del aviso {NotificationId} ({Type}) del vendedor {MerchantId}",
                notification.Id, notification.Type, notification.MerchantId);
            return false;
        }
    }

    private static string DomainOf(string email) => email[(email.LastIndexOf('@') + 1)..];
}
