using System.Globalization;
using Local133.Application.Notifications;
using Local133.Application.Subscriptions;
using Local133.Domain.Merchants;
using Local133.Domain.Notifications;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Local133.Infrastructure.Subscriptions;

/// <summary>
/// «Recibimos tu pago» al abonarse un cargo: el correo (<see cref="MerchantEmails.SubscriptionPaidBody"/>) y, desde la
/// 9.4 (M6), el aviso en el sitio con push al dueño (<see cref="MerchantEmails.SubscriptionPaidNotice"/>, llave
/// <c>sub:paid:{cargo}</c>). Uno por cargo: el abono solo ocurre una vez. Nunca lanza: el pago ya quedó guardado.
/// </summary>
internal sealed class SubscriptionPaymentNotifier(
    AppDbContext db,
    IEmailSender emailSender,
    INotificationService notifications,
    IOptions<SiteUrlOptions> siteOptions,
    IHostEnvironment environment,
    ILogger<SubscriptionPaymentNotifier> logger) : ISubscriptionPaymentNotifier
{
    public async Task PaymentCreditedAsync(SubscriptionPaymentCredited payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        await SendEmailAsync(payment, cancellationToken);
        await NotifyAsync(payment, cancellationToken);
    }

    /// <summary><c>sub:paid:{cargo}</c>.</summary>
    public static string DedupKeyFor(int chargeId) => $"sub:paid:{chargeId.ToString(CultureInfo.InvariantCulture)}";

    private async Task NotifyAsync(SubscriptionPaymentCredited payment, CancellationToken cancellationToken)
    {
        try
        {
            var (title, body) = MerchantEmails.SubscriptionPaidNotice(payment);
            await notifications.NotifyAsync(new NotificationRequest(
                payment.MerchantId, NotificationType.SubscriptionPaid, title, body, MerchantEmails.PlanPath,
                DedupKeyFor(payment.ChargeId)), cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo dejar el aviso del pago del cargo {ChargeId} al vendedor {MerchantId}", payment.ChargeId, payment.MerchantId);
        }
    }

    private async Task SendEmailAsync(SubscriptionPaymentCredited payment, CancellationToken cancellationToken)
    {
        try
        {
            var baseUrl = siteOptions.Value.BaseUrl(environment.IsDevelopment());
            if (baseUrl is null)
            {
                logger.LogError("No se avisó al vendedor {MerchantId} del pago del cargo {ChargeId}: falta App:PublicBaseUrl para armar la liga",
                    payment.MerchantId, payment.ChargeId);
                return;
            }

            var recipient = await db.Merchants.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.Id == payment.MerchantId)
                .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { m.OwnerName, m.BusinessName, u.Email })
                .SingleAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(recipient.Email))
            {
                logger.LogWarning("El vendedor {MerchantId} no tiene correo: no se le avisó del pago del cargo {ChargeId}",
                    payment.MerchantId, payment.ChargeId);
                return;
            }

            await emailSender.SendEmailAsync(
                recipient.Email,
                MerchantEmails.SubscriptionPaidSubject,
                MerchantEmails.SubscriptionPaidBody(
                    Merchant.GreetingNameFor(recipient.OwnerName, recipient.BusinessName), payment, baseUrl));
            logger.LogInformation("Se avisó al vendedor {MerchantId} del pago del cargo {ChargeId}", payment.MerchantId, payment.ChargeId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo avisar al vendedor {MerchantId} del pago del cargo {ChargeId}", payment.MerchantId, payment.ChargeId);
        }
    }
}
