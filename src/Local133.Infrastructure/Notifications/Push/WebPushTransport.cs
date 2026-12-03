using System.Net;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Local133.Application.Notifications.Push;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using LibPushMessage = Lib.Net.Http.WebPush.PushMessage;
using LibPushSubscription = Lib.Net.Http.WebPush.PushSubscription;
using PushMessage = Local133.Application.Notifications.Push.PushMessage;

namespace Local133.Infrastructure.Notifications.Push;

/// <summary>Dispositivo al que se manda: endpoint del servicio de push y llaves del navegador.</summary>
public sealed record PushTarget(string Endpoint, string P256dh, string Auth);

public enum PushDeliveryOutcome
{
    /// <summary>El servicio de push aceptó el mensaje (201).</summary>
    Delivered,

    /// <summary>404/410: la suscripción ya no existe (el usuario quitó el permiso o desinstaló).</summary>
    Gone,

    /// <summary>Cualquier otra falla (429, 5xx, tiempo agotado, llaves VAPID que no coinciden…).</summary>
    Failed,
}

/// <summary>Envío al servicio de push del navegador; en las pruebas se reemplaza por uno falso.</summary>
public interface IWebPushTransport
{
    Task<PushDeliveryOutcome> SendAsync(PushTarget target, PushMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// <see cref="IWebPushTransport"/> con <c>Lib.Net.Http.WebPush</c> (P8): cifrado <c>aes128gcm</c> y VAPID con el
/// esquema <c>vapid</c> (RFC 8292). Sin reintentos: si falla, el aviso se pierde y se cuenta la falla.
/// </summary>
internal sealed class LibWebPushTransport(
    HttpClient http,
    IOptionsMonitor<WebPushOptions> options,
    ILogger<LibWebPushTransport> logger) : IWebPushTransport
{
    private readonly PushServiceClient _client = new(http)
    {
        AutoRetryAfter = false,
        DefaultAuthenticationScheme = VapidAuthenticationScheme.Vapid,
    };

    public async Task<PushDeliveryOutcome> SendAsync(
        PushTarget target, PushMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.CurrentValue;
        if (!settings.IsConfigured)
        {
            return PushDeliveryOutcome.Failed;
        }

        var subscription = new LibPushSubscription { Endpoint = target.Endpoint };
        subscription.SetKey(PushEncryptionKeyName.P256DH, target.P256dh);
        subscription.SetKey(PushEncryptionKeyName.Auth, target.Auth);

        var payload = new LibPushMessage(message.ToJson())
        {
            Topic = null,
            TimeToLive = (int)Math.Ceiling(message.TimeToLive.TotalSeconds),
            Urgency = message.Urgency == PushUrgency.High ? PushMessageUrgency.High : PushMessageUrgency.Normal,
        };

        using var vapid = new VapidAuthentication(settings.PublicKey, settings.PrivateKey) { Subject = settings.Subject };
        try
        {
            await _client.RequestPushMessageDeliveryAsync(subscription, payload, vapid, cancellationToken);
            logger.LogInformation("El servicio de push {PushHost} aceptó el aviso {Tag}", PushLog.HostOf(target.Endpoint), message.Tag);
            return PushDeliveryOutcome.Delivered;
        }
        catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return PushDeliveryOutcome.Gone;
        }
        catch (PushServiceClientException ex)
        {
            // El motivo del servicio (Apple: {"reason":"BadJwtToken"}, FCM: texto) es lo único que explica un rechazo.
            // No trae llaves ni el endpoint; se recorta por si acaso.
            logger.LogWarning("El servicio de push {PushHost} rechazó el aviso {Tag}: {StatusCode} {Reason}",
                PushLog.HostOf(target.Endpoint), message.Tag, (int)ex.StatusCode, Truncate(ex.Body));
            return PushDeliveryOutcome.Failed;
        }
    }

    private static string Truncate(string? body) =>
        string.IsNullOrWhiteSpace(body) ? "(sin cuerpo)" : body.Length <= 300 ? body : body[..300] + "…";
}
