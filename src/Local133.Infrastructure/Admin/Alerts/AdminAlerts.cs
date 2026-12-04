using Local133.Application.Admin.Alerts;
using Local133.Application.Notifications.Push;
using Local133.Domain.Alerts;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Persistence;
using Local133.Infrastructure.Persistence.Configurations;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Local133.Infrastructure.Admin.Alerts;

/// <summary>
/// <see cref="IAdminAlerts"/>: guarda la alerta en <b>su propio scope</b> (no toca el <c>DbContext</c> de quien la
/// levanta, que puede traer cambios a medias), encola el push a los admins y, si es crítica, manda el correo a cada admin
/// con correo confirmado. Nunca lanza.
/// </summary>
internal sealed class AdminAlerts(
    IServiceScopeFactory scopes,
    IPushSender push,
    IEmailSender emailSender,
    IOptions<SiteUrlOptions> siteOptions,
    IHostEnvironment environment,
    TimeProvider clock,
    ILogger<AdminAlerts> logger) : IAdminAlerts
{
    public async Task<AdminAlertResult> RaiseAsync(AdminAlertRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (await db.AdminAlerts.AnyAsync(a => a.DedupKey == request.DedupKey, cancellationToken))
            {
                return new AdminAlertResult.AlreadyExists();
            }

            var alert = AdminAlert.Raise(
                request.Type, request.Title, request.Body, request.Url, request.DedupKey, clock.GetUtcNow());
            db.AdminAlerts.Add(alert);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                // Otra petición o job la guardó entre la búsqueda y el insert.
                return new AdminAlertResult.AlreadyExists();
            }

            logger.LogWarning("Alerta del admin {AdminAlertId} ({AlertType}): {Title}", alert.Id, alert.Type, alert.Title);
            await EnqueuePushAsync(alert);
            var emails = alert.Severity == AdminAlertSeverity.Critical ? await SendEmailsAsync(db, alert) : 0;
            return new AdminAlertResult.Created(alert.Id, emails);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "No se pudo guardar la alerta del admin {AlertType} ({DedupKey})", request.Type, request.DedupKey);
            return new AdminAlertResult.Failed(ex.Message);
        }
    }

    private async Task EnqueuePushAsync(AdminAlert alert)
    {
        try
        {
            // Las críticas con urgencia alta; las de operación (A9 y la 9.6), normal.
            var urgency = alert.Severity == AdminAlertSeverity.Critical ? PushUrgency.High : PushUrgency.Normal;
            var message = new PushMessage(alert.Title, alert.Body, alert.Url, $"alert-{alert.Id}", urgency);
            // Las de operación respetan «Avisos de operación» de cada admin (9.6).
            var audience = new PushAudience.Admins(Operations: alert.Severity == AdminAlertSeverity.Operation);
            await push.EnqueueAsync(audience, message, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo encolar el push de la alerta {AdminAlertId}", alert.Id);
        }
    }

    /// <summary>Un correo por admin; si sale al menos uno, sella <see cref="AdminAlert.EmailSentAt"/>.</summary>
    private async Task<int> SendEmailsAsync(AppDbContext db, AdminAlert alert)
    {
        try
        {
            var baseUrl = siteOptions.Value.BaseUrl(environment.IsDevelopment());
            if (baseUrl is null)
            {
                logger.LogError("Sin correo de la alerta {AdminAlertId}: falta App:PublicBaseUrl para armar la liga", alert.Id);
                return 0;
            }

            var recipients = await db.Users.AsNoTracking()
                .Where(u => u.EmailConfirmed && u.Email != null
                    && db.UserRoles.Any(r => r.UserId == u.Id && r.RoleId == IdentityRoleConfiguration.AdminRoleId))
                .Select(u => u.Email!)
                .ToListAsync(CancellationToken.None);
            if (recipients.Count == 0)
            {
                logger.LogWarning("Sin correo de la alerta {AdminAlertId}: no hay admins con correo confirmado", alert.Id);
                return 0;
            }

            var subject = AdminEmails.AlertSubject(alert);
            var html = AdminEmails.AlertBody(alert, baseUrl);
            var sent = 0;
            foreach (var recipient in recipients)
            {
                try
                {
                    await emailSender.SendEmailAsync(recipient, subject, html);
                    sent++;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "No se pudo mandar el correo de la alerta {AdminAlertId} a un buzón de {Domain}",
                        alert.Id, DomainOf(recipient));
                }
            }

            if (sent > 0)
            {
                alert.MarkEmailSent(clock.GetUtcNow());
                await db.SaveChangesAsync(CancellationToken.None);
            }

            logger.LogInformation("Correo de la alerta {AdminAlertId}: {Sent} de {Total} admins", alert.Id, sent, recipients.Count);
            return sent;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo mandar el correo de la alerta {AdminAlertId}", alert.Id);
            return 0;
        }
    }

    private static string DomainOf(string email) => email[(email.LastIndexOf('@') + 1)..];
}
