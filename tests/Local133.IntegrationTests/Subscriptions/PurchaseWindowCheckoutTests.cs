using System.Net;
using Local133.Domain.Subscriptions;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Areas.Merchant.Models;
using Microsoft.EntityFrameworkCore;

namespace Local133.IntegrationTests.Subscriptions;

/// <summary>
/// Ventana de compra (2026-11-28): con plan vigente solo se compra 3 días antes de vencer (15 en el anual); en la prueba,
/// la gracia y vencido, siempre; con Básico mensual, Pro cuando quiera. Lo aplica el servidor: fuera de la ventana no hay
/// paquetes, ni resumen con «Pagar», ni cargo, ni llamada a Pey. «Mi plan» tiene un solo botón a la lista de planes.
/// </summary>
public class PurchaseWindowCheckoutTests(Local133WebFactory factory) : SubscriptionPaymentTestBase(factory)
{
    private const string AcquireButton = "href=\"/app/plan/checkout\" data-plan-action=\"acquire\">Adquirir plan<";

    private const string RenewButton = "href=\"/app/plan/checkout\" data-plan-action=\"renew\">Renovar plan<";

    /// <summary>Pro pagado (de un paquete de 1 mes) que vence dentro de <paramref name="daysLeft"/> días.</summary>
    private Task SeedProAsync(int daysLeft, SubscriptionPlan plan = SubscriptionPlan.Pro)
    {
        var now = DateTimeOffset.UtcNow;
        return SeedPlanAsync(Email,
            (SubscriptionPeriodKind.Trial, SubscriptionPlan.Pro, now.AddDays(-60), now.AddDays(-45)),
            (SubscriptionPeriodKind.Paid, plan, now.AddDays(-5), now.AddDays(daysLeft)));
    }

    private Task SetLastPackageAsync(SubscriptionPackage package) => WithDbAsync(async db =>
    {
        var merchant = await MerchantOfAsync(db, Email);
        var subscription = await db.Subscriptions.IgnoreQueryFilters().SingleAsync(s => s.MerchantId == merchant.Id);
        subscription.LastPackage = package;
        await db.SaveChangesAsync();
    });

    [Fact]
    public async Task En_la_prueba_el_boton_dice_Adquirir_plan_y_lleva_a_la_lista()
    {
        var client = await TrialMerchantAsync(Email);

        var plan = WebUtility.HtmlDecode(await GetHtmlAsync(client, PlanUrl));

        Assert.Contains(AcquireButton, plan);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(plan, "data-plan-action="));
        Assert.DoesNotContain("data-plan-renew-opens", plan);
    }

    [Fact]
    public async Task Fuera_de_la_ventana_no_hay_boton_paquetes_ni_cargo()
    {
        var client = await ActiveMerchantAsync(Email);
        await SeedProAsync(daysLeft: 10);

        var plan = WebUtility.HtmlDecode(await GetHtmlAsync(client, PlanUrl));
        var list = WebUtility.HtmlDecode(await GetHtmlAsync(client, CheckoutUrl));
        var summary = WebUtility.HtmlDecode(await GetHtmlAsync(client, SummaryUrl(SubscriptionPlan.Pro, SubscriptionPackage.OneMonth)));
        var response = await PayAsync(client, SubscriptionPackage.OneMonth, SubscriptionPlan.Pro, expectedTotal: "149.00");
        var after = WebUtility.HtmlDecode(await GetHtmlAsync(client, Location(response)!));

        Assert.DoesNotContain("data-plan-action=", plan);
        Assert.Contains("data-plan-renew-opens", plan);
        Assert.Contains("Podrás renovar tu plan a partir del", plan);
        Assert.DoesNotContain("data-plan-upgrade-anytime", plan);

        Assert.DoesNotContain("data-plan-offer=", list);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(list, "data-plan-window-closed").Count);
        Assert.Contains("Podrás adquirir Pro a partir del", list);
        Assert.Contains("Podrás adquirir Básico a partir del", list);

        Assert.Contains("data-checkout-not-allowed", summary);
        Assert.Contains("Podrás renovar tu plan a partir del", summary);
        Assert.DoesNotContain("data-checkout-form", summary);

        Assert.Equal(SummaryUrl(SubscriptionPlan.Pro, SubscriptionPackage.OneMonth), Location(response));
        Assert.Contains("Podrás renovar tu plan a partir del", after);
        Assert.Empty(Factory.Gateway.PaymentLinkRequests);
        Assert.Empty(await ChargesAsync());
    }

    [Fact]
    public async Task Tres_dias_antes_de_vencer_se_puede_renovar_y_bajar_a_Basico()
    {
        var client = await ActiveMerchantAsync(Email);
        await SeedProAsync(daysLeft: 3);

        var plan = WebUtility.HtmlDecode(await GetHtmlAsync(client, PlanUrl));
        Assert.Contains(RenewButton, plan);

        var charge = await CreateChargeAsync(client, SubscriptionPackage.OneMonth, SubscriptionPlan.Basic);
        Assert.Equal(SubscriptionPlan.Basic, charge.Plan);
        Assert.Single(Factory.Gateway.PaymentLinkRequests);
    }

    [Fact]
    public async Task El_anual_se_renueva_desde_15_dias_antes()
    {
        var client = await ActiveMerchantAsync(Email);
        await SeedProAsync(daysLeft: 20);
        await SetLastPackageAsync(SubscriptionPackage.Annual);
        Assert.DoesNotContain("data-plan-action=", await GetHtmlAsync(client, PlanUrl));

        await SeedProAsync(daysLeft: 14);
        await SetLastPackageAsync(SubscriptionPackage.Annual);
        var plan = WebUtility.HtmlDecode(await GetHtmlAsync(client, PlanUrl));

        Assert.Contains(RenewButton, plan);
        await CreateChargeAsync(client, SubscriptionPackage.Annual);
    }

    [Fact]
    public async Task Basico_mensual_sube_a_Pro_cuando_quiera_pero_no_renueva_Basico()
    {
        var client = await ActiveMerchantAsync(Email);
        await SeedProAsync(daysLeft: 20, SubscriptionPlan.Basic);
        await SetLastPackageAsync(SubscriptionPackage.OneMonth);

        var list = WebUtility.HtmlDecode(await GetHtmlAsync(client, CheckoutUrl));
        var basicSummary = WebUtility.HtmlDecode(await GetHtmlAsync(client, SummaryUrl(SubscriptionPlan.Basic, SubscriptionPackage.OneMonth)));

        Assert.Contains("Podrás adquirir Básico a partir del", list);
        Assert.DoesNotContain("Podrás adquirir Pro", list);
        Assert.Contains("data-plan-offer=\"OneMonth\"", list);
        Assert.Contains("data-checkout-not-allowed", basicSummary);

        var charge = await CreateChargeAsync(client, SubscriptionPackage.OneMonth, SubscriptionPlan.Pro);
        await PostWebhookAsync(LinkWebhookBody(charge, "paid", (NewTransactionId(), charge.Amount)));

        // Los ≈ 20 días de Básico se vuelven 20 de Pro y el mes pagado va después.
        var subscription = await LoadSubscriptionAsync(Email);
        var conversion = Assert.Single(subscription.Periods, p => p.Kind == SubscriptionPeriodKind.Conversion);
        var paid = Assert.Single(subscription.Periods, p => p.SubscriptionChargeId == charge.Id && p.Kind == SubscriptionPeriodKind.Paid);
        Assert.InRange(conversion.EndsAt - conversion.StartsAt, TimeSpan.FromDays(19.9), TimeSpan.FromDays(20.01));
        Assert.Equal(conversion.EndsAt, paid.StartsAt);
    }

    [Fact]
    public async Task Basico_anual_no_sube_a_Pro_fuera_de_su_ventana()
    {
        var client = await ActiveMerchantAsync(Email);
        await SeedProAsync(daysLeft: 100, SubscriptionPlan.Basic);
        await SetLastPackageAsync(SubscriptionPackage.Annual);

        var plan = WebUtility.HtmlDecode(await GetHtmlAsync(client, PlanUrl));
        var list = WebUtility.HtmlDecode(await GetHtmlAsync(client, PlanUrls.CheckoutFor(SubscriptionPlan.Pro)));
        var response = await PayAsync(client, SubscriptionPackage.OneMonth, SubscriptionPlan.Pro, expectedTotal: "149.00");

        Assert.DoesNotContain("data-plan-upgrade-anytime", plan);
        Assert.Contains("Podrás adquirir Pro a partir del", list);
        Assert.DoesNotContain("data-plan-offer=", list);
        Assert.Equal(SummaryUrl(SubscriptionPlan.Pro, SubscriptionPackage.OneMonth), Location(response));
        Assert.Empty(Factory.Gateway.PaymentLinkRequests);
        Assert.Empty(await ChargesAsync());
    }

    [Fact]
    public async Task Un_link_creado_en_la_ventana_se_abona_aunque_se_pague_despues()
    {
        var client = await ActiveMerchantAsync(Email);
        await SeedProAsync(daysLeft: 2);
        var charge = await CreateChargeAsync(client);

        // Ya se pagó otro mes por fuera (p. ej. el admin): la ventana se cerró, pero el link pagado se abona igual.
        await SeedProAsync(daysLeft: 25);
        await PostWebhookAsync(LinkWebhookBody(charge, "paid", (NewTransactionId(), charge.Amount)));

        Assert.Equal(SubscriptionChargeStatus.Paid, (await LoadChargeAsync(charge.Id)).Status);
        Assert.Contains((await LoadSubscriptionAsync(Email)).Periods, p => p.SubscriptionChargeId == charge.Id);
    }
}
