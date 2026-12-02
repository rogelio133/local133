using System.Net;
using System.Text.RegularExpressions;
using Local133.Application.Merchants;
using Local133.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Local133.IntegrationTests.Admin;

/// <summary>
/// 8.6: vendedores adicionales en el admin. El detalle del cliente lista sus vendedores adicionales y sus invitaciones sin
/// aceptar (solo lectura), y las transacciones dicen qué vendedor adicional cobró cada venta.
/// </summary>
public class AdminSellersTests(Local133WebFactory factory) : AdminTestBase(factory)
{
    private const string CustomersUrl = "/admin/clientes";
    private const string TransactionsUrl = "/admin/transacciones";

    [Fact]
    public async Task El_detalle_del_cliente_lista_sus_vendedores_adicionales_y_sus_invitaciones()
    {
        await ActiveMerchantAsync(Email);
        await SeedTrialAsync(Email);
        await SetMaxAdditionalSellersAsync(10); // un activo + tres invitaciones abiertas rebasan el tope de 3
        await CreateSellerAsync("cajero@prueba.mx", Email);
        await CreateSellerAsync("cajera@prueba.mx", Email, displayName: "Ana Ruiz", active: false);
        Assert.IsType<SellerActionResult.Done>(await TryInviteSellerAsync(Email, "pendiente@prueba.mx", "Luis Gómez"));
        Assert.IsType<SellerActionResult.Done>(await TryInviteSellerAsync(Email, "vencida@prueba.mx", "Rosa Díaz"));
        Assert.IsType<SellerActionResult.Done>(await TryInviteSellerAsync(Email, "revocada@prueba.mx", "Pedro Sol"));
        var now = DateTimeOffset.UtcNow;
        await WithSellerDbAsync(db => db.MerchantInvitations.IgnoreQueryFilters().Where(i => i.Email == "vencida@prueba.mx")
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, now.AddDays(-1))));
        await WithSellerDbAsync(db => db.MerchantInvitations.IgnoreQueryFilters().Where(i => i.Email == "revocada@prueba.mx")
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now.AddHours(-1))));
        var id = await MerchantIdAsync(Email);
        var admin = await AdminAsync();

        var html = WebUtility.HtmlDecode(await GetHtmlAsync(admin, $"{CustomersUrl}/{id}"));

        Assert.Contains("data-customer-sellers", html);
        Assert.Equal(2, Regex.Matches(html, "data-customer-seller>").Count);
        Assert.Contains(SellerDisplayName, html);
        Assert.Contains("cajero@prueba.mx", html);
        Assert.Contains("Ana Ruiz", html);
        Assert.Contains("Desactivado", html);
        Assert.Contains("data-customer-seller-invitation=\"Pending\"", html);
        Assert.Contains("data-customer-seller-invitation=\"Expired\"", html);
        Assert.Contains("data-customer-seller-invitation=\"Revoked\"", html);
        Assert.Contains("pendiente@prueba.mx", html);
        // Solo lectura: sin formularios ni acciones del dueño.
        Assert.DoesNotContain("/app/vendedores", html);
    }

    [Fact]
    public async Task Sin_vendedores_adicionales_el_detalle_no_muestra_la_seccion()
    {
        await ActiveMerchantAsync(Email);
        var id = await MerchantIdAsync(Email);

        Assert.DoesNotContain("data-customer-sellers", await GetHtmlAsync(await AdminAsync(), $"{CustomersUrl}/{id}"));
    }

    [Fact]
    public async Task Las_transacciones_dicen_que_vendedor_adicional_cobro()
    {
        await ActiveMerchantAsync(Email);
        var memberId = await CreateSellerAsync("cajero@prueba.mx", Email);
        var now = DateTimeOffset.UtcNow;
        var ownerSale = await InsertSaleAsync(Email, 10m, now.AddMinutes(-2));
        var sellerSale = await InsertSaleAsync(Email, 20m, now.AddMinutes(-1), sellerMemberId: memberId);
        var admin = await AdminAsync();

        var list = WebUtility.HtmlDecode(await GetHtmlAsync(admin, TransactionsUrl));
        Assert.Single(Regex.Matches(list, "data-transaction-seller"));
        Assert.Contains($"Cobró: {SellerDisplayName}", list);

        var detail = WebUtility.HtmlDecode(await GetHtmlAsync(admin, $"{TransactionsUrl}/ventas/{sellerSale.Id}"));
        Assert.Contains($"data-sale-seller>{SellerDisplayName}<", detail);
        Assert.DoesNotContain("data-sale-seller", await GetHtmlAsync(admin, $"{TransactionsUrl}/ventas/{ownerSale.Id}"));
    }
}
