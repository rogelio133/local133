namespace Local133.Infrastructure.Notifications.Push;

/// <summary>
/// Llaves VAPID (9.1), sección <c>WebPush</c>. La privada va en user-secrets o Key Vault, nunca en appsettings. Son
/// distintas por ambiente, y cambiarlas invalida todas las suscripciones. Sin ellas el sitio arranca y solo deja de
/// mandar push.
/// </summary>
public sealed class WebPushOptions
{
    public const string SectionName = "WebPush";

    /// <summary>Clave pública P-256 sin comprimir en base64url (la recibe el navegador al suscribirse).</summary>
    public string? PublicKey { get; set; }

    /// <summary>Clave privada P-256 (32 bytes) en base64url.</summary>
    public string? PrivateKey { get; set; }

    /// <summary>Contacto para los servicios de push: <c>mailto:</c> o una URL https.</summary>
    public string? Subject { get; set; }

    /// <summary>Tiempo máximo por envío al servicio de push.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Mensajes en espera; si la cola se llena, los nuevos se descartan (con log).</summary>
    public int QueueCapacity { get; set; } = 1000;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PublicKey)
        && !string.IsNullOrWhiteSpace(PrivateKey)
        && !string.IsNullOrWhiteSpace(Subject);
}
