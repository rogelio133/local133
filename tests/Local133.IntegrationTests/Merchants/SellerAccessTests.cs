using System.Net;
using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Application.Tenancy;
using Local133.Application.Products;
using Local133.IntegrationTests.Infrastructure;
using Local133.IntegrationTests.Products;
using Local133.IntegrationTests.Sales;
using Local133.Infrastructure.Persistence;
using Local133.Web.Identity;
using Local133.Web.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Merchants;

/// <summary>
/// Vendedor adicional (8.2): entra a Cobrar, Ventas, Inicio y Más (política <c>MerchantArea</c>), nunca a las pantallas
/// del dueño (<c>MerchantOwner</c>) ni al admin, y solo ve datos de su negocio.
/// </summary>
public class SellerAccessTests(Local133WebFactory factory) : SaleFlowTestBase(factory)
{
    private const string SellerEmail = "cajero@prueba.mx";
    private const string OtherSellerEmail = "cajero@otro.mx";

    [Fact]
    public async Task Login_lleva_a_cobrar_y_no_respeta_returnUrl_del_dueno()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);

        var login = await LoginAsync(CreateClient(), SellerEmail);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/app/cobrar", Location(login));

        var withReturn = CreateClient();
        var response = await PostFormAsync(withReturn, "/Identity/Account/Login?ReturnUrl=%2Fapp%2Fproductos",
            new Dictionary<string, string> { ["Input.Email"] = SellerEmail, ["Input.Password"] = Password });
        Assert.Equal("/app/cobrar", Location(response));

        // La home con sesión lleva a su inicio.
        Assert.Equal("/app/cobrar", Location(await withReturn.GetAsync("/")));
    }

    [Theory]
    [InlineData("/app")]
    [InlineData("/app/cobrar")]
    [InlineData("/app/cobrar/productos")]
    [InlineData("/app/ventas")]
    [InlineData("/app/ventas/corte")]
    [InlineData("/app/mas")]
    [InlineData("/Identity/Account/Manage")]
    public async Task Entra_a_las_pantallas_de_cobro_y_ventas(string path)
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var client = await SellerClientAsync(SellerEmail);

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/app/cuenta-bancaria")]
    [InlineData("/app/plan")]
    [InlineData("/app/mi-informacion")]
    [InlineData("/app/tienda")]
    [InlineData("/app/productos")]
    [InlineData("/app/productos/nuevo")]
    [InlineData("/app/productos/categorias")]
    [InlineData("/app/invita")]
    [InlineData("/app/ventas/exportar")]
    [InlineData("/admin")]
    [InlineData("/admin/clientes")]
    public async Task No_entra_a_las_pantallas_del_dueno_ni_al_admin(string path)
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var client = await SellerClientAsync(SellerEmail);

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Identity/Account/AccessDenied", Location(response));
    }

    [Fact]
    public async Task La_API_de_cargos_de_la_suscripcion_le_responde_403()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var client = await SellerClientAsync(SellerEmail);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/subscription-charges/1")).StatusCode);
    }

    [Fact]
    public async Task Los_formularios_del_dueno_rechazan_su_POST()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var client = await SellerClientAsync(SellerEmail);

        // El token se toma de una pantalla a la que sí entra; el POST al catálogo no pasa la política.
        var response = await PostFormAsync(client, "/app/cobrar",
            new Dictionary<string, string> { ["Input.Name"] = "Gringa", ["Input.Price"] = "45" }, postUrl: "/app/productos/nuevo");

        Assert.StartsWith("/Identity/Account/AccessDenied", Location(response));
        Assert.Equal(0, await WithDbAsync(db => db.Products.IgnoreQueryFilters().CountAsync()));
    }

    [Fact]
    public async Task Desactivado_no_recibe_el_negocio_y_queda_fuera()
    {
        await ActiveMerchantAsync(Email);
        await CreateSellerAsync(SellerEmail, Email, active: false);
        var client = CreateClient();

        // 8.4: el desactivado ni siquiera inicia sesión (AppSignInManager.CanSignInAsync).
        var login = await LoginAsync(client, SellerEmail);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains(SellerAccess.DeactivatedMessage, WebUtility.HtmlDecode(await login.Content.ReadAsStringAsync()));

        var response = await client.GetAsync("/app/cobrar");
        Assert.StartsWith("/Identity/Account/Login", Location(response));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/sales/1")).StatusCode);
    }

    [Fact]
    public async Task Ve_las_ventas_que_cobro_y_no_las_de_otro_negocio()
    {
        await ActiveMerchantAsync(Email);
        await ActiveMerchantAsync(OtherEmail);
        var memberId = await CreateSellerAsync(SellerEmail, Email);
        // 8.5: solo las que él cobró (las del dueño y las de otros vendedores adicionales, en SellerSalesTests).
        var mine = await InsertSaleAsync(Email, 50m, DateTimeOffset.UtcNow, sellerMemberId: memberId);
        var others = await InsertSaleAsync(OtherEmail, 80m, DateTimeOffset.UtcNow);
        var client = await SellerClientAsync(SellerEmail);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(SaleUrl(mine.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/sales/{mine.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(SaleUrl(others.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/sales/{others.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/app/ventas/{others.Id}")).StatusCode);
    }

    [Fact]
    public async Task Un_vendedor_adicional_de_otro_negocio_no_ve_nada_de_este()
    {
        await ActiveMerchantAsync(Email);
        await ActiveMerchantAsync(OtherEmail);
        await CreateSellerAsync(OtherSellerEmail, OtherEmail);
        var sale = await InsertSaleAsync(Email, 50m, DateTimeOffset.UtcNow);
        var client = await SellerClientAsync(OtherSellerEmail);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/sales/{sale.Id}")).StatusCode);
        Assert.DoesNotContain("Tacos Don Ramón · 2 tacos", await GetHtmlAsync(client, "/app/ventas"));
    }

    [Fact]
    public async Task El_carrito_muestra_las_fotos_del_catalogo()
    {
        var owner = await ActiveMerchantAsync(Email);
        await CreateSellerAsync(SellerEmail, Email);
        var created = await PostMultipartAsync(owner, "/app/productos/nuevo",
            new Dictionary<string, string> { ["Input.Name"] = "Gringa", ["Input.Price"] = "45" },
            [new FormFile("Input.Photo", "gringa.jpg", TestImages.Solid(800, 600))]);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var productId = await WithDbAsync(db => db.Products.IgnoreQueryFilters().Select(p => p.Id).SingleAsync());
        var client = await SellerClientAsync(SellerEmail);

        var html = await GetHtmlAsync(client, "/app/cobrar/productos");
        Assert.Contains($"/app/productos/{productId}/foto/miniatura?v=", html);

        var thumbnail = await client.GetAsync($"/app/productos/{productId}/foto/miniatura");
        Assert.Equal(HttpStatusCode.OK, thumbnail.StatusCode);
        Assert.Equal(ProductPhotoRules.StoredContentType, thumbnail.Content.Headers.ContentType?.MediaType);

        // Para el vendedor adicional de otro negocio, esa foto no existe.
        await ActiveMerchantAsync(OtherEmail);
        await CreateSellerAsync(OtherSellerEmail, OtherEmail);
        var other = await SellerClientAsync(OtherSellerEmail);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/app/productos/{productId}/foto")).StatusCode);
    }

    [Fact]
    public async Task El_tenant_del_vendedor_adicional_filtra_por_su_negocio_y_trae_su_miembro()
    {
        await ActiveMerchantAsync(Email);
        await ActiveMerchantAsync(OtherEmail);
        var memberId = await CreateSellerAsync(SellerEmail, Email);
        var merchantId = await MerchantIdAsync(Email);
        await InsertSaleAsync(Email, 50m, DateTimeOffset.UtcNow);
        await InsertSaleAsync(OtherEmail, 80m, DateTimeOffset.UtcNow);

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Role, Roles.Seller),
            new Claim(AppClaimTypes.MerchantId, merchantId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new Claim(AppClaimTypes.MemberId, memberId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ], "Test"));
        var tenant = new HttpTenantContext(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = principal } });

        Assert.True(tenant.IsMerchantScoped);
        Assert.Equal(merchantId, tenant.MerchantId);
        Assert.Equal(memberId, tenant.MemberId);

        using var scope = Factory.Services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<Microsoft.EntityFrameworkCore.DbContextOptions<AppDbContext>>();
        await using var db = new AppDbContext(options, tenant);
        var sales = await db.Sales.ToListAsync();
        Assert.All(sales, s => Assert.Equal(merchantId, s.MerchantId));
        Assert.Single(sales);
        Assert.Equal([memberId], await db.MerchantMembers.Select(m => m.Id).ToListAsync());
    }

    [Fact]
    public void El_tenant_del_dueno_no_trae_miembro()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, Roles.Merchant), new Claim(AppClaimTypes.MerchantId, "7")], "Test"));
        ITenantContext tenant = new HttpTenantContext(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = principal } });

        Assert.Equal(7, tenant.MerchantId);
        Assert.Null(tenant.MemberId);
    }
}
