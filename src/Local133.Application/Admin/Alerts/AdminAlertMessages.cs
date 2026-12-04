using System.Globalization;
using Local133.Application.Notifications.Push;
using Local133.Domain.Alerts;
using Local133.Domain.Subscriptions;

namespace Local133.Application.Admin.Alerts;

/// <summary>
/// Textos, URL y llave de cada alerta del admin: críticas (9.3, A1–A5) y de operación (9.4 A9; 9.6 A7, A8, A11 y A12).
/// Nunca llevan la CLABE completa, datos del pagador ni el correo del vendedor.
/// </summary>
public static class AdminAlertMessages
{
    public const string AlertsUrl = "/admin/alertas";
    public const string WebhooksUrl = "/admin/webhooks";
    public const string FailedWebhooksUrl = "/admin/webhooks?estatus=fallidos";
    public const string CustomersUrl = "/admin/clientes";
    public const string WaitlistUrl = "/admin/lista-de-espera";
    public const string DashboardUrl = "/admin/tablero";

    /// <summary>Clientes con el plan vencido (el filtro <c>?plan=vencido</c> del listado).</summary>
    public const string ExpiredCustomersUrl = "/admin/clientes?plan=vencido";

    /// <summary>Título de A8 «registro» (9.6).</summary>
    public const string MerchantSignedUpTitle = "Nuevo vendedor registrado";

    /// <summary>Nombres que caben en el cuerpo de A12 antes de «y N más».</summary>
    public const int ExpiredNamesShown = 3;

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

    /// <summary>A7 (informativa, 9.6): llegó el pago de una suscripción. Liga a la pestaña «Plan» del cliente.</summary>
    /// <param name="startsLater">Pagó antes de su primer cobro (<c>AwaitingTrial</c>): lo pagado empieza al terminar la prueba.</param>
    public static AdminAlertRequest SubscriptionPaid(
        int merchantId, string? name, int subscriptionChargeId, decimal amount, SubscriptionPlan plan,
        SubscriptionPackage package, bool startsLater)
    {
        var body = $"{Who(name)} · {plan.Label()}, {package.Label()}";
        if (startsLater)
        {
            body += " · empieza al terminar su prueba";
        }

        return new AdminAlertRequest(
            AdminAlertType.SubscriptionPaid,
            $"Pago de suscripción: {PaymentReceivedPush.FormatAmount(amount)}",
            AdminAlert.Fit(body, AdminAlert.BodyMaxLength),
            CustomerPlanUrl(merchantId),
            AdminAlertKeys.SubscriptionPaid(subscriptionChargeId));
    }

    /// <summary>A8 (informativa, 9.6): alguien se anotó en la lista de espera.</summary>
    /// <param name="pending">Entradas que esperan invitación, contando esta.</param>
    public static AdminAlertRequest WaitlistJoined(int waitlistEntryId, string name, string? businessType, int pending)
    {
        var who = string.IsNullOrWhiteSpace(businessType) ? Who(name) : $"{Who(name)} · {businessType.Trim()}";
        var waiting = pending == 1 ? "1 esperando invitación." : $"{N(pending)} esperando invitación.";
        return new AdminAlertRequest(
            AdminAlertType.WaitlistJoined,
            "Nueva solicitud en la lista de espera",
            AdminAlert.Fit($"{who}. {waiting}", AdminAlert.BodyMaxLength),
            WaitlistUrl,
            AdminAlertKeys.WaitlistJoined(waitlistEntryId));
    }

    /// <summary>A8 (informativa, 9.6): se registró un vendedor (dueño) nuevo.</summary>
    public static AdminAlertRequest MerchantSignedUp(int merchantId, string? ownerName) => new(
        AdminAlertType.MerchantSignedUp,
        MerchantSignedUpTitle,
        AdminAlert.Fit($"{Who(ownerName)} se registró; falta que dé de alta su cuenta bancaria.", AdminAlert.BodyMaxLength),
        CustomerUrl(merchantId),
        AdminAlertKeys.MerchantSignedUp(merchantId));

    /// <summary>
    /// A11 (informativa, 9.6): resumen del día en México. Sale aunque no haya habido nada (así se sabe que el job corrió).
    /// </summary>
    /// <param name="paidSales">Ventas distintas con pagos en el día (el mismo criterio del tablero).</param>
    /// <param name="collected">Suma de los pagos del día.</param>
    /// <param name="subscriptionCharges">Cargos de la suscripción pagados en el día.</param>
    public static AdminAlertRequest DailySummary(
        DateOnly day, int signups, int paidSales, decimal collected, int subscriptionCharges, decimal subscriptionAmount)
    {
        var parts = new List<string>();
        if (signups > 0)
        {
            parts.Add(signups == 1 ? "1 alta" : $"{N(signups)} altas");
        }

        if (paidSales > 0)
        {
            parts.Add($"{(paidSales == 1 ? "1 cobro" : $"{N(paidSales)} cobros")} ({PaymentReceivedPush.FormatAmount(collected)})");
        }

        if (subscriptionCharges > 0)
        {
            parts.Add($"{PaymentReceivedPush.FormatAmount(subscriptionAmount)} de suscripciones " +
                $"({(subscriptionCharges == 1 ? "1 pago" : $"{N(subscriptionCharges)} pagos")})");
        }

        var body = parts.Count == 0 ? "Sin altas, cobros ni pagos de suscripción." : string.Join(" · ", parts);
        return new AdminAlertRequest(
            AdminAlertType.DailySummary,
            $"Resumen del {day.ToString("d 'de' MMMM", Mexico)}",
            AdminAlert.Fit(body, AdminAlert.BodyMaxLength),
            DashboardUrl,
            AdminAlertKeys.DailySummary(day));
    }

    /// <summary>
    /// A12 (informativa, 9.6): vendedores cuyo plan venció en las últimas 24 h sin renovar. Nombra a los primeros
    /// <see cref="ExpiredNamesShown"/>.
    /// </summary>
    /// <param name="day">Día (en México) de la corrida: va en la llave, una por día.</param>
    /// <param name="names">Nombres de los vendedores (negocio o persona), en el orden en que se muestran.</param>
    public static AdminAlertRequest PlansExpired(DateOnly day, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentOutOfRangeException.ThrowIfZero(names.Count);
        var total = names.Count;
        var shown = names.Take(ExpiredNamesShown).Select(Who).ToList();
        var rest = total - shown.Count;
        var list = rest > 0
            ? $"{string.Join(", ", shown)} y {N(rest)} más"
            : shown.Count == 1 ? shown[0] : $"{string.Join(", ", shown.Take(shown.Count - 1))} y {shown[^1]}";
        return new AdminAlertRequest(
            AdminAlertType.PlansExpired,
            total == 1 ? "1 vendedor venció sin renovar" : $"{N(total)} vendedores vencieron sin renovar",
            AdminAlert.Fit($"En las últimas 24 h: {list}. Ya no pueden cobrar.", AdminAlert.BodyMaxLength),
            ExpiredCustomersUrl,
            AdminAlertKeys.PlansExpired(day));
    }

    /// <summary>Detalle del cliente: <c>/admin/clientes/{id}</c>.</summary>
    public static string CustomerUrl(int merchantId) => $"{CustomersUrl}/{Id(merchantId)}";

    /// <summary>Pestaña «Cuenta» del cliente: <c>/admin/clientes/{id}/cuenta</c>.</summary>
    public static string CustomerAccountUrl(int merchantId) => $"/admin/clientes/{Id(merchantId)}/cuenta";

    /// <summary>Pestaña «Plan» del cliente: <c>/admin/clientes/{id}/plan</c>.</summary>
    public static string CustomerPlanUrl(int merchantId) => $"{CustomerUrl(merchantId)}/plan";

    /// <summary>Webhook del admin: <c>/admin/webhooks/{id}</c>.</summary>
    public static string WebhookUrl(int webhookEventId) => $"{WebhooksUrl}/{Id(webhookEventId)}";

    /// <summary>Venta en Transacciones del admin: <c>/admin/transacciones/ventas/{id}</c>.</summary>
    public static string SaleUrl(int saleId) => $"/admin/transacciones/ventas/{Id(saleId)}";

    /// <summary>Nombre del vendedor o de la persona; sin él, «un vendedor».</summary>
    private static string Who(string? name) => string.IsNullOrWhiteSpace(name) ? "un vendedor" : name.Trim();

    private static string Times(int count) => count == 1 ? "una vez" : $"{N(count)} veces";

    private static string N(int value) => value.ToString("N0", Mexico);

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);
}
