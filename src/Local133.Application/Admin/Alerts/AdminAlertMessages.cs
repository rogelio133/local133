using System.Globalization;
using Local133.Application.Notifications.Push;
using Local133.Domain.Alerts;

namespace Local133.Application.Admin.Alerts;

/// <summary>Textos, URL y llave de cada alerta crítica del admin (9.3, A1–A5).</summary>
public static class AdminAlertMessages
{
    public const string AlertsUrl = "/admin/alertas";
    public const string WebhooksUrl = "/admin/webhooks";
    public const string FailedWebhooksUrl = "/admin/webhooks?estatus=fallidos";

    private static readonly CultureInfo Mexico = CultureInfo.GetCultureInfo("es-MX");

    /// <summary>A1.</summary>
    public static AdminAlertRequest PeyAuthentication(int failures, DateTimeOffset now) => new(
        AdminAlertType.PeyAuthentication,
        "Pey rechazó la API key",
        $"Nadie puede cobrar hasta corregirla. Pey respondió 401/403 {Times(failures)} en los últimos minutos.",
        AlertsUrl,
        AdminAlertKeys.PeyAuthentication(now));

    /// <summary>A3.</summary>
    public static AdminAlertRequest PeyUnavailable(int failures, int windowMinutes, DateTimeOffset now) => new(
        AdminAlertType.PeyUnavailable,
        $"Pey no responde: {N(failures)} fallas en {N(windowMinutes)} min",
        "Los cobros y la conciliación pueden fallar. Revisa el estado de Pey y el log del sitio.",
        AlertsUrl,
        AdminAlertKeys.PeyUnavailable(now));

    /// <summary>A2: webhooks <c>Failed</c>.</summary>
    public static AdminAlertRequest WebhooksFailing(int failed, int windowMinutes, DateTimeOffset now) => new(
        AdminAlertType.WebhooksFailing,
        $"Webhooks con errores: {N(failed)} fallidos en {N(windowMinutes)} min",
        "Revisa la bitácora de webhooks: puede haber pagos o cuentas sin registrar.",
        FailedWebhooksUrl,
        AdminAlertKeys.WebhooksFailing(now));

    /// <summary>A2: sin webhooks y con pagos encontrados por la conciliación.</summary>
    public static AdminAlertRequest WebhooksMissing(int hours, int reconciledPayments, DateTimeOffset now) => new(
        AdminAlertType.WebhooksMissing,
        $"Sin webhooks en {N(hours)} h",
        $"La conciliación registró {N(reconciledPayments)} {(reconciledPayments == 1 ? "pago" : "pagos")} que no llegaron por webhook. Revisa la URL del webhook en Pey.",
        WebhooksUrl,
        AdminAlertKeys.WebhooksMissing(now));

    /// <summary>A2: firmas inválidas.</summary>
    public static AdminAlertRequest WebhookSignatures(int rejected, int windowMinutes, DateTimeOffset now) => new(
        AdminAlertType.WebhookSignatures,
        $"Firmas inválidas: {N(rejected)} en {N(windowMinutes)} min",
        "El webhook rechazó peticiones sin firma válida. Revisa el secreto (Pey:WebhookSecret) o si alguien está probando el endpoint.",
        WebhooksUrl,
        AdminAlertKeys.WebhookSignatures(now));

    /// <summary>A4. <paramref name="url"/>: el webhook o la venta conciliada.</summary>
    public static AdminAlertRequest UnmatchedPayment(string peyTransactionId, decimal amount, string reason, string url) => new(
        AdminAlertType.UnmatchedPayment,
        $"Pago de {PaymentReceivedPush.FormatAmount(amount)} sin venta",
        AdminAlert.Fit($"Transacción {peyTransactionId} · {reason}", AdminAlert.BodyMaxLength),
        url,
        AdminAlertKeys.UnmatchedPayment(peyTransactionId));

    /// <summary>A5.</summary>
    public static AdminAlertRequest JobFailed(string jobName, string? exceptionType, string? exceptionMessage, DateTimeOffset now)
    {
        var detail = exceptionType is null
            ? "Revisa el log del sitio."
            : string.IsNullOrWhiteSpace(exceptionMessage) ? exceptionType : $"{exceptionType}: {exceptionMessage}";
        return new AdminAlertRequest(
            AdminAlertType.JobFailed,
            AdminAlert.Fit($"Falló el job {jobName}", AdminAlert.TitleMaxLength),
            AdminAlert.Fit(detail, AdminAlert.BodyMaxLength),
            AlertsUrl,
            AdminAlertKeys.JobFailed(jobName, now));
    }

    /// <summary>
    /// A9 (operación, 9.4): la cuenta bancaria de un vendedor pasó a ERROR. Liga a la pestaña «Cuenta» del cliente.
    /// </summary>
    /// <param name="businessName">Nombre del negocio; sin él, «un vendedor».</param>
    /// <param name="maskedClabe">CLABE enmascarada (<c>Clabe.Mask</c>); nunca la completa.</param>
    /// <param name="day">Día (en México) en que pasó a ERROR: va en la llave, una por cuenta y día.</param>
    public static AdminAlertRequest BankAccountError(
        int merchantId, string? businessName, int bankAccountId, string maskedClabe, DateOnly day)
    {
        var who = string.IsNullOrWhiteSpace(businessName) ? "un vendedor" : businessName.Trim();
        return new AdminAlertRequest(
            AdminAlertType.BankAccountError,
            AdminAlert.Fit($"La cuenta bancaria de {who} pasó a ERROR", AdminAlert.TitleMaxLength),
            $"CoDi rechazó la CLABE {maskedClabe}. El vendedor ya recibió el aviso.",
            CustomerAccountUrl(merchantId),
            AdminAlertKeys.BankAccountError(bankAccountId, day));
    }

    /// <summary>Pestaña «Cuenta» del cliente: <c>/admin/clientes/{id}/cuenta</c>.</summary>
    public static string CustomerAccountUrl(int merchantId) => $"/admin/clientes/{Id(merchantId)}/cuenta";

    /// <summary>Webhook del admin: <c>/admin/webhooks/{id}</c>.</summary>
    public static string WebhookUrl(int webhookEventId) => $"{WebhooksUrl}/{Id(webhookEventId)}";

    /// <summary>Venta en Transacciones del admin: <c>/admin/transacciones/ventas/{id}</c>.</summary>
    public static string SaleUrl(int saleId) => $"/admin/transacciones/ventas/{Id(saleId)}";

    private static string Times(int count) => count == 1 ? "una vez" : $"{N(count)} veces";

    private static string N(int value) => value.ToString("N0", Mexico);

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);
}
