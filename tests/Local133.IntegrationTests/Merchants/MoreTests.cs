using System.Net;
using System.Text.RegularExpressions;
using Local133.Domain.Subscriptions;
using Local133.IntegrationTests.Infrastructure;
using Local133.IntegrationTests.Sales;

namespace Local133.IntegrationTests.Merchants;

/// <summary>
/// «Más» (/app/mas) como lista agrupada (ajustes 2026-12-02): cada renglón liga a su pantalla y va en su grupo («Tu
/// negocio» o «Tu cuenta»), «Mi plan» lleva la etiqueta del plan, «Invita y gana» flota con los días del parámetro,
/// «Contraseña y email» lleva a Manage dentro del portal (ajustes 2026-12-03) y el QR del puesto sigue apagado.
/// </summary>
public class MoreTests(Local133WebFactory factory) : SaleFlowTestBase(factory)
{
    private const string Url = "/app/mas";

    public static TheoryData<string, string> Cards => new()
    {
        { "data-more-profile", "/app/mi-informacion" },
        { "data-more-plan", "/app/plan" },
        { "data-more-products", "/app/productos" },
        { "data-more-storefront", "/app/tienda" },
        { "data-more-bank-account", "/app/cuenta-bancaria" },
        { "data-more-invite", "/app/invita" },
        { "data-more-sellers", "/app/vendedores" },
        { "data-more-account", "/Identity/Account/Manage/ChangePassword" },
        { "data-more-notifications", "/app/notificaciones" },
    };

    [Theory]
    [MemberData(nameof(Cards))]
    public async Task Cada_tarjeta_liga_a_su_pantalla(string attribute, string href)
    {
        var client = await MerchantClientAsync(Email);

        var html = await GetHtmlAsync(client, Url);

        var card = Regex.Match(html, $"<a class=\"more-(?:row|invite)\" href=\"([^\"]*)\" {attribute}>");
        Assert.True(card.Success, $"No hay renglón con {attribute}.");
        Assert.Equal(href, card.Groups[1].Value);
    }

    [Fact]
    public async Task Los_renglones_van_en_su_grupo()
    {
        var client = await MerchantClientAsync(Email);

        var html = await GetHtmlAsync(client, Url);

        Assert.Equal(
            ["data-more-profile", "data-more-products", "data-more-storefront", "data-more-sellers", "data-more-static-qr"],
            RowsOf(html, "more-business"));
        Assert.Equal(
            ["data-more-plan", "data-more-bank-account", "data-more-account", "data-more-notifications", "data-more-install"],
            RowsOf(html, "more-account"));
        // «Invita y gana» va fuera de los grupos (hija directa de .more-page, para que flote).
        Assert.Matches("</section>\\s*<a class=\"more-invite\"", html);
        Assert.DoesNotContain("more-card", html);
    }

    [Fact]
    public async Task Mas_carga_las_fuentes_de_la_portada_y_las_demas_pantallas_no()
    {
        var client = await MerchantClientAsync(Email);

        Assert.Contains("family=Baloo+2", await GetHtmlAsync(client, Url));
        Assert.DoesNotContain("family=Baloo+2", await GetHtmlAsync(client, "/app"));
    }

    [Fact]
    public async Task El_QR_del_puesto_sigue_apagado()
    {
        var client = await MerchantClientAsync(Email);

        var html = await GetHtmlAsync(client, Url);

        var card = Regex.Match(html, "<div class=\"more-row is-disabled\" aria-disabled=\"true\" data-more-static-qr>(.*?)</li>", RegexOptions.Singleline);
        Assert.True(card.Success);
        Assert.DoesNotContain("href", card.Groups[1].Value);
        Assert.Contains("<span class=\"more-soon\" data-coming-soon>Próximamente</span>", card.Groups[1].Value);
    }

    [Fact]
    public async Task Instalar_app_es_un_boton_oculto_hasta_que_se_pueda_instalar()
    {
        var client = await MerchantClientAsync(Email);

        var html = await GetHtmlAsync(client, Url);

        // pwa.js la muestra con beforeinstallprompt (o en iOS); sin JS ni soporte se queda oculta (punto 12).
        Assert.Matches(
            "<li data-pwa-install hidden>\\s*<button type=\"button\" class=\"more-row\" data-more-install>",
            html);
        Assert.Contains("data-pwa-ios-modal", html);
        Assert.Contains("Agregar a inicio", html);
    }

    [Fact]
    public async Task Catalogo_en_linea_no_lleva_etiqueta()
    {
        var client = await MerchantClientAsync(Email);
        await SeedTrialAsync(Email);

        var html = await GetHtmlAsync(client, Url);

        var row = Regex.Match(html, "data-more-storefront>(.*?)</a>", RegexOptions.Singleline);
        Assert.True(row.Success);
        Assert.DoesNotContain("more-row-badge", row.Groups[1].Value);
        Assert.DoesNotContain("Pro<", row.Groups[1].Value);
    }

    public enum SeededPlan
    {
        Trial,
        Basic,
        Pro,
        Expired,
    }

    [Theory]
    [InlineData(SeededPlan.Trial, "Prueba Pro", "")]
    [InlineData(SeededPlan.Basic, "Básico", "")]
    [InlineData(SeededPlan.Pro, "Pro", "")]
    [InlineData(SeededPlan.Expired, "Vencido", "text-bg-danger")]
    public async Task Mi_plan_muestra_la_etiqueta_del_plan(SeededPlan seeded, string label, string badgeClass)
    {
        var client = await MerchantClientAsync(Email);
        var now = DateTimeOffset.UtcNow;
        await (seeded switch
        {
            SeededPlan.Trial => SeedTrialAsync(Email),
            SeededPlan.Basic => SeedBasicPlanAsync(Email),
            SeededPlan.Pro => SeedPlanAsync(Email,
                (SubscriptionPeriodKind.Trial, SubscriptionPlan.Pro, now.AddDays(-25), now.AddDays(-10)),
                (SubscriptionPeriodKind.Paid, SubscriptionPlan.Pro, now.AddDays(-5), now.AddDays(25))),
            _ => SeedExpiredPlanAsync(Email),
        });

        var html = await GetHtmlAsync(client, Url);

        var badge = Regex.Match(html, "data-more-plan>.*?<span class=\"more-row-badge ?([^\"]*)\" data-more-badge>([^<]*)</span>", RegexOptions.Singleline);
        Assert.True(badge.Success, "«Mi plan» no tiene etiqueta.");
        Assert.Equal(label, badge.Groups[2].Value);
        Assert.Equal(badgeClass, badge.Groups[1].Value.Trim());
    }

    [Fact]
    public async Task Mi_plan_no_lleva_etiqueta_en_el_onboarding()
    {
        var client = await MerchantClientAsync(Email);

        var html = await GetHtmlAsync(client, Url);

        Assert.DoesNotContain("data-more-badge", html);
    }

    [Fact]
    public async Task Invita_y_gana_muestra_los_dias_del_parametro()
    {
        var client = await MerchantClientAsync(Email);

        await WithSettingsAsync(s => s.ReferralRewardDays = 15, async () =>
        {
            var html = await GetHtmlAsync(client, Url);
            Assert.Contains(
                "<span class=\"more-invite-days\" aria-label=\"15 días de premio por invitado\" data-more-reward-days>+15</span>",
                html);
        });

        await WithSettingsAsync(s => s.ReferralRewardDays = 1, async () =>
            Assert.Contains("aria-label=\"1 día de premio por invitado\"", await GetHtmlAsync(client, Url)));

        // Con 0 no se pinta el número, pero la tarjeta sigue.
        await WithSettingsAsync(s => s.ReferralRewardDays = 0, async () =>
        {
            var html = await GetHtmlAsync(client, Url);
            Assert.Contains("data-more-invite", html);
            Assert.DoesNotContain("data-more-reward-days", html);
        });
    }

    [Fact]
    public async Task Contrasena_y_email_dice_su_titulo_y_subtitulo()
    {
        var client = await MerchantClientAsync(Email);

        var html = await GetHtmlAsync(client, Url);

        var row = Regex.Match(html, "data-more-account>(.*?)</a>", RegexOptions.Singleline);
        Assert.True(row.Success);
        Assert.Contains("<span class=\"more-row-title\">Contraseña y email</span>", row.Groups[1].Value);
        Assert.Contains("<span class=\"more-row-text\">Cambia tu contraseña y email.</span>", row.Groups[1].Value);
    }

    [Theory]
    [InlineData(ManageChangePassword)]
    [InlineData(ManageEmail)]
    public async Task Contrasena_y_email_se_ve_dentro_del_portal_con_Mas_activa(string page)
    {
        var client = await MerchantClientAsync(Email);

        var response = await client.GetAsync(page);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        // Barra inferior del vendedor (ajustes 2026-12-03) con «Más» activa y regreso a «Más».
        Assert.Contains("<a class=\"nav-link active\" href=\"/app/mas\" aria-current=\"page\">", html);
        Assert.Contains("data-manage-merchant", html);
        Assert.Contains("<h1 class=\"h4 mb-1\">Contraseña y email</h1>", html);
        Assert.Contains("Cambia tu contraseña y email", html);
        // Menú: solo Contraseña y Correo.
        Assert.Contains("id=\"change-password\"", html);
        Assert.Contains("id=\"email\"", html);
        Assert.DoesNotContain("id=\"profile\"", html);
        Assert.DoesNotContain("Manage/ExternalLogins", html);
        Assert.DoesNotContain(">Mi cuenta</h1>", html);
    }

    [Fact]
    public async Task Correo_no_pinta_el_cuadro_de_errores_vacio()
    {
        var client = await MerchantClientAsync(Email);

        var html = await GetHtmlAsync(client, ManageEmail);

        Assert.DoesNotContain("validation-summary", html);
        Assert.Contains("id=\"change-email-button\"", html);
    }

    [Fact]
    public async Task Contrasena_y_email_abre_con_el_plan_vencido()
    {
        // Con el plan vencido _MerchantLayout pintaría el banner, cuyas vistas no encuentra una Razor Page.
        var client = await MerchantClientAsync(Email);
        await SeedExpiredPlanAsync(Email);

        var response = await client.GetAsync(ManageChangePassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("data-manage-merchant", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task El_vendedor_adicional_ve_Contrasena_y_email_con_su_barra()
    {
        const string sellerEmail = "vendedor-mas@ejemplo.com";
        await CreateMerchantAsync(Email);
        await SeedBasicPlanAsync(Email);
        await CreateSellerAsync(sellerEmail, Email);
        var client = await SellerClientAsync(sellerEmail);

        var response = await client.GetAsync(ManageChangePassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("data-manage-merchant", html);
        Assert.Contains("<a class=\"nav-link active\" href=\"/app/mas\" aria-current=\"page\">", html);
        // Su barra: Cobrar · Ventas · Más, sin Inicio.
        var tabbar = Regex.Match(html, "<nav class=\"tabbar[^\"]*\"[^>]*>(.*?)</nav>", RegexOptions.Singleline);
        Assert.True(tabbar.Success, "Falta la barra inferior.");
        Assert.Equal(["/app/cobrar", "/app/ventas", "/app/mas"],
            Regex.Matches(tabbar.Groups[1].Value, "href=\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToArray());
    }

    private const string ManageChangePassword = "/Identity/Account/Manage/ChangePassword";
    private const string ManageEmail = "/Identity/Account/Manage/Email";

    /// <summary>Atributos <c>data-more-*</c> de los renglones del grupo, en orden.</summary>
    private static string[] RowsOf(string html, string groupId)
    {
        var group = Regex.Match(html, $"<section class=\"more-group\" aria-labelledby=\"{groupId}\">(.*?)</section>", RegexOptions.Singleline);
        Assert.True(group.Success, $"No está el grupo {groupId}.");
        return Regex.Matches(group.Groups[1].Value, "data-more-(?!list\\b|badge\\b)[a-z-]+").Select(m => m.Value).ToArray();
    }

    private async Task<HttpClient> MerchantClientAsync(string email)
    {
        await CreateMerchantAsync(email);
        var client = CreateClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, email)).StatusCode);
        return client;
    }
}
