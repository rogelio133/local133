namespace Local133.Application.Notifications.Push;

/// <summary>
/// A quién va un push. Se resuelve al enviar, a las suscripciones de la sesión vigente de cada usuario (P1). Las
/// audiencias del negocio y del admin (<c>Owner</c>, <c>Member</c>, <c>Admins</c>) llegan con la 9.2 y la 9.3.
/// </summary>
public abstract record PushAudience
{
    private PushAudience()
    {
    }

    /// <summary>Todos los dispositivos vigentes del usuario.</summary>
    public sealed record User(string UserId) : PushAudience;

    /// <summary>Un dispositivo del usuario («Enviar aviso de prueba»); otro usuario nunca lo alcanza.</summary>
    public sealed record Device(string UserId, string Endpoint) : PushAudience;
}

/// <summary>
/// Notificaciones push (9.1). Es esfuerzo extra: solo encola y regresa, nunca lanza ni espera al servicio de push, así
/// que no puede hacer fallar el webhook, un job ni una petición. Sin llaves VAPID configuradas, no manda nada.
/// </summary>
public interface IPushSender
{
    Task EnqueueAsync(PushAudience audience, PushMessage message, CancellationToken cancellationToken = default);
}
