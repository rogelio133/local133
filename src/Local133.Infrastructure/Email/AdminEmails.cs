using Local133.Domain.Alerts;

namespace Local133.Infrastructure.Email;

/// <summary>Correos para los admins (9.3: alertas críticas).</summary>
public static class AdminEmails
{
    public const string AlertSubjectPrefix = "Alerta de Local133: ";

    public static string AlertSubject(AdminAlert alert) => AlertSubjectPrefix + alert.Title;

    /// <param name="siteBaseUrl">Base absoluta del sitio; el botón lleva a <c>{base}{alert.Url}</c>.</param>
    public static string AlertBody(AdminAlert alert, string siteBaseUrl)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var site = siteBaseUrl.Trim().TrimEnd('/');
        return EmailLayout.Render(new EmailContent(
            AlertSubject(alert),
            Preheader: alert.Body,
            Title: alert.Title,
            Paragraphs: [alert.Body, "También la ves en «Alertas» del portal del admin, donde puedes marcarla como resuelta."],
            ActionText: "Ver alerta",
            ActionUrl: site + alert.Url,
            Footer: "Recibiste este correo porque eres admin de Local133. Las alertas críticas siempre salen por correo."),
            site);
    }
}
