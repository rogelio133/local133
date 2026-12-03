using System.Text.Json;
using System.Text.Json.Serialization;

namespace Local133.Application.Notifications.Push;

/// <summary>Prioridad para el servicio de push (encabezado <c>Urgency</c>).</summary>
public enum PushUrgency
{
    Normal,

    /// <summary>Pago recibido, sesión en otro dispositivo y alertas críticas del admin.</summary>
    High,
}

/// <summary>
/// Lo que ve el usuario en la notificación (9.1). Payload mínimo: nunca la CLABE ni datos del pagador, y el celular
/// siempre enmascarado. <see cref="Url"/> es relativa al sitio (el service worker solo abre URLs propias) y
/// <see cref="Tag"/> agrupa: una notificación nueva con el mismo tag reemplaza a la anterior.
/// </summary>
public sealed record PushMessage
{
    public const int TitleMaxLength = 60;
    public const int BodyMaxLength = 180;
    public const int UrlMaxLength = 300;
    public const int TagMaxLength = 64;

    /// <summary>Tope del JSON cifrado que aceptan los servicios de push es 4 KB; dejamos margen.</summary>
    public const int PayloadMaxBytes = 3072;

    /// <summary>Vigencia por defecto en el servicio de push si el dispositivo está apagado.</summary>
    public static readonly TimeSpan DefaultTimeToLive = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <exception cref="ArgumentException">Algún campo vacío, demasiado largo o la URL no es relativa.</exception>
    public PushMessage(
        string title, string body, string url, string tag,
        PushUrgency urgency = PushUrgency.Normal, TimeSpan? timeToLive = null)
    {
        Title = Require(title, TitleMaxLength, nameof(title));
        Body = Require(body, BodyMaxLength, nameof(body));
        Url = Require(url, UrlMaxLength, nameof(url));
        Tag = Require(tag, TagMaxLength, nameof(tag));
        if (!IsRelativeUrl(Url))
        {
            throw new ArgumentException("La URL del aviso debe ser relativa al sitio (empezar con «/»).", nameof(url));
        }

        Urgency = urgency;
        TimeToLive = timeToLive ?? DefaultTimeToLive;
        if (TimeToLive <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeToLive));
        }

        if (System.Text.Encoding.UTF8.GetByteCount(ToJson()) > PayloadMaxBytes)
        {
            throw new ArgumentException("El aviso es demasiado grande para mandarlo por push.");
        }
    }

    public string Title { get; }

    public string Body { get; }

    public string Url { get; }

    public string Tag { get; }

    [JsonIgnore]
    public PushUrgency Urgency { get; }

    [JsonIgnore]
    public TimeSpan TimeToLive { get; }

    /// <summary>Lo que recibe el service worker: <c>{"title","body","url","tag"}</c>.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Empieza con una sola «/» (no «//host», que sería otro sitio) y sin diagonales invertidas.</summary>
    public static bool IsRelativeUrl(string? url) =>
        !string.IsNullOrEmpty(url)
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
        && !url.Contains('\\', StringComparison.Ordinal);

    private static string Require(string? value, int maxLength, string name)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            throw new ArgumentException("El campo es obligatorio.", name);
        }

        return text.Length <= maxLength
            ? text
            : throw new ArgumentException($"El campo admite hasta {maxLength} caracteres.", name);
    }
}
