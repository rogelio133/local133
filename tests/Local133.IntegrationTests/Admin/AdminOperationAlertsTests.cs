using System.Net;
using Local133.Application.Admin;
using Local133.Application.Admin.Alerts;
using Local133.Application.Auth;
using Local133.Application.Notifications.Push;
using Local133.Application.Waitlist;
using Local133.Domain.Alerts;
using Local133.Domain.Legal;
using Local133.Domain.Merchants;
using Local133.Domain.Subscriptions;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Jobs;
using Local133.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Admin;

/// <summary>
/// Avisos de operación del admin (9.6): pago de suscripción (A7), lista de espera y registro (A8), resumen del día (A11)
/// y vencidos (A12). Son informativos: solo push (a <c>Admins(Operations: true)</c>), sin correo, y nacen cerrados.
/// </summary>
public class AdminOperationAlertsTests(Local133WebFactory factory) : AdminTestBase(factory)
{
    // --- A7: pago de suscripción ------------------------------------------------------------------------------------

    [Fact]
    public async Task Pago_de_suscripcion_por_webhook_avisa_a_los_admins_solo_por_push()
    {
        await CreateConfirmedUserAsync(AdminEmail, Roles.Admin);
        var client = await TrialMerchantAsync(Email);
        await UpdateMerchantAsync(Email, m => m.BusinessName = "Tacos Don Pepe");
        var merchantId = await MerchantIdAsync(Email);
        var charge = await CreateChargeAsync(client);
        Factory.Push.Reset();

        var status = await WebhookStatusAsync(await PostWebhookAsync(LinkWebhookBody(charge, "paid", (NewTransactionId(), charge.Amount))));

        Assert.Equal("Processed", status);
        var alert = Assert.Single(await AlertsAsync(AdminAlertType.SubscriptionPaid));
        Assert.Equal($"Pago de suscripción: {Money(charge.Amount)}", alert.Title);
        Assert.Equal("Tacos Don Pepe · Pro, 1 mes", alert.Body);
        Assert.Equal($"/admin/clientes/{merchantId}/plan", alert.Url);
        Assert.Equal(AdminAlertKeys.SubscriptionPaid(charge.Id), alert.DedupKey);
        Assert.Equal(AdminAlertSeverity.Operation, alert.Severity);
        Assert.True(alert.IsResolved); // informativa
        Assert.Null(alert.ResolvedByUserId);
        Assert.Null(alert.EmailSentAt);
        Assert.Empty(AlertEmails());

        var (audience, message) = Assert.Single(Factory.Push.Sent, s => s.Audience is PushAudience.Admins);
        Assert.Equal(new PushAudience.Admins(Operations: true), audience);
        Assert.Equal(alert.Url, message.Url);
        Assert.Equal(PushUrgency.Normal, message.Urgency);
    }

    [Fact]
    public async Task El_mismo_pago_repetido_avisa_una_sola_vez()
    {
        var client = await TrialMerchantAsync(Email);
        var charge = await CreateChargeAsync(client);
        var body = LinkWebhookBody(charge, "paid", (NewTransactionId(), charge.Amount));

        await PostWebhookAsync(body);
        await PostWebhookAsync(body);

        Assert.Single(await AlertsAsync(AdminAlertType.SubscriptionPaid));
    }

    [Fact]
    public async Task El_abono_manual_del_admin_no_avisa()
    {
        var client = await TrialMerchantAsync(Email);
        var charge = await CreateChargeAsync(client);

        using (var scope = Factory.Services.CreateScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<IAdminPlanActions>()
                .CreditChargeAsync(await MerchantIdAsync(Email), charge.Id, "Pago visto en Pey", TestAdmin);
            Assert.IsType<AdminPlanResult.Done>(result);
        }

        Assert.Equal(SubscriptionChargeStatus.Paid, (await LoadChargeAsync(charge.Id)).Status);
        Assert.Empty(await AlertsAsync(AdminAlertType.SubscriptionPaid));
    }

    // --- A8: lista de espera y registro -----------------------------------------------------------------------------

    [Fact]
    public async Task Alta_en_la_lista_de_espera_avisa_una_vez()
    {
        await JoinWaitlistAsync("ana@prueba.mx", "Tacos");
        await JoinWaitlistAsync("ANA@prueba.mx", "Tacos"); // repetida: no se guarda ni avisa
        await JoinWaitlistAsync("luis@prueba.mx", null);

        var alerts = await AlertsAsync(AdminAlertType.WaitlistJoined);
        Assert.Equal(2, alerts.Count);
        Assert.Equal("Nueva solicitud en la lista de espera", alerts[0].Title);
        Assert.Equal($"{OwnerName} · Tacos. 1 esperando invitación.", alerts[0].Body);
        Assert.Equal($"{OwnerName}. 2 esperando invitación.", alerts[1].Body);
        Assert.All(alerts, a => Assert.Equal("/admin/lista-de-espera", a.Url));
        Assert.All(alerts, a => Assert.True(a.IsResolved));
        Assert.DoesNotContain(alerts, a => a.Body.Contains("@", StringComparison.Ordinal)); // sin el correo
    }

    [Fact]
    public async Task Registro_de_un_vendedor_avisa_a_los_admins()
    {
        var response = await RegisterAsync(CreateClient(), "nuevo@prueba.mx");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var merchantId = await MerchantIdAsync("nuevo@prueba.mx");
        var alert = Assert.Single(await AlertsAsync(AdminAlertType.MerchantSignedUp));
        Assert.Equal("Nuevo vendedor registrado", alert.Title);
        Assert.Equal($"{OwnerName} se registró; falta que dé de alta su cuenta bancaria.", alert.Body);
        Assert.Equal($"/admin/clientes/{merchantId}", alert.Url);
        Assert.Equal(AdminAlertKeys.MerchantSignedUp(merchantId), alert.DedupKey);
        Assert.Contains(Factory.Push.Sent, s => s.Audience == new PushAudience.Admins(Operations: true) && s.Message.Url == alert.Url);
    }

    // --- A11: resumen del día ---------------------------------------------------------------------------------------

    [Fact]
    public async Task El_resumen_cuenta_lo_del_dia_en_Mexico_y_sale_una_vez()
    {
        // 4 de diciembre, 21:00 en México.
        var now = Mx(2026, 12, 4, 21);
        Factory.Clock.FrozenAt = now;
        await CreateMerchantAsync(Email); // alta de hoy (con el reloj congelado)
        await CreateMerchantAsync(OtherEmail);
        await UpdateMerchantAsync(OtherEmail, m => m.CreatedAt = Mx(2026, 12, 3, 23, 30)); // ayer

        var first = await InsertSaleAsync(Email, 150m, Mx(2026, 12, 4, 10));
        await AddPaymentAsync(first, 150m, Mx(2026, 12, 4, 10, 1));
        var second = await InsertSaleAsync(Email, 50m, Mx(2026, 12, 4, 0, 5));
        await AddPaymentAsync(second, 50m, Mx(2026, 12, 4, 0, 6));
        var yesterday = await InsertSaleAsync(Email, 999m, Mx(2026, 12, 3, 23, 50));
        await AddPaymentAsync(yesterday, 999m, Mx(2026, 12, 3, 23, 59));

        await InsertChargeAsync(Email, 299m, Mx(2026, 12, 4, 9), paidAt: Mx(2026, 12, 4, 12));
        await InsertChargeAsync(OtherEmail, 149m, Mx(2026, 12, 3, 9), paidAt: Mx(2026, 12, 3, 12));
        await InsertChargeAsync(OtherEmail, 149m, Mx(2026, 12, 4, 9)); // sin pagar

        Assert.True(await RunDailySummaryAsync());
        Assert.False(await RunDailySummaryAsync()); // la misma llave del día

        var alert = Assert.Single(await AlertsAsync(AdminAlertType.DailySummary));
        Assert.Equal("Resumen del 4 de diciembre", alert.Title);
        Assert.Equal($"1 alta · 2 cobros ({Money(200m)}) · {Money(299m)} de suscripciones (1 pago)", alert.Body);
        Assert.Equal("/admin/tablero", alert.Url);
        Assert.Equal("admin-summary:2026-12-04", alert.DedupKey);
        Assert.True(alert.IsResolved);
    }

    [Fact]
    public async Task Sin_movimientos_el_resumen_tambien_sale()
    {
        Factory.Clock.FrozenAt = Mx(2026, 12, 4, 21);

        Assert.True(await RunDailySummaryAsync());

        var alert = Assert.Single(await AlertsAsync(AdminAlertType.DailySummary));
        Assert.Equal("Sin altas, cobros ni pagos de suscripción.", alert.Body);
    }

    // --- A12: vencidos ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task El_job_diario_avisa_quien_vencio_en_las_ultimas_24_horas()
    {
        var now = DateTimeOffset.UtcNow;
        Factory.Clock.FrozenAt = now;
        await SeedEndedTrialAsync(Email, "Tacos Uno", now.AddHours(-2));
        await SeedEndedTrialAsync(OtherEmail, "Tacos Dos", now.AddHours(-20));
        await SeedEndedTrialAsync("viejo@prueba.mx", "Tacos Viejos", now.AddDays(-3)); // ya se avisó antes
        await SeedEndedTrialAsync("baja@prueba.mx", "Tacos Baja", now.AddHours(-3));
        await UpdateMerchantAsync("baja@prueba.mx", m => m.Status = MerchantStatus.Disabled);
        await SeedEndedTrialAsync("vigente@prueba.mx", "Tacos Vigentes", now.AddDays(5)); // todavía en prueba

        var result = await RunSubscriptionDailyAsync();
        var again = await RunSubscriptionDailyAsync();

        Assert.Equal(2, result.PlansExpired);
        Assert.Equal(2, again.PlansExpired); // la alerta ya existe: no se repite
        var alert = Assert.Single(await AlertsAsync(AdminAlertType.PlansExpired));
        Assert.Equal("2 vendedores vencieron sin renovar", alert.Title);
        Assert.Equal("En las últimas 24 h: Tacos Uno y Tacos Dos. Ya no pueden cobrar.", alert.Body);
        Assert.Equal("/admin/clientes?plan=vencido", alert.Url);
        Assert.True(alert.IsResolved);
    }

    [Fact]
    public async Task Sin_vencidos_no_hay_alerta()
    {
        var now = DateTimeOffset.UtcNow;
        Factory.Clock.FrozenAt = now;
        await SeedEndedTrialAsync(Email, "Tacos Uno", now.AddDays(2));

        var result = await RunSubscriptionDailyAsync();

        Assert.Equal(0, result.PlansExpired);
        Assert.Empty(await AlertsAsync(AdminAlertType.PlansExpired));
    }

    // --- Ayudas -----------------------------------------------------------------------------------------------------

    private static DateTimeOffset Mx(int year, int month, int day, int hour, int minute = 0) =>
        new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.FromHours(-6)).ToUniversalTime();

    private static string Money(decimal amount) => PaymentReceivedPush.FormatAmount(amount);

    private async Task JoinWaitlistAsync(string email, string? business)
    {
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IWaitlistSignup>().JoinAsync(
            new WaitlistSignupInput(email, OwnerName, business, null, LegalDocuments.CurrentPrivacyNoticeVersion));
    }

    /// <summary>Vendedor con una prueba de 30 días que termina (o terminó) en <paramref name="trialEnd"/>.</summary>
    private async Task SeedEndedTrialAsync(string email, string businessName, DateTimeOffset trialEnd)
    {
        await CreateMerchantAsync(email);
        await UpdateMerchantAsync(email, m => m.BusinessName = businessName);
        var merchantId = await MerchantIdAsync(email);
        await WithDbAsync(async db =>
        {
            db.Subscriptions.Add(Subscription.StartTrial(merchantId, trialEnd.AddDays(-30), trialDays: 30));
            await db.SaveChangesAsync();
        });
    }

    private async Task<bool> RunDailySummaryAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AdminDailySummaryJob>().RunAsync(CancellationToken.None);
    }

    private async Task<SubscriptionDailyRunResult> RunSubscriptionDailyAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SubscriptionDailyJob>().RunAsync(CancellationToken.None);
    }

    private List<SentEmail> AlertEmails() =>
        Factory.Emails.Sent.Where(e => e.Subject.StartsWith(AdminEmails.AlertSubjectPrefix, StringComparison.Ordinal)).ToList();

    private Task<List<AdminAlert>> AlertsAsync(AdminAlertType type) =>
        WithDbAsync(db => db.AdminAlerts.AsNoTracking().Where(a => a.Type == type).OrderBy(a => a.Id).ToListAsync());
}
