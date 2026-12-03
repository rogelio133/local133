namespace Local133.Domain.Notifications.Push;

/// <summary>
/// Nombre amable del dispositivo suscrito («Chrome en Android»), derivado del <c>User-Agent</c>. Solo se muestra en
/// «Notificaciones»; no sirve para identificar a nadie.
/// </summary>
public static class PushDeviceLabel
{
    public const string Unknown = "Navegador";

    public static string FromUserAgent(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return Unknown;
        }

        var browser = BrowserOf(userAgent);
        var device = DeviceOf(userAgent);
        return Truncate(device is null ? browser : $"{browser} en {device}");
    }

    public static string Truncate(string? label)
    {
        var text = string.IsNullOrWhiteSpace(label) ? Unknown : label.Trim();
        return text.Length <= PushSubscription.DeviceLabelMaxLength ? text : text[..PushSubscription.DeviceLabelMaxLength];
    }

    // El orden importa: Edge, Opera y Samsung dicen también «Chrome», y Chrome dice también «Safari».
    private static string BrowserOf(string ua) =>
        Has(ua, "Edg/") || Has(ua, "EdgA/") || Has(ua, "EdgiOS/") ? "Edge"
        : Has(ua, "OPR/") || Has(ua, "Opera") ? "Opera"
        : Has(ua, "SamsungBrowser/") ? "Samsung Internet"
        : Has(ua, "Firefox/") || Has(ua, "FxiOS/") ? "Firefox"
        : Has(ua, "Chrome/") || Has(ua, "CriOS/") ? "Chrome"
        : Has(ua, "Safari/") ? "Safari"
        : Unknown;

    private static string? DeviceOf(string ua) =>
        Has(ua, "iPhone") ? "iPhone"
        : Has(ua, "iPad") ? "iPad"
        : Has(ua, "Android") ? "Android"
        : Has(ua, "Windows") ? "Windows"
        : Has(ua, "Mac OS X") || Has(ua, "Macintosh") ? "Mac"
        : Has(ua, "CrOS") ? "Chromebook"
        : Has(ua, "Linux") ? "Linux"
        : null;

    private static bool Has(string ua, string token) => ua.Contains(token, StringComparison.OrdinalIgnoreCase);
}
