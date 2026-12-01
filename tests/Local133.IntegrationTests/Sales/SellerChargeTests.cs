using System.Net;
using Local133.Application.Merchants;
using Local133.Application.Sales;
using Local133.Domain.Merchants;
using Local133.Domain.Sales;
using Local133.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Sales;

/// <summary>
/// Cobro del vendedor adicional (8.2): va a la cuenta bancaria del negocio, la venta guarda quién la cobró y el folio
/// sigue siendo del negocio (P11). No cobra si el plan no incluye vendedores adicionales (P6), si el negocio no puede
/// cobrar (P8) o si lo desactivaron.
/// </summary>
public class SellerChargeTests(Local133WebFactory factory) : SaleFlowTestBase(factory)
{
    private const string SellerEmail = "cajero@prueba.mx";
    private const string OtherSellerEmail = "cajera@prueba.mx";

    [Fact]
    public async Task Cobra_hacia_la_cuenta_del_negocio_y_la_venta_guarda_quien_cobro()
    {
        var owner = await ActiveMerchantAsync(Email);
        await SeedTrialAsync(Email);
        var memberId = await CreateSellerAsync(SellerEmail, Email);
        var merchantId = await MerchantIdAsync(Email);
        var seller = await SellerClientAsync(SellerEmail);

        var ownerSale = await ChargeAsync(owner, "10.00");
        var sale = await ChargeAsync(seller, "25.50");

        Assert.Equal(merchantId, sale.MerchantId);
        Assert.Equal(memberId, sale.SellerMemberId);
        Assert.Equal(SellerDisplayName, sale.SellerName);
        Assert.Null(ownerSale.SellerMemberId);
        Assert.Null(ownerSale.SellerName);
        // P11: el folio es del negocio, compartido con el dueño.
        Assert.Equal(ownerSale.Folio + 1, sale.Folio);

        var request = Factory.Gateway.CodiQrRequests.Last();
        Assert.Equal($"01PEY{merchantId:D10}", request.BankAccountId);
        Assert.Equal(merchantId.ToString(System.Globalization.CultureInfo.InvariantCulture), request.Metadata![SaleMetadata.MerchantIdKey]);
    }

    [Fact]
    public async Task Renombrarlo_no_cambia_el_nombre_de_las_ventas_que_ya_cobro()
    {
        await ActiveMerchantAsync(Email);
        await SeedTrialAsync(Email);
        var memberId = await CreateSellerAsync(SellerEmail, Email);
        var merchantId = await MerchantIdAsync(Email);
        var seller = await SellerClientAsync(SellerEmail);
        var before = await ChargeAsync(seller, "10.00");

        using (var scope = Factory.Services.CreateScope())
        {
            Assert.IsType<SellerActionResult.Done>(await scope.ServiceProvider.GetRequiredService<ISellerMemberActions>()
                .RenameAsync(merchantId, memberId, "Ana Ruiz", new OwnerActor("duena-id", Email)));
        }

        var after = await ChargeAsync(seller, "12.00");
        var kept = await WithSellerDbAsync(db => db.Sales.IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.Id == before.Id));
        Assert.Equal(SellerDisplayName, kept.SellerName);
        Assert.Equal("Ana Ruiz", after.SellerName);
    }

    [Fact]
    public async Task Cobra_al_celular_con_su_nombre()
    {
        await ActiveMerchantAsync(Email);
        var memberId = await CreateSellerAsync(SellerEmail, Email, displayName: "  Ana   Ruiz ");
        var seller = await SellerClientAsync(SellerEmail);

        var sale = await ChargeByPhoneAsync(seller);

        Assert.Equal(memberId, sale.SellerMemberId);
        Assert.Equal("Ana Ruiz", sale.SellerName);
        Assert.Single(Factory.Gateway.PushRequests);
    }

    [Theory]
    [InlineData("basico")]
    [InlineData("vencido")]
    public async Task Sin_vendedores_adicionales_en_el_plan_no_cobra(string plan)
    {
        var owner = await ActiveMerchantAsync(Email);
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

        var response = await PostFormAsync(seller, "/app/cobrar",
            new Dictionary<string, string> { ["Input.Amount"] = "10.00", ["Input.Concept"] = "Tacos" });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/app/cobrar", Location(response));
        Assert.Contains(CreateSaleResult.SellersNotIncluded.Message, await GetHtmlAsync(seller, "/app/cobrar"));
        Assert.Equal(0, await SaleCountAsync());
        Assert.Empty(Factory.Gateway.CodiQrRequests);

        // Sigue entrando a sus ventas (P6: conserva su cuenta y su historial).
        Assert.Equal(HttpStatusCode.OK, (await seller.GetAsync("/app/ventas")).StatusCode);

        if (plan == "basico")
        {
            // El dueño en Básico sí cobra.
            await ChargeAsync(owner, "10.00");
            Assert.Equal(1, await SaleCountAsync());
        }
    }

    [Fact]
    public async Task Al_volver_a_Pro_cobra_otra_vez()
    {
        await ActiveMerchantAsync(Email);
        await SeedExpiredPlanAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);
        await PostFormAsync(seller, "/app/cobrar",
            new Dictionary<string, string> { ["Input.Amount"] = "10.00", ["Input.Concept"] = "Tacos" });
        Assert.Equal(0, await SaleCountAsync());

        await SeedTrialAsync(Email);

        var sale = await ChargeAsync(seller, "10.00");
        Assert.NotNull(sale.SellerMemberId);
    }

    [Theory]
    [InlineData(MerchantStatus.Suspended)]
    [InlineData(MerchantStatus.Disabled)]
    public async Task Con_el_negocio_suspendido_o_dado_de_baja_no_cobra(MerchantStatus status)
    {
        await ActiveMerchantAsync(Email, status: status);
        await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);

        var response = await PostFormAsync(seller, "/app/cobrar",
            new Dictionary<string, string> { ["Input.Amount"] = "10.00", ["Input.Concept"] = "Tacos" });

        Assert.Equal("/app/cobrar", Location(response));
        Assert.Equal(0, await SaleCountAsync());
        Assert.Empty(Factory.Gateway.CodiQrRequests);
    }

    [Fact]
    public async Task Desactivado_despues_de_entrar_ya_no_cobra()
    {
        await ActiveMerchantAsync(Email);
        var memberId = await CreateSellerAsync(SellerEmail, Email);
        var seller = await SellerClientAsync(SellerEmail);
        var token = await GetAntiforgeryTokenAsync(seller, "/app/cobrar");

        // La cookie todavía trae el negocio; el servidor revisa al miembro en cada cobro.
        await SetSellerActiveAsync(memberId, active: false);
        var response = await seller.PostAsync("/app/cobrar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Input.Amount"] = "10.00",
            ["Input.Concept"] = "Tacos",
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(0, await SaleCountAsync());
        Assert.Empty(Factory.Gateway.CodiQrRequests);
    }

    [Fact]
    public async Task Cancela_solo_sus_ventas_y_el_dueno_cualquiera()
    {
        var owner = await ActiveMerchantAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        await CreateSellerAsync(OtherSellerEmail, Email, displayName: "Ana Ruiz");
        var seller = await SellerClientAsync(SellerEmail);
        var otherSeller = await SellerClientAsync(OtherSellerEmail);
        var first = await ChargeAsync(seller, "10.00");
        var second = await ChargeAsync(seller, "12.00");

        Assert.Equal(HttpStatusCode.NotFound, (await CancelAsync(otherSeller, first.Id)).StatusCode);
        Assert.Equal(SaleStatus.Pending, (await LoadSaleAsync(first.Id)).Status);

        Assert.Equal(HttpStatusCode.Redirect, (await CancelAsync(seller, first.Id)).StatusCode);
        Assert.Equal(SaleStatus.Cancelled, (await LoadSaleAsync(first.Id)).Status);

        Assert.Equal(HttpStatusCode.Redirect, (await CancelAsync(owner, second.Id)).StatusCode);
        Assert.Equal(SaleStatus.Cancelled, (await LoadSaleAsync(second.Id)).Status);
    }

    private static Task<HttpResponseMessage> CancelAsync(HttpClient client, int saleId) =>
        PostFormAsync(client, TokenPage, new Dictionary<string, string>(), postUrl: $"{SaleUrl(saleId)}/cancelar");

    private Task<int> SaleCountAsync() => WithDbAsync(db => db.Sales.IgnoreQueryFilters().CountAsync());
}
