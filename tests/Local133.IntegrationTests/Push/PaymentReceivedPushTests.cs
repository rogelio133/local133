using Local133.Application.Notifications.Push;

namespace Local133.IntegrationTests.Push;

/// <summary>Texto de «pago recibido» (M1, 9.2). Sin SQL Server: corre en CI.</summary>
public sealed class PaymentReceivedPushTests
{
    [Fact]
    public void Lleva_el_monto_la_venta_y_abre_su_detalle()
    {
        var message = PaymentReceivedPush.Create(saleId: 812, folio: 123, amount: 1234.5m, sellerName: null,
            isOwnerOfSellerSale: false, hideAmounts: false);

        Assert.Equal("Recibiste $1,234.50", message.Title);
        Assert.Equal("Venta 123", message.Body);
        Assert.Equal("/app/ventas/812", message.Url);
        Assert.True(PushMessage.IsRelativeUrl(message.Url));
        Assert.Equal("sale-812", message.Tag);
        Assert.Equal(PushUrgency.High, message.Urgency);
        Assert.Equal(TimeSpan.FromHours(1), message.TimeToLive);
    }

    [Fact]
    public void Ocultar_montos_no_deja_el_monto_en_ningun_lado()
    {
        var message = PaymentReceivedPush.Create(812, 123, 150m, "Juan Pérez", isOwnerOfSellerSale: true, hideAmounts: true);

        Assert.Equal("Recibiste un pago", message.Title);
        Assert.DoesNotContain("150", message.ToJson());
        Assert.Equal("Venta 123 · Cobró Juan Pérez", message.Body);
    }

    [Fact]
    public void Quien_cobro_solo_lo_ve_el_dueno()
    {
        var seller = PaymentReceivedPush.Create(812, 123, 150m, "Juan Pérez", isOwnerOfSellerSale: false, hideAmounts: false);

        Assert.Equal("Venta 123", seller.Body);
    }

    [Fact]
    public void Un_nombre_largo_se_recorta_y_cabe_en_el_aviso()
    {
        var name = new string('a', 200);

        var message = PaymentReceivedPush.Create(812, 9_999_999, 99_999_999.99m, name, isOwnerOfSellerSale: true, hideAmounts: false);

        Assert.EndsWith("…", message.Body);
        Assert.True(message.Body.Length <= PushMessage.BodyMaxLength);
        Assert.True(message.Title.Length <= PushMessage.TitleMaxLength);
    }
}
