using System.Globalization;
using Local133.Domain.Common;
using Local133.Domain.Merchants;

namespace Local133.Infrastructure.Email;

/// <summary>Correo de la invitación a un vendedor adicional (8.3), con el layout de la marca.</summary>
public static class SellerInvitationEmails
{
    /// <summary>Ruta de la liga en el portal (<c>InvitationLinksController</c>).</summary>
    public const string LinkPathPrefix = "/equipo/invitacion/";

    /// <summary>Respaldo cuando el negocio todavía no tiene nombre ni dueño con nombre.</summary>
    public const string UnnamedBusiness = "Un negocio";

    private static readonly CultureInfo Mexico = CultureInfo.GetCultureInfo("es-MX");

    /// <summary>Cómo se nombra al negocio en el correo y en el alta: su nombre, si no el del dueño.</summary>
    public static string BusinessLabel(string? businessName, string? ownerName) =>
        !string.IsNullOrWhiteSpace(businessName) ? businessName.Trim()
        : !string.IsNullOrWhiteSpace(ownerName) ? ownerName.Trim()
        : UnnamedBusiness;

    public static string SubjectFor(string businessLabel) => $"{businessLabel} te invitó a cobrar con Local133";

    /// <summary>Liga absoluta de la invitación. El token en claro solo vive en este correo (y en «Copiar liga»).</summary>
    public static string LinkFor(string portalBaseUrl, string token) =>
        portalBaseUrl.Trim().TrimEnd('/') + LinkPathPrefix + Uri.EscapeDataString(token);

    public static string Body(string businessLabel, string? name, string link, DateTimeOffset expiresAt, string portalBaseUrl)
    {
        var greeting = PersonName.FirstName(name);
        var expires = MexicoTime.ToLocal(expiresAt).ToString("d 'de' MMMM 'a las' HH:mm", Mexico);
        IReadOnlyList<string> paragraphs =
        [
            greeting is null ? "¡Hola!" : $"¡Hola, {greeting}!",
            $"{businessLabel} te invitó a cobrar con CoDi en Local133 como vendedor adicional. Crea tu cuenta con este correo " +
            "y entra desde tu celular: el dinero de tus cobros llega a la cuenta del negocio.",
            $"Tu invitación vence el {expires} (hora del centro de México) y solo sirve una vez.",
        ];
        var subject = SubjectFor(businessLabel);
        return EmailLayout.Render(
            new EmailContent(
                subject,
                "Crea tu cuenta de Local133 con tu invitación.",
                "Te invitaron a cobrar",
                paragraphs,
                "Crear mi cuenta",
                link,
                $"Si no conoces a {businessLabel}, ignora este mensaje."),
            portalBaseUrl);
    }
}
