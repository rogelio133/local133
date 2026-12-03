using System.Net;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Local133.IntegrationTests.Sales;

/// <summary>
/// Cobro simulado para grabar videos (/app/cobrar/demo): sin Pey ni base. Apagado salvo en desarrollo (el sitio de
/// pruebas corre en Development, por eso cada prueba fija <c>Demo:SimulatedSale</c>).
/// </summary>
public class DemoSaleTests(Local133WebFactory factory) : SaleFlowTestBase(factory)
{
    private const string Url = "/app/cobrar/demo";

    [Fact]
    public async Task Apagado_responde_404()
    {
        await CreateMerchantAsync(Email);
        await using var site = Factory.WithSettings(new Dictionary<string, string?>
        {
            [DemoOptions.SectionName + ":" + nameof(DemoOptions.SimulatedSale)] = "false",
        });
        var client = CreateClientFor(site);
        await LoginAsync(client, Email);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task Prendido_muestra_el_QR_simulado_sin_llamar_a_Pey_ni_crear_la_venta()
    {
        await CreateMerchantAsync(Email);
        await using var site = Factory.WithSettings(new Dictionary<string, string?>
        {
            [DemoOptions.SectionName + ":" + nameof(DemoOptions.SimulatedSale)] = "true",
        });
        var client = CreateClientFor(site);
        await LoginAsync(client, Email);

        var html = await GetHtmlAsync(client, $"{Url}?monto=150&concepto=2%20tacos&segundos=5");

        Assert.Contains("data-qr-string=\"https://local133.com.mx\"", html);
        Assert.Contains("data-demo-paid-after=\"5000\"", html);
        Assert.Contains("$150.00", html);
        Assert.Contains("2 tacos", html);
        Assert.Empty(Factory.Gateway.CodiQrRequests);
        Assert.False(await WithDbAsync(db => db.Sales.IgnoreQueryFilters().AnyAsync()));
    }

    [Fact]
    public async Task La_venta_real_no_trae_el_pago_simulado()
    {
        var client = await ActiveMerchantAsync(Email);
        var sale = await ChargeAsync(client);

        var html = await GetHtmlAsync(client, $"/app/cobrar/venta/{sale.Id}");

        Assert.DoesNotContain("data-demo-paid-after", html);
    }
}
