using Local133.Domain.Common;

namespace Local133.Domain.Alerts;

/// <summary>Qué pasó (9.3). El catálogo está en el diseño de las notificaciones push (A1–A12).</summary>
public enum AdminAlertType
{
    /// <summary>A1: Pey rechazó la API key (401/403): nadie puede cobrar.</summary>
    PeyAuthentication,

    /// <summary>A2: varios webhooks terminaron <c>Failed</c> en poco tiempo.</summary>
    WebhooksFailing,

    /// <summary>A2: no llega ningún webhook y la conciliación sí encontró pagos.</summary>
    WebhooksMissing,

    /// <summary>A2: muchos webhooks rechazados por firma inválida.</summary>
    WebhookSignatures,

    /// <summary>A3: Pey no responde (red, tiempo agotado, 5xx, 429).</summary>
    PeyUnavailable,

    /// <summary>A4: un pago que no corresponde a ninguna venta.</summary>
    UnmatchedPayment,

    /// <summary>A5: un job de Hangfire terminó en <c>Failed</c>.</summary>
    JobFailed,

    /// <summary>A9 (operación, 9.4): la cuenta bancaria de un vendedor pasó a <c>ERROR</c> en CoDi.</summary>
    BankAccountError,
}

/// <summary>
/// <see cref="Critical"/> sale por push y correo y no se puede apagar (A1–A5); <see cref="Operation"/> solo por push
/// y se apaga por categoría (A7–A12, 9.6).
/// </summary>
public enum AdminAlertSeverity
{
    Critical,
    Operation,
}

public static class AdminAlertTypes
{
    public static AdminAlertSeverity SeverityOf(AdminAlertType type) => type switch
    {
        AdminAlertType.PeyAuthentication
            or AdminAlertType.WebhooksFailing
            or AdminAlertType.WebhooksMissing
            or AdminAlertType.WebhookSignatures
            or AdminAlertType.PeyUnavailable
            or AdminAlertType.UnmatchedPayment
            or AdminAlertType.JobFailed => AdminAlertSeverity.Critical,
        _ => AdminAlertSeverity.Operation,
    };
}

/// <summary>
/// Aviso de operación para el admin (9.3), con historial en <c>/admin/alertas</c>. Única por <see cref="DedupKey"/>, que
/// lleva el bloque de la hora (P6): a lo más una por tipo cada hora. No es entidad de negocio: sin filtro de tenant.
/// </summary>
public class AdminAlert : Entity
{
    public const int DedupKeyMaxLength = 200;
    public const int TitleMaxLength = 60;
    public const int BodyMaxLength = 180;
    public const int UrlMaxLength = 300;

    public AdminAlertType Type { get; private set; }

    public AdminAlertSeverity Severity { get; private set; }

    public string DedupKey { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public string Body { get; private set; } = string.Empty;

    /// <summary>Relativa al sitio (<c>/admin/…</c>): la misma va al push y al botón del correo.</summary>
    public string Url { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Cuándo salió el correo a los admins (solo las críticas); <c>null</c> si no salió.</summary>
    public DateTimeOffset? EmailSentAt { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    /// <summary><c>AspNetUsers.Id</c> del admin que la marcó como resuelta.</summary>
    public string? ResolvedByUserId { get; private set; }

    public bool IsResolved => ResolvedAt is not null;

    /// <exception cref="ArgumentException">Llave, título o URL vacíos, o la URL no es relativa.</exception>
    public static AdminAlert Raise(
        AdminAlertType type, string title, string body, string url, string dedupKey, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dedupKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        var cleanUrl = url.Trim();
        if (!IsRelativeUrl(cleanUrl) || cleanUrl.Length > UrlMaxLength)
        {
            throw new ArgumentException("La URL de la alerta debe ser relativa al sitio.", nameof(url));
        }

        var key = dedupKey.Trim();
        if (key.Length > DedupKeyMaxLength)
        {
            throw new ArgumentException($"La llave admite hasta {DedupKeyMaxLength} caracteres.", nameof(dedupKey));
        }

        return new AdminAlert
        {
            Type = type,
            Severity = AdminAlertTypes.SeverityOf(type),
            DedupKey = key,
            Title = Fit(title, TitleMaxLength),
            Body = Fit(string.IsNullOrWhiteSpace(body) ? title : body, BodyMaxLength),
            Url = cleanUrl,
            CreatedAt = now,
        };
    }

    public void MarkEmailSent(DateTimeOffset now) => EmailSentAt ??= now;

    /// <summary>Marca la alerta como resuelta. Si ya lo estaba, no cambia nada y regresa <c>false</c>.</summary>
    public bool Resolve(string userId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (IsResolved)
        {
            return false;
        }

        ResolvedAt = now;
        ResolvedByUserId = userId;
        return true;
    }

    /// <summary>Recorta con «…» para que quepa (los textos los arma el código, pero un motivo puede ser largo).</summary>
    public static string Fit(string text, int maxLength)
    {
        var clean = text.Trim();
        return clean.Length <= maxLength ? clean : clean[..(maxLength - 1)].TrimEnd() + "…";
    }

    private static bool IsRelativeUrl(string url) =>
        url.Length > 0
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
        && !url.Contains('\\', StringComparison.Ordinal);
}
