using System.Net;
using System.Text.RegularExpressions;
using Local133.Application.Sales;
using Local133.Domain.Merchants;
using Local133.Domain.Pey;
using Local133.Domain.Subscriptions;
using Local133.IntegrationTests.Infrastructure;
using Local133.IntegrationTests.Sales;
using Local133.Web.Areas.Merchant.Models;

namespace Local133.IntegrationTests.Merchants;

/// <summary>
/// Experiencia del vendedor adicional (8.6): barra «Cobrar · Ventas · Más», su Inicio, «Más» sin las tarjetas del dueño,
/// avisos de Cobrar sin ligas a pantallas del dueño y el aviso fijo de P6 (plan sin vendedores adicionales).
/// </summary>
public class SellerExperienceTests(Local133WebFactory factory) : SaleFlowTestBase(factory)
{
    private const string SellerEmail = "cajero@prueba.mx";

    /// <summary>Ligas a pantallas del dueño que el vendedor adicional no debe ver (lo llevarían a «Acceso denegado»).</summary>
    private static readonly string[] OwnerLinks =
    [
        "href=\"/app/plan", "href=\"/app/cuenta-bancaria\"", "href=\"/app/mi-informacion\"", "href=\"/app/productos",
        "href=\"/app/tienda\"", "href=\"/app/invita\"", "href=\"/app/vendedores\"",
    ];

    [Fact]
    public async Task La_barra_del_vendedor_adicional_no_tiene_Inicio_y_la_del_dueno_si()
    {
        var owner = await ActiveMerchantAsync(Email);
        await SeedTrialAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);

        Assert.Equal(["Cobrar", "Ventas", "Más"], TabLabels(await GetHtmlAsync(seller, "/app/cobrar")));
        Assert.Equal(["Inicio", "Cobrar", "Ventas", "Más"], TabLabels(await GetHtmlAsync(owner, "/app/cobrar")));
    }

    [Fact]
    public async Task Mas_del_vendedor_adicional_solo_trae_su_cuenta_notificaciones_instalar_y_cerrar_sesion()
    {
        var owner = await ActiveMerchantAsync(Email);
        await SeedTrialAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);

        var html = await GetHtmlAsync(seller, "/app/mas");

        Assert.Contains("data-more-account", html);
        // Notificaciones push (9.1): el dispositivo es de la persona, también del vendedor adicional.
        Assert.Contains("data-more-notifications", html);
        Assert.Contains("data-more-install", html);
        Assert.Contains("data-more-logout", html);
        foreach (var card in new[] { "data-more-profile", "data-more-plan", "data-more-products", "data-more-storefront",
                     "data-more-bank-account", "data-more-sellers", "data-more-invite", "data-more-static-qr" })
        {
            Assert.DoesNotContain(card, html);
        }

        foreach (var link in OwnerLinks)
        {
            Assert.DoesNotContain(link, html);
        }

        // Lista agrupada (ajustes 2026-12-02): solo «Tu cuenta», con sus tres opciones; sin «Tu negocio».
        Assert.DoesNotContain("more-business", html);
        var account = Regex.Match(html, "<section class=\"more-group\" aria-labelledby=\"more-account\">(.*?)</section>", RegexOptions.Singleline);
        Assert.True(account.Success, "No está el grupo «Tu cuenta».");
        Assert.Equal(
            ["data-more-account", "data-more-notifications", "data-more-install", "data-more-logout"],
            Regex.Matches(account.Groups[1].Value, "data-more-(?!list\\b)[a-z-]+").Select(m => m.Value).ToArray());

        // El dueño no tiene «Cerrar sesión» en «Más» (lo tiene en la barra superior) y sí sus tarjetas.
        var ownerHtml = await GetHtmlAsync(owner, "/app/mas");
        Assert.DoesNotContain("data-more-logout", ownerHtml);
        Assert.Contains("data-more-plan", ownerHtml);
    }

    [Fact]
    public async Task Cerrar_sesion_desde_Mas_saca_al_vendedor_adicional()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);
        var html = await GetHtmlAsync(seller, "/app/mas");
        var action = Regex.Match(html, "<form class=\"more-form\"[^>]*action=\"([^\"]+)\"");
        Assert.True(action.Success, "No está el formulario de «Cerrar sesión».");
        var url = WebUtility.HtmlDecode(action.Groups[1].Value);
        Assert.StartsWith("/Identity/Account/Logout", url);

        var logout = await PostFormAsync(seller, "/app/mas", new Dictionary<string, string>(), url);

        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        var after = await seller.GetAsync("/app/cobrar");
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
        Assert.StartsWith("/Identity/Account/Login", Location(after));
    }

    [Fact]
    public async Task Inicio_del_vendedor_adicional_con_su_nombre_el_negocio_y_su_resumen()
    {
        var owner = await ActiveMerchantAsync(Email);
        await SeedTrialAsync(Email);
        await CreateSellerAsync(SellerEmail, Email, displayName: "Juan Pérez López");
        var seller = await SellerClientAsync(SellerEmail);
        var mine = await ChargeAsync(seller, "30.00");
        await AddPaymentAsync(mine, 30m, DateTimeOffset.UtcNow);
        var ownerSale = await ChargeAsync(owner, "100.00");
        await AddPaymentAsync(ownerSale, 100m, DateTimeOffset.UtcNow);

        var html = await GetHtmlAsync(seller, "/app");

        Assert.Contains("data-seller-home", html);
        Assert.Contains("Hola, Juan</h1>", html);
        Assert.Contains("Cobras para <strong class=\"text-body\">Tacos Don Ramón</strong>", html);
        Assert.Contains("data-seller-can-charge", html);
        Assert.Contains("data-day-collected>$30.00<", html);
        Assert.DoesNotContain("data-step", html);
        Assert.DoesNotContain("data-plan-tier", html);
        Assert.DoesNotContain("data-sellers-not-included", html);
        foreach (var link in OwnerLinks)
        {
            Assert.DoesNotContain(link, html);
        }

        // El Inicio del dueño no cambia.
        Assert.Contains("data-plan-tier", await GetHtmlAsync(owner, "/app"));
    }

    [Theory]
    [InlineData(MerchantStatus.BankAccountInReview, ChargeFormViewModel.SellerCannotChargeTitle)]
    [InlineData(MerchantStatus.Suspended, "El negocio está suspendido")]
    [InlineData(MerchantStatus.Disabled, "El negocio está dado de baja")]
    public async Task Si_el_negocio_no_puede_cobrar_el_aviso_no_liga_a_pantallas_del_dueno(MerchantStatus status, string title)
    {
        await ActiveMerchantAsync(Email,
            status == MerchantStatus.BankAccountInReview ? PeyCodiStatus.Processing : PeyCodiStatus.Active, status);
        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);

        foreach (var page in new[] { "/app", "/app/cobrar", "/app/cobrar/productos" })
        {
            var html = await GetHtmlAsync(seller, page);
            Assert.Contains("data-charge-blocked", html);
            Assert.Contains(title, html);
            Assert.DoesNotContain("data-charge-form", html);
            foreach (var link in OwnerLinks)
            {
                Assert.DoesNotContain(link, html);
            }
        }

        Assert.DoesNotContain("data-seller-can-charge", await GetHtmlAsync(seller, "/app"));
    }

    [Theory]
    [InlineData("basico")]
    [InlineData("vencido")]
    public async Task Sin_el_plan_ve_el_aviso_fijo_de_P6_y_ningun_aviso_del_plan_del_dueno(string plan)
    {
        await ActiveMerchantAsync(Email);
        if (plan == "basico")
        {
            await SeedBasicPlanAsync(Email);
        }
        else
        {
            await SeedExpiredPlanAsync(Email);
        }

        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);

        // Cobrar: el aviso en lugar del formulario o del catálogo, una sola vez (el banner no lo repite).
        foreach (var page in new[] { "/app/cobrar", "/app/cobrar/productos" })
        {
            var html = await GetHtmlAsync(seller, page);
            Assert.Single(Regex.Matches(html, "data-sellers-not-included"));
            Assert.Contains(CreateSaleResult.SellersNotIncluded.Message, html);
            Assert.DoesNotContain("data-charge-form", html);
            Assert.DoesNotContain("data-cart-page", html);
            Assert.DoesNotContain("data-plan-expired", html);
            Assert.DoesNotContain("data-cart-pro-required", html);
            Assert.DoesNotContain("data-charge-missing-catalog", html);
        }

        // Inicio, Ventas y Más: el banner con el aviso; nunca «Renovar ahora» ni «Elegir plan».
        foreach (var page in new[] { "/app", "/app/ventas", "/app/mas" })
        {
            var html = await GetHtmlAsync(seller, page);
            Assert.Single(Regex.Matches(html, "data-sellers-not-included"));
            Assert.DoesNotContain("data-plan-banner", html);
            Assert.DoesNotContain("data-seller-can-charge", html);
            foreach (var link in OwnerLinks)
            {
                Assert.DoesNotContain(link, html);
            }
        }
    }

    [Fact]
    public async Task Con_el_plan_vencido_el_corte_no_ofrece_elegir_plan()
    {
        await ActiveMerchantAsync(Email);
        await SeedExpiredPlanAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);

        var html = await GetHtmlAsync(seller, "/app/ventas/corte");

        Assert.Contains("data-cash-cut-locked", html);
        Assert.Contains("El plan del negocio venció", html);
        Assert.DoesNotContain("data-plan-expired-choose", html);
        Assert.DoesNotContain("href=\"/app/plan", html);
    }

    [Fact]
    public async Task En_la_gracia_de_Pro_no_ve_el_banner_del_dueno_y_sigue_cobrando()
    {
        var owner = await ActiveMerchantAsync(Email);
        var now = DateTimeOffset.UtcNow;
        await SeedPlanAsync(Email,
            (SubscriptionPeriodKind.Trial, SubscriptionPlan.Pro, now.AddDays(-46), now.AddDays(-31)),
            (SubscriptionPeriodKind.Paid, SubscriptionPlan.Pro, now.AddDays(-31), now.AddDays(-1)));
        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);

        Assert.Contains("data-plan-banner=\"grace\"", await GetHtmlAsync(owner, "/app/ventas"));
        foreach (var page in new[] { "/app", "/app/cobrar", "/app/ventas", "/app/mas" })
        {
            var html = await GetHtmlAsync(seller, page);
            Assert.DoesNotContain("data-plan-banner", html);
            Assert.DoesNotContain("data-sellers-not-included", html);
        }

        Assert.Contains("data-charge-form", await GetHtmlAsync(seller, "/app/cobrar"));
    }

    [Fact]
    public async Task Con_el_catalogo_vacio_no_le_ofrece_agregar_productos()
    {
        var owner = await ActiveMerchantAsync(Email);
        await SeedTrialAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);

        var html = await GetHtmlAsync(seller, "/app/cobrar/productos");

        Assert.Contains("data-cart-catalog-empty", html);
        Assert.Contains("El negocio todavía no tiene productos", html);
        Assert.DoesNotContain("data-new-product", html);
        Assert.Contains("data-new-product", await GetHtmlAsync(owner, "/app/cobrar/productos"));
    }

    /// <summary>Pestañas de la barra inferior (móvil), en orden.</summary>
    private static string[] TabLabels(string html)
    {
        var tabbar = Regex.Match(html, "<nav class=\"tabbar[^>]*>(.*?)</nav>", RegexOptions.Singleline);
        Assert.True(tabbar.Success, "No está la barra inferior.");
        return Regex.Matches(tabbar.Groups[1].Value, "</i>\\s*([^<]+?)\\s*</a>")
            .Select(m => m.Groups[1].Value).ToArray();
    }
}
