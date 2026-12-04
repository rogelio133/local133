using System.Net;
using Local133.Application.Admin.Alerts;
using Local133.Application.Auth;
using Local133.Application.Notifications.Push;
using Local133.Domain.Alerts;
using Local133.Domain.Webhooks;
using Local133.Infrastructure.Admin.Alerts;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Jobs;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Local133.IntegrationTests.Admin;

/// <summary>
/// Alertas críticas del admin (9.3): <see cref="IAdminAlerts"/> (alerta, push a los admins y correo) y sus disparadores
/// A1–A5. Los jobs y el monitor se llaman directo.
/// </summary>
public class AdminAlertsTests(Local133WebFactory factory) : AdminTestBase(factory)
{
    private const string SecondAdminEmail = "admin2@prueba.mx";

    // --- IAdminAlerts -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Guarda_la_alerta_manda_push_a_los_admins_y_correo_a_cada_admin()
    {
        await CreateConfirmedUserAsync(AdminEmail, Roles.Admin);
        await CreateConfirmedUserAsync(SecondAdminEmail, Roles.Admin);
        await CreateMerchantAsync(Email);
        var now = Freeze();

        var result = await RaiseAsync(AdminAlertMessages.PeyUnavailable(7, 10, now));

        var created = Assert.IsType<AdminAlertResult.Created>(result);
        Assert.Equal(2, created.EmailsSent);
        var alert = Assert.Single(await AlertsAsync());
        Assert.Equal(AdminAlertType.PeyUnavailable, alert.Type);
        Assert.Equal(AdminAlertSeverity.Critical, alert.Severity);
        Assert.Equal("Pey no responde: 7 fallas en 10 min", alert.Title);
        Assert.Equal(AdminAlertKeys.PeyUnavailable(now), alert.DedupKey);
        Assert.NotNull(alert.EmailSentAt);

        var (audience, message) = Assert.Single(CriticalPushes());
        Assert.IsType<PushAudience.Admins>(audience);
        Assert.Equal(alert.Title, message.Title);
        Assert.Equal("/admin/alertas", message.Url);
        Assert.Equal($"alert-{alert.Id}", message.Tag);
        Assert.Equal(PushUrgency.High, message.Urgency);

        var emails = AlertEmails();
        Assert.Equal([AdminEmail, SecondAdminEmail], emails.Select(e => e.To).Order());
        Assert.All(emails, e => Assert.EndsWith("/admin/alertas", e.Link));
        Assert.DoesNotContain(Factory.Emails.Sent, e => e.To == Email);
    }

    [Fact]
    public async Task Con_la_misma_llave_no_se_repite_ni_el_push_ni_el_correo()
    {
        await CreateConfirmedUserAsync(AdminEmail, Roles.Admin);
        var frozen = Freeze();
        // El inicio de la hora: «+20 min» no puede cruzar a la hora siguiente (fallaba de :40 a :59).
        var now = new DateTimeOffset(frozen.Year, frozen.Month, frozen.Day, frozen.Hour, 0, 0, TimeSpan.Zero);

        Assert.IsType<AdminAlertResult.Created>(await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, now)));
        Assert.IsType<AdminAlertResult.AlreadyExists>(await RaiseAsync(AdminAlertMessages.PeyAuthentication(3, now.AddMinutes(20))));

        Assert.Single(await AlertsAsync());
        Assert.Single(CriticalPushes());
        Assert.Single(AlertEmails());
    }

    [Fact]
    public async Task En_la_hora_siguiente_sale_otra()
    {
        var now = Freeze();

        await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, now));
        await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, now.AddHours(1)));

        Assert.Equal(2, (await AlertsAsync()).Count);
    }

    [Fact]
    public async Task Sin_admins_la_alerta_se_guarda_sin_correo()
    {
        var result = await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, Freeze()));

        Assert.Equal(0, Assert.IsType<AdminAlertResult.Created>(result).EmailsSent);
        Assert.Null(Assert.Single(await AlertsAsync()).EmailSentAt);
        Assert.Single(CriticalPushes());
    }

    [Fact]
    public async Task Si_falla_el_correo_la_alerta_queda_guardada()
    {
        await CreateConfirmedUserAsync(AdminEmail, Roles.Admin);
        Factory.Emails.FailWith = new HttpRequestException("Resend no responde");

        var result = await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, Freeze()));

        Assert.Equal(0, Assert.IsType<AdminAlertResult.Created>(result).EmailsSent);
        Assert.Null(Assert.Single(await AlertsAsync()).EmailSentAt);
    }

    // --- A1, A3 y firmas inválidas (señales en memoria) -------------------------------------------------------------

    [Fact]
    public async Task Pey_no_disponible_avisa_desde_la_quinta_falla_y_una_vez_por_hora()
    {
        Freeze();
        var signals = Signals();
        for (var i = 0; i < 4; i++)
        {
            signals.PeyUnavailable();
        }

        Assert.Equal(0, await CheckSignalsAsync());

        signals.PeyUnavailable();
        Assert.Equal(1, await CheckSignalsAsync());
        Assert.Equal(0, await CheckSignalsAsync());

        var alert = Assert.Single(await AlertsAsync());
        Assert.Equal(AdminAlertType.PeyUnavailable, alert.Type);
        Assert.Equal("Pey no responde: 5 fallas en 10 min", alert.Title);
    }

    [Fact]
    public async Task Un_rechazo_de_la_api_key_basta_para_avisar()
    {
        Freeze();
        Signals().PeyAuthenticationFailed();

        Assert.Equal(1, await CheckSignalsAsync());

        var alert = Assert.Single(await AlertsAsync());
        Assert.Equal(AdminAlertType.PeyAuthentication, alert.Type);
        Assert.Equal("Pey rechazó la API key", alert.Title);
        Assert.Equal("/admin/alertas", alert.Url);
    }

    [Fact]
    public async Task Las_fallas_viejas_ya_no_cuentan()
    {
        var now = Freeze();
        var signals = Signals();
        for (var i = 0; i < 5; i++)
        {
            signals.PeyUnavailable();
        }

        Factory.Clock.FrozenAt = now.AddMinutes(11);

        Assert.Equal(0, await CheckSignalsAsync());
    }

    [Fact]
    public async Task Diez_webhooks_con_firma_invalida_avisan()
    {
        Freeze();
        var client = CreateClient();
        for (var i = 0; i < 9; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await PostWebhookAsync("{}", secret: "whsec_otro", client: client)).StatusCode);
        }

        Assert.Equal(0, await CheckSignalsAsync());

        await PostWebhookAsync("{}", secret: "whsec_otro", client: client);
        Assert.Equal(1, await CheckSignalsAsync());

        var alert = Assert.Single(await AlertsAsync());
        Assert.Equal(AdminAlertType.WebhookSignatures, alert.Type);
        Assert.Equal("Firmas inválidas: 10 en 15 min", alert.Title);
        Assert.Equal("/admin/webhooks", alert.Url);
    }

    // --- A2 en la base (vigilar-webhooks) ---------------------------------------------------------------------------

    [Fact]
    public async Task Cinco_webhooks_fallidos_en_15_minutos_avisan()
    {
        var now = Freeze();
        for (var i = 0; i < 5; i++)
        {
            await InsertWebhookEventAsync("codi.qr.payment_received", "{}", now.AddMinutes(-3 - i), WebhookEventStatus.Failed);
        }

        Assert.Equal(1, await RunWebhookWatchAsync());
        Assert.Equal(0, await RunWebhookWatchAsync());

        var alert = Assert.Single(await AlertsAsync());
        Assert.Equal(AdminAlertType.WebhooksFailing, alert.Type);
        Assert.Equal("Webhooks con errores: 5 fallidos en 15 min", alert.Title);
        Assert.Equal("/admin/webhooks?estatus=fallidos", alert.Url);
    }

    [Fact]
    public async Task Cuatro_fallidos_o_fallidos_viejos_no_avisan()
    {
        var now = Freeze();
        for (var i = 0; i < 4; i++)
        {
            await InsertWebhookEventAsync("codi.qr.payment_received", "{}", now.AddMinutes(-2), WebhookEventStatus.Failed);
        }

        await InsertWebhookEventAsync("codi.qr.payment_received", "{}", now.AddMinutes(-20), WebhookEventStatus.Failed);
        await InsertWebhookEventAsync("codi.qr.payment_received", "{}", now.AddMinutes(-1), WebhookEventStatus.Processed);

        Assert.Equal(0, await RunWebhookWatchAsync());
        Assert.Empty(await AlertsAsync());
    }

    [Fact]
    public async Task Sin_webhooks_en_tres_horas_y_con_pagos_de_la_conciliacion_avisa()
    {
        var now = Freeze();
        await ActiveMerchantAsync(Email);
        var sale = await InsertSaleAsync(Email, 150m, now.AddHours(-1));
        await AddPaymentAsync(sale, 150m, now.AddMinutes(-30));
        await InsertWebhookEventAsync("codi.qr.payment_received", "{}", now.AddHours(-4), WebhookEventStatus.Processed);

        Assert.Equal(1, await RunWebhookWatchAsync());

        var alert = Assert.Single(await AlertsAsync());
        Assert.Equal(AdminAlertType.WebhooksMissing, alert.Type);
        Assert.Equal("Sin webhooks en 3 h", alert.Title);
        Assert.Contains("registró 1 pago", alert.Body);
    }

    [Fact]
    public async Task Con_un_webhook_reciente_o_sin_pagos_no_avisa_que_faltan()
    {
        var now = Freeze();
        Assert.Equal(0, await RunWebhookWatchAsync()); // sin webhooks ni pagos

        await ActiveMerchantAsync(Email);
        var sale = await InsertSaleAsync(Email, 150m, now.AddHours(-1));
        await AddPaymentAsync(sale, 150m, now.AddMinutes(-30));
        await InsertWebhookEventAsync("bank.account.updated", "{}", now.AddHours(-2), WebhookEventStatus.Processed);

        Assert.Equal(0, await RunWebhookWatchAsync());
        Assert.Empty(await AlertsAsync());
    }

    // --- A4: pago sin venta -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Webhook_de_pago_sin_venta_avisa_con_la_liga_al_webhook_una_sola_vez()
    {
        var admin = await AdminAsync();
        var transactionId = NewTransactionId();
        var body = QrPaymentBody(transactionId, "IDC-QUE-NO-EXISTE", 150m, external: null);
        var webhookId = NewWebhookId();

        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(body, webhookId)).StatusCode);

        var webhook = await WithDbAsync(db => db.WebhookEvents.AsNoTracking().SingleAsync(e => e.WebhookId == webhookId));
        Assert.Equal(WebhookEventStatus.Failed, webhook.Status);
        var alert = Assert.Single(await AlertsAsync());
        Assert.Equal(AdminAlertType.UnmatchedPayment, alert.Type);
        Assert.Equal("Pago de $150.00 sin venta", alert.Title);
        Assert.StartsWith($"Transacción {transactionId} · ", alert.Body);
        Assert.Equal($"/admin/webhooks/{webhook.Id}", alert.Url);
        Assert.Equal(AdminAlertKeys.UnmatchedPayment(transactionId), alert.DedupKey);
        Assert.IsType<PushAudience.Admins>(Assert.Single(CriticalPushes()).Audience);
        Assert.Single(AlertEmails(), e => e.To == AdminEmail);

        // Reintento de Pey, otra entrega de la misma transacción y reproceso del admin: la misma alerta.
        await PostWebhookAsync(body, webhookId);
        await PostWebhookAsync(body);
        var detail = $"/admin/webhooks/{webhook.Id}";
        await PostFormAsync(admin, detail, new Dictionary<string, string> { ["Confirm.Note"] = "Revisar" }, $"{detail}/reprocesar");

        Assert.Single(await AlertsAsync());
        Assert.Single(CriticalPushes());
    }

    [Fact]
    public async Task Un_pago_que_si_tiene_venta_no_avisa()
    {
        var client = await ActiveMerchantAsync(Email);
        var sale = await ChargeAsync(client);

        await PostWebhookAsync(QrPaymentBodyFor(sale));

        Assert.Empty(await AlertsAsync());
    }

    // --- A5: job fallido --------------------------------------------------------------------------------------------

    [Fact]
    public async Task Un_job_fallido_avisa_con_su_nombre_y_la_excepcion()
    {
        await CreateConfirmedUserAsync(AdminEmail, Roles.Admin);
        var now = Freeze();
        var filter = new JobFailureAlertFilter(
            Factory.Services.GetRequiredService<IServiceScopeFactory>(), Factory.Clock, NullLogger<JobFailureAlertFilter>.Instance);

        Assert.IsType<AdminAlertResult.Created>(
            await filter.NotifyFailedAsync(PaymentReconciliationJob.RecurringJobId, new InvalidOperationException("La base no responde")));
        Assert.IsType<AdminAlertResult.AlreadyExists>(
            await filter.NotifyFailedAsync(PaymentReconciliationJob.RecurringJobId, new InvalidOperationException("Otra vez")));

        var alert = Assert.Single(await AlertsAsync());
        Assert.Equal(AdminAlertType.JobFailed, alert.Type);
        Assert.Equal("Falló el job conciliar-pagos", alert.Title);
        Assert.Equal("InvalidOperationException: La base no responde", alert.Body);
        Assert.Equal(AdminAlertKeys.JobFailed("conciliar-pagos", now), alert.DedupKey);
        Assert.Single(AlertEmails(), e => e.To == AdminEmail);
    }

    // --- Ayudas -----------------------------------------------------------------------------------------------------

    /// <summary>Congela el reloj (las llaves llevan la hora: así una prueba no cruza de una hora a otra).</summary>
    private DateTimeOffset Freeze()
    {
        var now = DateTimeOffset.UtcNow;
        Factory.Clock.FrozenAt = now;
        return now;
    }

    private OperationSignals Signals() => Factory.Services.GetRequiredService<OperationSignals>();

    private async Task<AdminAlertResult> RaiseAsync(AdminAlertRequest request)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAdminAlerts>().RaiseAsync(request);
    }

    private async Task<int> CheckSignalsAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OperationSignalsCheck>().RunAsync();
    }

    private async Task<int> RunWebhookWatchAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WebhookWatchJob>().RunAsync(CancellationToken.None);
    }

    private List<SentEmail> AlertEmails() =>
        Factory.Emails.Sent.Where(e => e.Subject.StartsWith(AdminEmails.AlertSubjectPrefix, StringComparison.Ordinal)).ToList();

    /// <summary>
    /// Las alertas de esta prueba, sin las informativas de la 9.6: cada vendedor que se crea con
    /// <c>CreateMerchantAsync</c> deja su aviso «Vendedor nuevo» (A8).
    /// </summary>
    private Task<List<AdminAlert>> AlertsAsync()
    {
        var informational = AdminAlertTypes.Informational.ToList();
        return WithDbAsync(db => db.AdminAlerts.AsNoTracking()
            .Where(a => !informational.Contains(a.Type)).OrderBy(a => a.Id).ToListAsync());
    }

    /// <summary>Pushes de las alertas críticas (sin los avisos de operación de la 9.6, que van a <c>Admins(Operations: true)</c>).</summary>
    private List<(PushAudience Audience, PushMessage Message)> CriticalPushes() =>
        Factory.Push.Sent.Where(s => s.Audience == new PushAudience.Admins()).ToList();
}
