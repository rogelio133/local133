using Microsoft.AspNetCore.Identity;

namespace Local133.Infrastructure.Identity;

/// <summary>
/// Usuario de Identity. Guarda cuándo y qué versión de los documentos legales aceptó al registrarse
/// (<c>Local133.Domain.Legal.LegalDocuments</c>). El vendedor ligado es <c>Merchant.UserId</c>.
/// </summary>
public class ApplicationUser : IdentityUser
{
    public DateTimeOffset? TermsAcceptedAt { get; set; }

    public string? TermsVersion { get; set; }

    public DateTimeOffset? PrivacyNoticeAcceptedAt { get; set; }

    public string? PrivacyNoticeVersion { get; set; }

    /// <summary>
    /// Cuándo aceptó recibir correos de novedades y promociones (casilla opcional del alta, finalidad secundaria del
    /// Aviso de privacidad). <c>null</c>: no lo aceptó o lo revocó; no se le mandan.
    /// </summary>
    public DateTimeOffset? MarketingEmailsAcceptedAt { get; set; }

    /// <summary>
    /// Sesión vigente (8.1, sesión única): la cookie lleva el mismo valor en el claim <c>local133:sid</c>. Cada inicio
    /// de sesión lo cambia (la sesión anterior queda fuera en su siguiente petición) y cerrar sesión lo limpia.
    /// </summary>
    public Guid? CurrentSessionId { get; set; }
}
