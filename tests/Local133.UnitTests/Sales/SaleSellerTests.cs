using Local133.Domain.Merchants;
using Local133.Domain.Sales;

namespace Local133.UnitTests.Sales;

/// <summary>Quién cobró la venta (8.2): el vendedor adicional queda copiado; sin él, la cobró el dueño.</summary>
public class SaleSellerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    private static MerchantMember Seller(int merchantId = 7)
    {
        var member = MerchantMember.Create(merchantId, "user-2", "Juan Pérez", "owner-1", Now);
        member.Id = 15;
        return member;
    }

    [Fact]
    public void Con_QR_copia_el_id_y_el_nombre_del_vendedor_adicional()
    {
        var sale = Sale.StartDirect(7, 1, 10m, "Tacos", Now.AddMinutes(10), Now, seller: Seller());

        Assert.Equal(15, sale.SellerMemberId);
        Assert.Equal("Juan Pérez", sale.SellerName);
    }

    [Fact]
    public void Al_celular_copia_el_id_y_el_nombre_del_vendedor_adicional()
    {
        var sale = Sale.StartPush(7, 1, 10m, "Tacos", "5512345678", Now.AddMinutes(10), Now, seller: Seller());

        Assert.Equal(15, sale.SellerMemberId);
        Assert.Equal("Juan Pérez", sale.SellerName);
    }

    [Fact]
    public void Sin_vendedor_adicional_la_cobro_el_dueno()
    {
        var direct = Sale.StartDirect(7, 1, 10m, "Tacos", Now.AddMinutes(10), Now);
        var push = Sale.StartPush(7, 2, 10m, "Tacos", "5512345678", Now.AddMinutes(10), Now);

        Assert.Null(direct.SellerMemberId);
        Assert.Null(direct.SellerName);
        Assert.Null(push.SellerMemberId);
        Assert.Null(push.SellerName);
    }

    [Fact]
    public void El_nombre_es_una_copia()
    {
        var seller = Seller();
        var sale = Sale.StartDirect(7, 1, 10m, "Tacos", null, Now, seller: seller);

        seller.Deactivate(Now.AddDays(1));

        Assert.Equal("Juan Pérez", sale.SellerName);
    }

    [Fact]
    public void Vendedor_adicional_de_otro_negocio_se_rechaza() =>
        Assert.Throws<ArgumentException>(() => Sale.StartDirect(7, 1, 10m, "Tacos", null, Now, seller: Seller(merchantId: 8)));
}
