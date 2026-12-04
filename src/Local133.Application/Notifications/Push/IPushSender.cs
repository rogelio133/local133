namespace Local133.Application.Notifications.Push;

/// <summary>
/// A quién va un push. Se resuelve al enviar, a las suscripciones de la sesión vigente de cada usuario (P1). Los avisos
/// del negocio resuelven a sus usuarios antes de encolar (9.2: el texto cambia por persona, p. ej. «Ocultar montos»),
/// así que no hay audiencias <c>Owner</c> ni <c>Member</c>.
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

    /// <summary>
    /// Todos los usuarios con rol <c>Admin</c> (alertas del admin, 9.3). Con <paramref name="Operations"/> (avisos de
    /// operación, 9.6) se saltan los admins que apagaron «Avisos de operación» (<c>AdminOperations</c>); las críticas
    /// llegan siempre.
    /// </summary>
    public sealed record Admins(bool Operations = false) : PushAudience;
}

/// <summary>
/// Notificaciones push (9.1). Es esfuerzo extra: solo encola y regresa, nunca lanza ni espera al servicio de push, así
/// que no puede hacer fallar el webhook, un job ni una petición. Sin llaves VAPID configuradas, no manda nada.
/// </summary>
public interface IPushSender
{
    Task EnqueueAsync(PushAudience audience, PushMessage message, CancellationToken cancellationToken = default);
}
