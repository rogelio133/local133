using System.Net;
using Local133.Application.BankAccounts;
using Local133.Application.Notifications;
using Local133.Application.Notifications.Push;
using Local133.Application.Subscriptions;
using Local133.Domain.Alerts;
using Local133.Domain.BankAccounts;
using Local133.Domain.Merchants;
using Local133.Domain.Notifications;
using Local133.Domain.Pey;
using Local133.Domain.Subscriptions;
using Local133.Infrastructure.Email;
using Local133.IntegrationTests.Infrastructure;
using Local133.IntegrationTests.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Push;

/// <summary>
/// Cuenta y plan del vendedor (9.4): los avisos del sitio salen también por push al dueño (M3–M6, M8, M13, M14), con
/// «Resúmenes y premios» apagable; la cuenta con error avisa al admin (A9, solo push). El vendedor adicional nunca los
/// recibe.
/// </summary>
public class AccountAndPlanPushTests(Local133WebFactory factory) : SubscriptionPaymentTestBase(factory)
{
    private const string JuanEmail = "cajero@prueba.mx";
    private const string PageUrl = "/app/notificaciones";
    private const string PreferencesUrl = "/app/notificaciones/preferencias";

    // --- NotificationService -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Un_aviso_del_plan_sale_por_push_al_dueno_una_sola_vez()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(JuanEmail, Email);
        var merchantId = await MerchantIdAsync(Email);

        var first = await NotifyAsync(Request(merchantId, NotificationType.SubscriptionDueToday, "sub:prueba"));
        var second = await NotifyAsync(Request(merchantId, NotificationType.SubscriptionDueToday, "sub:prueba"));

        var created = Assert.IsType<NotificationResult.Created>(first);
        Assert.IsType<NotificationResult.AlreadyExists>(second);
        var (audience, message) = Assert.Single(Factory.Push.SentWithoutSignups);
        Assert.Equal(new PushAudience.User(await UserIdAsync(Email)), audience); // nunca al vendedor adicional
        Assert.Equal("Tu plan Pro vence hoy", message.Title);
        Assert.Equal("Renuévalo hoy para no perder Pro.", message.Body);
        Assert.Equal("/app/plan", message.Url);
        Assert.Equal($"notice-{created.NotificationId}", message.Tag);
        Assert.Equal(PushUrgency.Normal, message.Urgency);
    }

    [Fact]
    public async Task La_bienvenida_no_sale_por_push()
    {
        await ActiveMerchantAsync(Email);

        await NotifyAsync(Request(await MerchantIdAsync(Email), NotificationType.Welcome, "bienvenida"));

        Assert.Empty(Factory.Push.SentWithoutSignups);
    }

    [Fact]
    public async Task Con_resumenes_y_premios_apagado_el_resumen_queda_solo_en_el_sitio()
    {
        await ActiveMerchantAsync(Email);
        await SaveSummariesAsync(Email, false);
        var merchantId = await MerchantIdAsync(Email);

        var summary = await NotifyAsync(Request(merchantId, NotificationType.MonthlySummary, "summary:2026-11"));
        await NotifyAsync(Request(merchantId, NotificationType.PlanExpired, "sub:vencido"));

        Assert.IsType<NotificationResult.Created>(summary);
        // El del plan sí sale: no se puede apagar.
        Assert.Equal("sub:vencido", Assert.Single(Factory.Push.SentWithoutSignups).Message.Title);
    }

    [Fact]
    public async Task Los_dias_regalados_por_el_admin_salen_por_push()
    {
        await ActiveMerchantAsync(Email);
        var message = MerchantEmails.DaysGranted(
            "María", SubscriptionPlan.Pro, 30, new DateOnly(2026, 12, 3), new DateOnly(2027, 1, 1), new DateOnly(2026, 12, 3));

        await NotifyAsync(new NotificationRequest(
            await MerchantIdAsync(Email), NotificationType.ProDaysGranted, message.Title, message.Body, MerchantEmails.PlanPath,
            "grant:1", message.Email));

        var push = Assert.Single(Factory.Push.SentWithoutSignups).Message;
        Assert.Equal("Te regalamos 30 días de Pro", push.Title);
        Assert.Equal("Ahora tienes Pro hasta el 1 de enero de 2027.", push.Body);
    }

    // --- Cuenta bancaria (M3, M4 y A9) -------------------------------------------------------------------------------

    [Fact]
    public async Task La_cuenta_que_pasa_a_activa_avisa_en_el_sitio_y_por_push_una_sola_vez()
    {
        await ActiveMerchantAsync(Email, PeyCodiStatus.Pending, MerchantStatus.BankAccountInReview);
        var account = await AccountAsync(Email);
        Factory.Gateway.LookupStatus = PeyCodiStatus.Active;

        await SyncAsync(account.Id);
        await SyncAsync(account.Id);

        var notice = Assert.Single(await NoticesAsync());
        Assert.Equal(NotificationType.BankAccountActive, notice.Type);
        Assert.Equal($"bank:active:{account.PeyBankAccountId}", notice.DedupKey);
        Assert.Equal("/app/cobrar", notice.Url);
        Assert.Null(notice.EmailSentAt); // el correo de activación es aparte y sigue siendo uno
        Assert.Single(ActivationEmails());

        var (audience, message) = Assert.Single(Factory.Push.SentWithoutSignups);
        Assert.Equal(new PushAudience.User(await UserIdAsync(Email)), audience);
        Assert.Equal("Tu cuenta bancaria ya está activa", message.Title);
        Assert.Equal("/app/cobrar", message.Url);
    }

    [Fact]
    public async Task El_webhook_de_cuenta_activa_tambien_avisa()
    {
        await ActiveMerchantAsync(Email, PeyCodiStatus.Processing, MerchantStatus.BankAccountInReview);
        var account = await AccountAsync(Email);

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IBankAccountStatusSync>()
                .ApplyWebhookAsync(account.PeyBankAccountId, PeyCodiStatus.Active);
        }

        Assert.Equal(NotificationType.BankAccountActive, Assert.Single(await NoticesAsync()).Type);
        Assert.Single(Factory.Push.SentWithoutSignups);
    }

    [Fact]
    public async Task El_alta_activa_de_inmediato_avisa()
    {
        Factory.Gateway.RegisterStatus = PeyCodiStatus.Active;
        await CreateMerchantAsync(Email);
        var client = CreateClient();
        await LoginAsync(client, Email);

        var response = await PostFormAsync(client, "/app/cuenta-bancaria", new Dictionary<string, string>
        {
            ["Input.Entity"] = nameof(PeyEntity.Person),
            ["Input.HolderName"] = "Ramón Orraca Lascurain",
            ["Input.Clabe"] = TestClabe,
            ["Input.Alias"] = "Tacos Don Ramón",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(NotificationType.BankAccountActive, Assert.Single(await NoticesAsync()).Type);
        Assert.Equal("Tu cuenta bancaria ya está activa", Assert.Single(Factory.Push.SentWithoutSignups).Message.Title);
    }

    [Fact]
    public async Task La_cuenta_con_error_avisa_al_dueno_con_correo_y_al_admin_solo_por_push()
    {
        await ActiveMerchantAsync(Email, PeyCodiStatus.Pending, MerchantStatus.BankAccountInReview);
        await CreateConfirmedUserAsync("admin94@prueba.mx", Local133.Application.Auth.Roles.Admin);
        var account = await AccountAsync(Email);
        Factory.Gateway.LookupStatus = PeyCodiStatus.Error;
        Factory.Gateway.LookupErrorMessage = "La CLABE no pertenece al titular";

        await SyncAsync(account.Id);
        await SyncAsync(account.Id);

        var notice = Assert.Single(await NoticesAsync());
        Assert.Equal(NotificationType.BankAccountError, notice.Type);
        Assert.StartsWith($"bank:error:{account.PeyBankAccountId}:", notice.DedupKey, StringComparison.Ordinal);
        Assert.Equal("/app/cuenta-bancaria", notice.Url);
        Assert.NotNull(notice.EmailSentAt);
        var email = Factory.Emails.Last(Email);
        Assert.Equal("Tu cuenta bancaria tiene un problema · Local133", email.Subject);
        Assert.Equal("http://localhost:5231/app/cuenta-bancaria", email.Link);
        Assert.Contains(Clabe.Mask(account.Clabe), System.Net.WebUtility.HtmlDecode(email.Html));
        Assert.DoesNotContain(account.Clabe, email.Html);

        // Sin los avisos informativos de la 9.6 (cada vendedor creado deja su «Vendedor nuevo»).
        var alert = Assert.Single(await WithDbAsync(db => db.AdminAlerts.AsNoTracking().ToListAsync()), a => !a.IsInformational);
        Assert.Equal(AdminAlertType.BankAccountError, alert.Type);
        Assert.Equal(AdminAlertSeverity.Operation, alert.Severity);
        Assert.Equal("La cuenta bancaria de Tacos Don Ramón pasó a ERROR", alert.Title);
        Assert.Equal($"/admin/clientes/{account.MerchantId}/cuenta", alert.Url);
        Assert.Null(alert.EmailSentAt);
        Assert.DoesNotContain(Factory.Emails.Sent, e => e.To == "admin94@prueba.mx");

        var ownerUserId = await UserIdAsync(Email);
        var sent = Factory.Push.SentWithoutSignups.ToList();
        Assert.Equal(2, sent.Count);
        Assert.Contains(sent, p => p.Audience == new PushAudience.User(ownerUserId)
            && p.Message.Title == "Tu cuenta bancaria tiene un problema" && p.Message.Url == "/app/cuenta-bancaria");
        Assert.Contains(sent, p => p.Audience is PushAudience.Admins && p.Message.Urgency == PushUrgency.Normal);

        var admin = CreateClient();
        await LoginAsync(admin, "admin94@prueba.mx");
        var alerts = await GetHtmlAsync(admin, "/admin/alertas");
        Assert.Contains("Cuenta bancaria con error", alerts);
        Assert.Contains("bi-bank", alerts);
        Assert.Contains("Operación", alerts);
    }

    [Fact]
    public async Task Al_reenviar_la_CLABE_la_nueva_activacion_vuelve_a_avisar()
    {
        await ActiveMerchantAsync(Email, PeyCodiStatus.Pending, MerchantStatus.BankAccountInReview);
        var account = await AccountAsync(Email);
        Factory.Gateway.LookupStatus = PeyCodiStatus.Active;
        await SyncAsync(account.Id);
        await WithDbAsync(async db =>
        {
            var row = await db.BankAccounts.IgnoreQueryFilters().SingleAsync(b => b.Id == account.Id);
            row.Resubmit(row.HolderName, row.Clabe, row.Alias, row.Entity, "01PEYNUEVA00000000000000", PeyCodiStatus.Pending, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        });

        await SyncAsync(account.Id);

        var keys = (await NoticesAsync()).Select(n => n.DedupKey).ToList();
        Assert.Equal([$"bank:active:{account.PeyBankAccountId}", "bank:active:01PEYNUEVA00000000000000"], keys);
        Assert.Equal(2, Factory.Push.SentWithoutSignups.Count);
    }

    // --- Pago de la suscripción (M6) ---------------------------------------------------------------------------------

    [Fact]
    public async Task El_pago_de_la_suscripcion_deja_el_aviso_y_el_push()
    {
        var client = await TrialMerchantAsync(Email);
        var charge = await CreateChargeAsync(client);
        Factory.Push.Reset();

        await PostWebhookAsync(LinkWebhookBody(charge, "paid", (NewTransactionId(), 149m)));

        var subscription = await LoadSubscriptionAsync(Email);
        var lastDay = Local133.Domain.Common.MexicoTime.DateOf(subscription.ProUntil.AddTicks(-1));
        var notice = Assert.Single(await NoticesAsync(), n => n.Type == NotificationType.SubscriptionPaid);
        Assert.Equal($"sub:paid:{charge.Id}", notice.DedupKey);
        Assert.Equal("/app/plan", notice.Url);
        Assert.Null(notice.EmailSentAt); // el correo «Recibimos tu pago» sale aparte, como antes
        Assert.Equal(MerchantEmails.SubscriptionPaidSubject, Factory.Emails.Last(Email).Subject);

        var push = Assert.Single(Factory.Push.SentWithoutSignups, s => s.Audience is PushAudience.User).Message;
        Assert.Equal("Recibimos tu pago", push.Title);
        // A7 (9.6): y el aviso de operación a los admins.
        Assert.Single(Factory.Push.SentWithoutSignups, s => s.Audience == new PushAudience.Admins(Operations: true));
        Assert.Equal($"Tu plan Pro sigue hasta el {lastDay.ToString("d 'de' MMMM 'de' yyyy", System.Globalization.CultureInfo.GetCultureInfo("es-MX"))}.", push.Body);
    }

    [Fact]
    public async Task Pagar_antes_del_primer_cobro_dice_que_empieza_despues_de_la_prueba()
    {
        var payment = new SubscriptionPaymentCredited(
            1, 7, SubscriptionPlan.Basic, SubscriptionPackage.OneMonth, 99m, null, null, null, false, null, null);

        var (title, body) = MerchantEmails.SubscriptionPaidNotice(payment);

        Assert.Equal("Recibimos tu pago", title);
        Assert.Equal("Tu plan Básico empieza cuando termine tu prueba.", body);
    }

    // --- Preferencias -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task El_dueno_ve_y_guarda_resumenes_y_premios()
    {
        var client = await ActiveMerchantAsync(Email);
        var html = await GetHtmlAsync(client, PageUrl);
        Assert.Contains("data-pref-summaries", html);
        Assert.Contains("Resúmenes y premios", System.Net.WebUtility.HtmlDecode(html));
        Assert.Contains("data-pref-always", html);

        var response = await PostFormAsync(client, PageUrl, new Dictionary<string, string>
        {
            ["Preferences.Payments"] = "true",
            ["Preferences.HideAmounts"] = "false",
            ["Preferences.SummariesAndRewards"] = "false",
        }, PreferencesUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.False((await PreferencesOfAsync(Email))!.SummariesAndRewards);
    }

    [Fact]
    public async Task El_vendedor_adicional_no_ve_ni_cambia_resumenes_y_premios()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(JuanEmail, Email);
        var client = await SellerClientAsync(JuanEmail);
        var html = await GetHtmlAsync(client, PageUrl);
        Assert.DoesNotContain("data-pref-summaries", html);
        Assert.DoesNotContain("data-pref-always", html);

        await PostFormAsync(client, PageUrl, new Dictionary<string, string>
        {
            ["Preferences.Payments"] = "true",
            ["Preferences.SummariesAndRewards"] = "false",
        }, PreferencesUrl);

        Assert.True((await PreferencesOfAsync(JuanEmail))!.SummariesAndRewards);
    }

    // --- Ayudas ------------------------------------------------------------------------------------------------------

    private static NotificationRequest Request(int merchantId, NotificationType type, string key) => type switch
    {
        NotificationType.SubscriptionDueToday => new(merchantId, type, "Tu plan Pro vence hoy", "Renuévalo hoy para no perder Pro.", "/app/plan", key),
        _ => new(merchantId, type, key, "Texto del aviso.", "/app/plan", key),
    };

    private async Task<NotificationResult> NotifyAsync(NotificationRequest request)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<INotificationService>().NotifyAsync(request);
    }

    private async Task SyncAsync(int bankAccountId)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IBankAccountStatusSync>().SyncAsync(bankAccountId);
        Assert.IsType<BankAccountStatusSyncResult.Synced>(result);
    }

    private Task<Local133.Domain.BankAccounts.BankAccount> AccountAsync(string email) => WithDbAsync(async db =>
    {
        var merchant = await MerchantOfAsync(db, email);
        return await db.BankAccounts.IgnoreQueryFilters().AsNoTracking().SingleAsync(b => b.MerchantId == merchant.Id);
    });

    private Task<List<Notification>> NoticesAsync() =>
        WithDbAsync(db => db.Notifications.IgnoreQueryFilters().AsNoTracking().OrderBy(n => n.Id).ToListAsync());

    private Task<string> UserIdAsync(string email) =>
        WithDbAsync(db => db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync());

    private Task<NotificationPreferences?> PreferencesOfAsync(string email) => WithDbAsync(async db =>
    {
        var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
        return await db.NotificationPreferences.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId);
    });

    private Task SaveSummariesAsync(string email, bool summariesAndRewards) => WithDbAsync(async db =>
    {
        var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
        var preferences = NotificationPreferences.Defaults(userId);
        preferences.Update(payments: true, paymentsBySellers: true, hideAmounts: false, summariesAndRewards, adminOperations: true, DateTimeOffset.UtcNow);
        db.NotificationPreferences.Add(preferences);
        await db.SaveChangesAsync();
    });
}
