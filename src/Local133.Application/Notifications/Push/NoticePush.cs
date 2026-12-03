using System.Globalization;

namespace Local133.Application.Notifications.Push;

/// <summary>
/// Push de un aviso del sitio (9.4: cuenta, plan, resúmenes y premios). Usa el mismo título y texto que el aviso,
/// recortados a lo que cabe en la notificación: el texto hasta la última oración completa que quepa y, si ni la primera
/// cabe, con «…». Tag <c>notice-{id}</c>, urgencia normal y la vigencia por defecto (24 h).
/// </summary>
public static class NoticePush
{
    /// <summary>Sin ruta en el aviso, la notificación abre el Inicio del vendedor.</summary>
    public const string DefaultUrl = "/app";

    public static PushMessage Create(int notificationId, string title, string body, string? url) => new(
        Fit(title, PushMessage.TitleMaxLength),
        Fit(string.IsNullOrWhiteSpace(body) ? title : body, PushMessage.BodyMaxLength),
        PushMessage.IsRelativeUrl(url) && url!.Length <= PushMessage.UrlMaxLength ? url : DefaultUrl,
        Tag(notificationId));

    public static string Tag(int notificationId) => $"notice-{notificationId.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Cabe completo ⇒ igual. Si no, las oraciones completas (terminadas en «.», «!» o «?») que quepan; sin ninguna, se
    /// corta con «…».
    /// </summary>
    public static string Fit(string text, int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 2);
        var clean = text.Trim();
        if (clean.Length <= maxLength)
        {
            return clean;
        }

        for (var i = maxLength - 1; i > 0; i--)
        {
            if (clean[i] is '.' or '!' or '?' && (i + 1 == clean.Length || char.IsWhiteSpace(clean[i + 1])))
            {
                return clean[..(i + 1)];
            }
        }

        return clean[..(maxLength - 1)].TrimEnd() + "…";
    }
}
