using System.Net;
using Local133.Application.Admin.Alerts;
using Local133.Application.Auth;
using Local133.Domain.Alerts;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Areas.Admin.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Admin;

/// <summary>
/// Pantallas del admin de la 9.3: <c>/admin/alertas</c> (historial y resolver), <c>/admin/notificaciones</c> y el tablero;
/// 9.6: el chip «Informativas» y el interruptor «Avisos de operación».
/// </summary>
public class AlertsPageTests(Local133WebFactory factory) : AdminTestBase(factory)
{
    private const string Url = "/admin/alertas";
    private const string NotificationsUrl = "/admin/notificaciones";

    [Theory]
    [InlineData(Url)]
    [InlineData(NotificationsUrl)]
    public async Task Un_vendedor_no_entra(string url)
    {
        var client = await ActiveMerchantAsync(Email);

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Identity/Account/AccessDenied", Location(response));
    }

    [Fact]
    public async Task Sin_resolver_por_defecto_con_los_conteos_de_cada_estado()
    {
        var admin = await AdminAsync();
        var now = DateTimeOffset.UtcNow;
        var pending = await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, now));
        var resolved = await RaiseAsync(AdminAlertMessages.JobFailed("expirar-ventas", "TimeoutException", "La base tardó", now));
        await WithDbAsync(async db =>
        {
            var alert = await db.AdminAlerts.SingleAsync(a => a.Id == resolved);
            alert.Resolve(await db.Users.Where(u => u.Email == AdminEmail).Select(u => u.Id).SingleAsync(), now);
            await db.SaveChangesAsync();
        });

        var html = await GetHtmlAsync(admin, Url);

        Assert.Contains($"data-admin-alert=\"{pending}\"", html);
        Assert.DoesNotContain($"data-admin-alert=\"{resolved}\"", html);
        Assert.Contains("Pey rechazó la API key", html);
        Assert.Contains("data-alert-resolve", html);
        Assert.Matches("data-alert-tab=\"pendientes\"[^>]*>\\s*Sin resolver <span class=\"filter-chip-count[^\"]*\">1</span>", html);
        Assert.Matches("data-alert-tab=\"resueltas\"[^>]*>\\s*Resueltas <span class=\"filter-chip-count[^\"]*\">1</span>", html);
        Assert.Matches("data-alert-tab=\"todas\"[^>]*>\\s*Todas <span class=\"filter-chip-count[^\"]*\">2</span>", html);

        var resolvedHtml = await GetHtmlAsync(admin, Url + "?estado=resueltas");
        Assert.Contains($"data-admin-alert=\"{resolved}\"", resolvedHtml);
        Assert.Contains($"Resuelta por {AdminEmail}", resolvedHtml);
        Assert.DoesNotContain($"data-admin-alert=\"{pending}\"", resolvedHtml);

        Assert.Contains($"data-admin-alert=\"{pending}\"", await GetHtmlAsync(admin, Url + "?estado=todas"));
    }

    [Fact]
    public async Task La_liga_ver_solo_sale_si_lleva_a_otra_pantalla()
    {
        var admin = await AdminAsync();
        await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, DateTimeOffset.UtcNow));
        await RaiseAsync(AdminAlertMessages.UnmatchedPayment("01TXPRUEBA", 150m, "Sin venta.", AdminAlertMessages.WebhookUrl(42)));

        var html = await GetHtmlAsync(admin, Url);

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "data-alert-link"));
        Assert.Contains("href=\"/admin/webhooks/42\" data-alert-link", html);
    }

    [Fact]
    public async Task Resolver_guarda_quien_y_cuando_y_avisa_con_un_toast()
    {
        var admin = await AdminAsync();
        var id = await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, DateTimeOffset.UtcNow));

        var response = await PostFormAsync(admin, Url, new Dictionary<string, string> { ["volver"] = Url + "?estado=todas" }, $"{Url}/{id}/resolver");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(Url + "?estado=todas", Location(response));
        var alert = await WithDbAsync(db => db.AdminAlerts.AsNoTracking().SingleAsync(a => a.Id == id));
        Assert.NotNull(alert.ResolvedAt);
        Assert.Equal(await WithDbAsync(db => db.Users.Where(u => u.Email == AdminEmail).Select(u => u.Id).SingleAsync()), alert.ResolvedByUserId);
        var html = await GetHtmlAsync(admin, Location(response)!);
        Assert.Contains("data-notification=\"success\"", html);
        Assert.Contains(AlertsController.ResolvedMessage, html);
        Assert.Contains("data-alert-resolved=\"true\"", html);
    }

    [Fact]
    public async Task Resolver_regresa_solo_a_esta_pantalla()
    {
        var admin = await AdminAsync();
        var id = await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, DateTimeOffset.UtcNow));

        var response = await PostFormAsync(admin, Url, new Dictionary<string, string> { ["volver"] = "//otro.mx/admin/alertas" }, $"{Url}/{id}/resolver");

        Assert.Equal(Url, Location(response));
    }

    [Fact]
    public async Task Resolver_sin_token_o_una_alerta_que_no_existe_falla()
    {
        var admin = await AdminAsync();
        var id = await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, DateTimeOffset.UtcNow));

        var noToken = await admin.PostAsync($"{Url}/{id}/resolver", new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.Null((await WithDbAsync(db => db.AdminAlerts.AsNoTracking().SingleAsync(a => a.Id == id))).ResolvedAt);

        var missing = await PostFormAsync(admin, Url, new Dictionary<string, string>(), $"{Url}/{id + 1000}/resolver");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Notificaciones_del_admin_muestra_la_tarjeta_del_dispositivo_y_lo_que_avisa()
    {
        var admin = await AdminAsync();

        var html = await GetHtmlAsync(admin, NotificationsUrl);

        Assert.Contains("data-push-page", html);
        Assert.Contains("data-push-available=\"true\"", html);
        Assert.Contains("data-push-state=\"off\"", html);
        Assert.Contains("data-admin-alert-catalog", html);
        // _PushSync en el layout del admin: push.js y el token para la API.
        Assert.Contains("data-push-sync", html);
        Assert.Contains("src=\"/js/push.", html);
        Assert.Contains("href=\"/admin/notificaciones\" aria-current=\"page\"", html);
    }

    [Fact]
    public async Task El_tablero_avisa_de_las_alertas_sin_resolver()
    {
        var admin = await AdminAsync();
        Assert.DoesNotContain("data-dashboard-alerts", await GetHtmlAsync(admin, "/admin/tablero"));

        await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, DateTimeOffset.UtcNow));
        await admin.GetAsync("/admin/tablero?actualizar=true"); // recalcula la caché de 5 min
        var html = await GetHtmlAsync(admin, "/admin/tablero");

        Assert.Contains("data-dashboard-alerts=\"1\"", html);
        Assert.Contains("Hay 1 alerta sin resolver.", html);
    }

    [Fact]
    public async Task Las_informativas_van_en_su_chip_y_no_cuentan_como_sin_resolver()
    {
        var admin = await AdminAsync();
        var now = DateTimeOffset.UtcNow;
        var critical = await RaiseAsync(AdminAlertMessages.PeyAuthentication(1, now));
        var summary = await RaiseAsync(AdminAlertMessages.DailySummary(new DateOnly(2026, 12, 4), 3, 214, 31200m, 3, 897m));

        var html = await GetHtmlAsync(admin, Url);

        Assert.Contains($"data-admin-alert=\"{critical}\"", html);
        Assert.DoesNotContain($"data-admin-alert=\"{summary}\"", html);
        Assert.Matches("data-alert-tab=\"pendientes\"[^>]*>\\s*Sin resolver <span class=\"filter-chip-count[^\"]*\">1</span>", html);
        Assert.Matches("data-alert-tab=\"resueltas\"[^>]*>\\s*Resueltas <span class=\"filter-chip-count[^\"]*\">0</span>", html);
        Assert.Matches("data-alert-tab=\"informativas\"[^>]*>\\s*Informativas <span class=\"filter-chip-count[^\"]*\">1</span>", html);
        Assert.Matches("data-alert-tab=\"todas\"[^>]*>\\s*Todas <span class=\"filter-chip-count[^\"]*\">2</span>", html);

        var informational = await GetHtmlAsync(admin, Url + "?estado=informativas");
        Assert.Contains($"data-admin-alert=\"{summary}\"", informational);
        Assert.DoesNotContain($"data-admin-alert=\"{critical}\"", informational);
        Assert.Contains("data-alert-informational=\"true\"", informational);
        Assert.Contains(">Informativa</span>", informational);
        Assert.Contains("Resumen del 4 de diciembre", informational);
        Assert.DoesNotContain("Marcar como resuelta", informational);
        Assert.DoesNotContain("data-alert-resolved-text", informational);
        Assert.Contains("href=\"/admin/tablero\" data-alert-link", informational);

        Assert.DoesNotContain($"data-admin-alert=\"{summary}\"", await GetHtmlAsync(admin, Url + "?estado=resueltas"));

        await admin.GetAsync("/admin/tablero?actualizar=true");
        Assert.Contains("Hay 1 alerta sin resolver.", await GetHtmlAsync(admin, "/admin/tablero"));
    }

    [Fact]
    public async Task El_admin_apaga_y_prende_los_avisos_de_operacion()
    {
        var admin = await AdminAsync();
        var page = await GetHtmlAsync(admin, NotificationsUrl);
        Assert.Matches("<input[^>]*checked=\"checked\"[^>]*data-pref-admin-operations|<input[^>]*data-pref-admin-operations[^>]*checked", page);
        Assert.Contains("data-admin-preferences", page);

        var off = await PostFormAsync(admin, NotificationsUrl, new Dictionary<string, string>
        {
            ["Preferences.AdminOperations"] = "false",
        }, NotificationsUrl + "/preferencias");

        Assert.Equal(HttpStatusCode.Redirect, off.StatusCode);
        Assert.Equal(NotificationsUrl, Location(off));
        Assert.False((await AdminPreferencesAsync())!.AdminOperations);
        var after = await GetHtmlAsync(admin, NotificationsUrl);
        Assert.Contains(NotificationsController.SavedMessage, after);
        Assert.DoesNotMatch("<input[^>]*checked=\"checked\"[^>]*data-pref-admin-operations", after);

        await PostFormAsync(admin, NotificationsUrl, new Dictionary<string, string>
        {
            ["Preferences.AdminOperations"] = "true",
        }, NotificationsUrl + "/preferencias");
        var saved = await AdminPreferencesAsync();
        Assert.True(saved!.AdminOperations);
        Assert.True(saved.Payments); // lo demás conserva su valor
    }

    [Fact]
    public async Task Guardar_los_avisos_sin_token_falla()
    {
        var admin = await AdminAsync();

        var response = await admin.PostAsync(NotificationsUrl + "/preferencias", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Preferences.AdminOperations"] = "false",
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(await AdminPreferencesAsync());
    }

    private Task<Local133.Domain.Notifications.NotificationPreferences?> AdminPreferencesAsync() => WithDbAsync(async db =>
    {
        var userId = await db.Users.Where(u => u.Email == AdminEmail).Select(u => u.Id).SingleAsync();
        return await db.NotificationPreferences.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId);
    });

    private async Task<int> RaiseAsync(AdminAlertRequest request)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IAdminAlerts>().RaiseAsync(request);
        return Assert.IsType<AdminAlertResult.Created>(result).AlertId;
    }
}
