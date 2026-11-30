using System.Globalization;
using Local133.Domain.Common;
using Local133.Domain.Merchants;

namespace Local133.Infrastructure.Email;

/// <summary>Correo de la invitación de la lista de espera (7.1), con el layout de la marca.</summary>
public static class InvitationEmails
{
    public const string Subject = "Ya tienes tu lugar en Local133";

    /// <summary>Ruta de la liga de la invitación en el portal (<c>InvitationLinksController</c>).</summary>
    public const string LinkPathPrefix = "/invitacion/";

    private static readonly CultureInfo Mexico = CultureInfo.GetCultureInfo("es-MX");

    /// <summary>Liga absoluta de la invitación. El token en claro solo vive en este correo.</summary>
    public static string LinkFor(string portalBaseUrl, string token) =>
        portalBaseUrl.Trim().TrimEnd('/') + LinkPathPrefix + Uri.EscapeDataString(token);

    public static string Body(string? name, string link, DateTimeOffset expiresAt, string portalBaseUrl)
    {
        var greeting = PersonName.FirstName(name);
        var expires = MexicoTime.ToLocal(expiresAt).ToString("d 'de' MMMM 'a las' HH:mm", Mexico);
        IReadOnlyList<string> paragraphs =
        [
            greeting is null ? "¡Hola!" : $"¡Hola, {greeting}!",
            "Te anotaste en la lista de espera de Local133 y ya tienes tu lugar. Crea tu cuenta con este correo para empezar a cobrar con CoDi.",
            $"Tu invitación vence el {expires} (hora del centro de México) y solo sirve una vez.",
        ];
        return EmailLayout.Render(
            new EmailContent(
                Subject,
                "Crea tu cuenta de Local133 con tu invitación.",
                "Ya tienes tu lugar",
                paragraphs,
                "Crear mi cuenta",
                link,
                "Si no te anotaste en Local133, ignora este mensaje."),
            portalBaseUrl);
    }
}
