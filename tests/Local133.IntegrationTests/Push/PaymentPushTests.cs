using System.Net;
using Local133.Application.Notifications.Push;
using Local133.Domain.Notifications;
using Local133.IntegrationTests.Infrastructure;
using Local133.IntegrationTests.Sales;
using Local133.Web.Areas.Merchant.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Local133.IntegrationTests.Push;

/// <summary>
/// «Pago recibido» (M1, 9.2): al pasar la venta a pagada se encola un push a quien cobró y, si cobró un vendedor
/// adicional, al dueño; con las preferencias de cada uno. También la pantalla de preferencias y la tarjeta P3.
/// </summary>
public class PaymentPushTests(Local133WebFactory factory) : SaleFlowTestBase(factory)
{
    private const string JuanEmail = "cajero@prueba.mx";
    private const string PreferencesUrl = "/app/notificaciones/preferencias";
    private const string PageUrl = "/app/notificaciones";

    // --- Envío -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pago_de_QR_avisa_al_dueno_con_el_monto()
    {
        var client = await ActiveMerchantAsync(Email);
        var sale = await ChargeAsync(client, "150.00");

        Assert.Equal("Processed", await WebhookStatusAsync(await PostWebhookAsync(QrPaymentBodyFor(sale))));

        var (audience, message) = Assert.Single(Factory.Push.SentWithoutSignups);
        Assert.Equal(new PushAudience.User(await UserIdAsync(Email)), audience);
        Assert.Equal("Recibiste $150.00", message.Title);
        Assert.Equal($"Venta {sale.Folio}", message.Body);
        Assert.Equal($"/app/ventas/{sale.Id}", message.Url);
        Assert.Equal($"sale-{sale.Id}", message.Tag);
        Assert.Equal(PushUrgency.High, message.Urgency);
        Assert.Equal(TimeSpan.FromHours(1), message.TimeToLive);
    }

    [Fact]
    public async Task Pago_de_un_cobro_por_celular_tambien_avisa()
    {
        var client = await ActiveMerchantAsync(Email);
        var sale = await ChargeByPhoneAsync(client, amount: "89.50");

        Assert.Equal("Processed", await WebhookStatusAsync(await PostWebhookAsync(PushPaymentBodyFor(sale))));

        Assert.Equal("Recibiste $89.50", Assert.Single(Factory.Push.SentWithoutSignups).Message.Title);
    }

    [Fact]
    public async Task El_monto_del_aviso_es_el_del_pago()
    {
        var client = await ActiveMerchantAsync(Email);
        var sale = await ChargeAsync(client, "150.00");

        await PostWebhookAsync(QrPaymentBodyFor(sale, amount: 1234.5m));

        Assert.Equal("Recibiste $1,234.50", Assert.Single(Factory.Push.SentWithoutSignups).Message.Title);
    }

    [Fact]
    public async Task Pago_de_un_vendedor_adicional_avisa_al_vendedor_y_al_dueno_y_a_nadie_mas()
    {
        await ActiveMerchantAsync(Email);
        await ActiveMerchantAsync(OtherEmail);
        await CreateSellerAsync(JuanEmail, Email);
        var sale = await ChargeAsync(await SellerClientAsync(JuanEmail));

        Assert.Equal("Processed", await WebhookStatusAsync(await PostWebhookAsync(QrPaymentBodyFor(sale))));

        var juanUser = new PushAudience.User(await UserIdAsync(JuanEmail));
        var ownerUser = new PushAudience.User(await UserIdAsync(Email));
        var sent = Factory.Push.SentWithoutSignups.ToArray();
        Assert.Equal(2, sent.Length);
        Assert.Equal($"Venta {sale.Folio}", Assert.Single(sent, s => s.Audience == juanUser).Message.Body);
        Assert.Equal($"Venta {sale.Folio} · Cobró Juan Pérez", Assert.Single(sent, s => s.Audience == ownerUser).Message.Body);
    }

    [Fact]
    public async Task El_dueno_sin_cobros_de_sus_vendedores_solo_deja_el_aviso_del_vendedor()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(JuanEmail, Email);
        await SavePreferencesAsync(Email, payments: true, paymentsBySellers: false, hideAmounts: false);
        var sale = await ChargeAsync(await SellerClientAsync(JuanEmail));

        await PostWebhookAsync(QrPaymentBodyFor(sale));

        Assert.Equal(new PushAudience.User(await UserIdAsync(JuanEmail)), Assert.Single(Factory.Push.SentWithoutSignups).Audience);
    }

    [Fact]
    public async Task El_vendedor_desactivado_no_recibe_el_aviso_pero_el_dueno_si()
    {
        await ActiveMerchantAsync(Email);
        var juanId = await CreateSellerAsync(JuanEmail, Email);
        var sale = await ChargeAsync(await SellerClientAsync(JuanEmail));
        await SetSellerActiveAsync(juanId, active: false);

        await PostWebhookAsync(QrPaymentBodyFor(sale));

        Assert.Equal(new PushAudience.User(await UserIdAsync(Email)), Assert.Single(Factory.Push.SentWithoutSignups).Audience);
    }

    [Fact]
    public async Task Con_cobros_apagados_no_avisa()
    {
        var client = await ActiveMerchantAsync(Email);
        await SavePreferencesAsync(Email, payments: false, paymentsBySellers: true, hideAmounts: false);
        var sale = await ChargeAsync(client);

        Assert.Equal("Processed", await WebhookStatusAsync(await PostWebhookAsync(QrPaymentBodyFor(sale))));

        Assert.Empty(Factory.Push.SentWithoutSignups);
    }

    [Fact]
    public async Task Ocultar_montos_quita_el_monto()
    {
        var client = await ActiveMerchantAsync(Email);
        await SavePreferencesAsync(Email, payments: true, paymentsBySellers: true, hideAmounts: true);
        var sale = await ChargeAsync(client);

        await PostWebhookAsync(QrPaymentBodyFor(sale));

        var message = Assert.Single(Factory.Push.SentWithoutSignups).Message;
        Assert.Equal("Recibiste un pago", message.Title);
        Assert.DoesNotContain("150", message.Title + message.Body);
    }

    [Fact]
    public async Task Webhook_duplicado_y_pago_adicional_no_vuelven_a_avisar()
    {
        var client = await ActiveMerchantAsync(Email);
        var sale = await ChargeAsync(client);
        var body = QrPaymentBodyFor(sale);
        var webhookId = NewWebhookId();

        await PostWebhookAsync(body, webhookId);
        await PostWebhookAsync(body, webhookId);
        await PostWebhookAsync(body);
        await PostWebhookAsync(QrPaymentBodyFor(sale, NewTransactionId()));

        Assert.Single(Factory.Push.SentWithoutSignups);
        Assert.Equal(2, await WithDbAsync(db => db.Payments.CountAsync(p => p.SaleId == sale.Id)));
    }

    [Fact]
    public async Task Pago_sin_venta_no_avisa_al_vendedor()
    {
        await ActiveMerchantAsync(Email);

        await PostWebhookAsync(QrPaymentBody(NewTransactionId(), "qr-desconocido", 150m, external: null));

        // Solo la alerta A4 a los admins (9.3); ningún vendedor recibe nada.
        var (audience, _) = Assert.Single(Factory.Push.SentWithoutSignups);
        Assert.IsType<PushAudience.Admins>(audience);
    }

    // --- Preferencias ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task El_dueno_sin_vendedores_ve_cobros_y_ocultar_montos()
    {
        var client = await ActiveMerchantAsync(Email);

        var html = await GetHtmlAsync(client, PageUrl);

        Assert.Contains("data-pref-payments", html);
        Assert.Contains("data-pref-hide-amounts", html);
        Assert.DoesNotContain("data-pref-sellers", html);
    }

    [Fact]
    public async Task El_dueno_guarda_sus_preferencias()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(JuanEmail, Email);
        var client = CreateClient();
        await LoginAsync(client, Email);
        Assert.Contains("data-pref-sellers", await GetHtmlAsync(client, PageUrl));

        var response = await PostFormAsync(client, PageUrl, new Dictionary<string, string>
        {
            ["Preferences.Payments"] = "false",
            ["Preferences.PaymentsBySellers"] = "false",
            ["Preferences.HideAmounts"] = "true",
        }, PreferencesUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(PageUrl, Location(response));
        var saved = await PreferencesOfAsync(Email);
        Assert.False(saved!.Payments);
        Assert.False(saved.PaymentsBySellers);
        Assert.True(saved.HideAmounts);
        Assert.Contains(NotificationsController.SavedMessage, await GetHtmlAsync(client, PageUrl));
    }

    [Fact]
    public async Task El_vendedor_adicional_no_cambia_los_cobros_de_vendedores()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(JuanEmail, Email);
        var client = await SellerClientAsync(JuanEmail);
        Assert.DoesNotContain("data-pref-sellers", await GetHtmlAsync(client, PageUrl));

        var response = await PostFormAsync(client, PageUrl, new Dictionary<string, string>
        {
            ["Preferences.Payments"] = "true",
            ["Preferences.PaymentsBySellers"] = "false",
            ["Preferences.HideAmounts"] = "true",
        }, PreferencesUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var saved = await PreferencesOfAsync(JuanEmail);
        Assert.True(saved!.Payments);
        Assert.True(saved.PaymentsBySellers);
        Assert.True(saved.HideAmounts);
    }

    [Fact]
    public async Task Sin_antiforgery_no_guarda()
    {
        var client = await ActiveMerchantAsync(Email);

        var response = await client.PostAsync(PreferencesUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Preferences.Payments"] = "false",
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(await PreferencesOfAsync(Email));
    }

    [Fact]
    public async Task Anonimo_va_al_login()
    {
        var response = await CreateClient().GetAsync(PageUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Identity/Account/Login", Location(response));
    }

    // --- Tarjeta P3 --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task La_venta_trae_la_tarjeta_para_activar_las_notificaciones()
    {
        var client = await ActiveMerchantAsync(Email);
        var sale = await ChargeAsync(client);
        await PostWebhookAsync(QrPaymentBodyFor(sale));

        var html = await GetHtmlAsync(client, SaleUrl(sale.Id));

        Assert.Contains("data-push-offer", html);
        Assert.Contains("¿Te avisamos cuando te paguen?", html);
    }

    // --- Ayudas ------------------------------------------------------------------------------------------------------

    private Task<string> UserIdAsync(string email) =>
        WithDbAsync(db => db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync());

    private Task<NotificationPreferences?> PreferencesOfAsync(string email) => WithDbAsync(async db =>
    {
        var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
        return await db.NotificationPreferences.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId);
    });

    private Task SavePreferencesAsync(string email, bool payments, bool paymentsBySellers, bool hideAmounts) =>
        WithDbAsync(async db =>
        {
            var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
            var preferences = NotificationPreferences.Defaults(userId);
            preferences.Update(payments, paymentsBySellers, hideAmounts, summariesAndRewards: true, adminOperations: true, DateTimeOffset.UtcNow);
            db.NotificationPreferences.Add(preferences);
            await db.SaveChangesAsync();
        });
}
