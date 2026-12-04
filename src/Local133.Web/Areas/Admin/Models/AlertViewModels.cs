using Local133.Domain.Alerts;
using Local133.Web.Models;

namespace Local133.Web.Areas.Admin.Models;

/// <summary>
/// Filtro de estado de <c>/admin/alertas</c> (9.3). Sin valor (o desconocido) ⇒ pendientes. <see cref="Resolved"/> son las
/// que un admin cerró; <see cref="Informational"/>, los avisos que nacen cerrados (9.6: A7, A8, A11, A12).
/// </summary>
public enum AlertStateFilter
{
    Pending,
    Resolved,
    Informational,
    All,
}

public static class AlertUrls
{
    public const string Base = "/admin/alertas";
    public const string StateQueryKey = "estado";

    public static string List(AlertStateFilter state, int? page = null) => Base + AdminQueryString.Build(
        (StateQueryKey, state == AlertStateFilter.Pending ? null : AlertStates.Slug(state)),
        (PageInfo.QueryKey, AdminQueryString.Page(page)));

    public static string Resolve(int id) => $"{Base}/{id.ToString(System.Globalization.CultureInfo.InvariantCulture)}/resolver";
}

public static class AlertStates
{
    public static readonly AlertStateFilter[] All =
        [AlertStateFilter.Pending, AlertStateFilter.Resolved, AlertStateFilter.Informational, AlertStateFilter.All];

    public static AlertStateFilter Parse(string? slug) => slug?.Trim().ToLowerInvariant() switch
    {
        "resueltas" => AlertStateFilter.Resolved,
        "informativas" => AlertStateFilter.Informational,
        "todas" => AlertStateFilter.All,
        _ => AlertStateFilter.Pending,
    };

    public static string Slug(AlertStateFilter state) => state switch
    {
        AlertStateFilter.Resolved => "resueltas",
        AlertStateFilter.Informational => "informativas",
        AlertStateFilter.All => "todas",
        _ => "pendientes",
    };

    public static string Label(AlertStateFilter state) => state switch
    {
        AlertStateFilter.Resolved => "Resueltas",
        AlertStateFilter.Informational => "Informativas",
        AlertStateFilter.All => "Todas",
        _ => "Sin resolver",
    };
}

/// <summary>Textos e insignias de las alertas.</summary>
public static class AlertLabels
{
    public static string Type(AdminAlertType type) => type switch
    {
        AdminAlertType.PeyAuthentication => "API key de Pey",
        AdminAlertType.WebhooksFailing => "Webhooks con errores",
        AdminAlertType.WebhooksMissing => "Sin webhooks",
        AdminAlertType.WebhookSignatures => "Firmas inválidas",
        AdminAlertType.PeyUnavailable => "Pey no responde",
        AdminAlertType.UnmatchedPayment => "Pago sin venta",
        AdminAlertType.JobFailed => "Job fallido",
        AdminAlertType.BankAccountError => "Cuenta bancaria con error",
        AdminAlertType.SubscriptionPaid => "Pago de suscripción",
        AdminAlertType.WaitlistJoined => "Lista de espera",
        AdminAlertType.MerchantSignedUp => "Vendedor nuevo",
        AdminAlertType.DailySummary => "Resumen del día",
        AdminAlertType.PlansExpired => "Vencidos",
        _ => type.ToString(),
    };

    public static string Icon(AdminAlertType type) => type switch
    {
        AdminAlertType.PeyAuthentication => "bi-key",
        AdminAlertType.WebhooksFailing or AdminAlertType.WebhooksMissing or AdminAlertType.WebhookSignatures => "bi-broadcast",
        AdminAlertType.PeyUnavailable => "bi-cloud-slash",
        AdminAlertType.UnmatchedPayment => "bi-cash-coin",
        AdminAlertType.JobFailed => "bi-gear",
        AdminAlertType.BankAccountError => "bi-bank",
        AdminAlertType.SubscriptionPaid => "bi-credit-card",
        AdminAlertType.WaitlistJoined => "bi-hourglass-split",
        AdminAlertType.MerchantSignedUp => "bi-person-plus",
        AdminAlertType.DailySummary => "bi-bar-chart",
        AdminAlertType.PlansExpired => "bi-calendar-x",
        _ => "bi-exclamation-octagon",
    };

    public static string Severity(AdminAlertSeverity severity) =>
        severity == AdminAlertSeverity.Critical ? "Crítica" : "Operación";

    public static string SeverityBadge(AdminAlertSeverity severity) =>
        severity == AdminAlertSeverity.Critical ? "text-bg-danger" : "text-bg-secondary";

    /// <summary>Insignia de la fila: «Informativa» (9.6) o la severidad.</summary>
    public static string Badge(AlertRow row) => row.IsInformational ? "Informativa" : Severity(row.Severity);

    public static string BadgeClass(AlertRow row) => row.IsInformational ? "text-bg-info" : SeverityBadge(row.Severity);

    /// <summary>Color del ícono: informativa azul, resuelta gris, sin resolver rojo.</summary>
    public static string IconClass(AlertRow row) =>
        row.IsInformational ? "text-primary" : row.IsResolved ? "text-body-secondary" : "text-danger";
}

public sealed record AlertRow(
    int Id,
    AdminAlertType Type,
    AdminAlertSeverity Severity,
    string Title,
    string Body,
    string Url,
    string CreatedAtText,
    bool EmailSent,
    bool IsResolved,
    string? ResolvedText,
    bool IsInformational = false)
{
    /// <summary>La liga «Ver» solo si lleva a otra pantalla (A1, A3 y A5 apuntan aquí mismo).</summary>
    public bool HasLink => !Url.StartsWith(AlertUrls.Base, StringComparison.Ordinal);
}

public sealed record AlertListViewModel(
    AlertStateFilter State,
    IReadOnlyList<AlertRow> Rows,
    PageInfo Page,
    IReadOnlyDictionary<AlertStateFilter, int> Counts)
{
    public const int PageSize = 20;

    public string UrlFor(int? page) => AlertUrls.List(State, page);
}
