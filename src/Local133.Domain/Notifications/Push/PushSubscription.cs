using Local133.Domain.Common;

namespace Local133.Domain.Notifications.Push;

/// <summary>
/// Un navegador o PWA suscrito a las notificaciones push (9.1): «este dispositivo». Pertenece a un usuario (dueño,
/// vendedor adicional o admin), no a un negocio: no lleva filtro de tenant y siempre se consulta por
/// <see cref="UserId"/>. Va ligado a la sesión con la que se suscribió (P1): solo se le envía mientras
/// <see cref="SessionId"/> sea la sesión vigente del usuario, y se borra al cerrar sesión, al abrir sesión en otro
/// dispositivo o al desactivar a un vendedor adicional.
/// </summary>
public class PushSubscription : Entity
{
    /// <summary>Tope del <see cref="Endpoint"/> (los de FCM, Mozilla y Apple rondan 200–400 caracteres).</summary>
    public const int EndpointMaxLength = 1000;

    /// <summary>Llave pública P-256 del navegador sin comprimir (65 bytes) en base64url sin relleno.</summary>
    public const int P256dhLength = 87;

    /// <summary>Secreto de autenticación del navegador (16 bytes) en base64url sin relleno.</summary>
    public const int AuthLength = 22;

    public const int DeviceLabelMaxLength = 60;

    /// <summary>Fallas seguidas (que no sean 404/410) después de las cuales la suscripción se da por perdida.</summary>
    public const int MaxConsecutiveFailures = 5;

    /// <summary><c>AspNetUsers.Id</c>.</summary>
    public string UserId { get; private set; } = string.Empty;

    /// <summary><c>ApplicationUser.CurrentSessionId</c> con el que se suscribió.</summary>
    public Guid SessionId { get; private set; }

    /// <summary>URL del servicio de push del navegador. Única: identifica al dispositivo. Nunca va completa al log.</summary>
    public string Endpoint { get; private set; } = string.Empty;

    public string P256dh { get; private set; } = string.Empty;

    public string Auth { get; private set; } = string.Empty;

    /// <summary>«Chrome en Android»: solo para mostrarlo (<see cref="PushDeviceLabel.FromUserAgent"/>).</summary>
    public string DeviceLabel { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? LastSuccessAt { get; private set; }

    public int FailureCount { get; private set; }

    public static PushSubscription Create(
        string userId, Guid sessionId, string endpoint, string p256dh, string auth, string deviceLabel, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        var subscription = new PushSubscription { Endpoint = endpoint, CreatedAt = now };
        subscription.Reassign(userId, sessionId, p256dh, auth, deviceLabel, now);
        return subscription;
    }

    /// <summary>
    /// El mismo navegador se vuelve a suscribir: con otra sesión, otro usuario o llaves nuevas. Empieza de cero
    /// (sin fallas).
    /// </summary>
    public void Reassign(string userId, Guid sessionId, string p256dh, string auth, string deviceLabel, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(p256dh);
        ArgumentException.ThrowIfNullOrWhiteSpace(auth);
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("La sesión es obligatoria.", nameof(sessionId));
        }

        if (UserId != userId)
        {
            CreatedAt = now;
            LastSuccessAt = null;
        }

        UserId = userId;
        SessionId = sessionId;
        P256dh = p256dh;
        Auth = auth;
        DeviceLabel = PushDeviceLabel.Truncate(deviceLabel);
        FailureCount = 0;
    }

    /// <summary>El servicio de push aceptó el mensaje.</summary>
    public void MarkSuccess(DateTimeOffset now)
    {
        LastSuccessAt = now;
        FailureCount = 0;
    }

    /// <summary>Cuenta una falla (429, 5xx, tiempo agotado…). Regresa <c>true</c> si ya hay que borrarla.</summary>
    public bool MarkFailure()
    {
        FailureCount++;
        return FailureCount >= MaxConsecutiveFailures;
    }
}
