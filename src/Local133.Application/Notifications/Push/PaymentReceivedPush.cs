using System.Globalization;

namespace Local133.Application.Notifications.Push;

/// <summary>
/// «Pago recibido» (M1, 9.2): se avisa cuando una venta pasa a pagada (webhook o conciliación), a quien cobró y, si
/// cobró un vendedor adicional, también al dueño. Nunca lanza: el pago ya quedó guardado.
/// </summary>
public interface IPaymentPushNotifier
{
    /// <param name="saleId">Venta que acaba de pasar a pagada.</param>
    /// <param name="amount">Monto del pago recibido (puede no coincidir con el de la venta).</param>
    Task PaymentReceivedAsync(int saleId, decimal amount, CancellationToken cancellationToken = default);
}

/// <summary>
/// Texto de «pago recibido»: «Recibiste $150.00» · «Venta 123» (al dueño, si cobró un vendedor adicional,
/// «Venta 123 · Cobró Juan Pérez»). Con «Ocultar montos» (P2): «Recibiste un pago». Abre el detalle de la venta, que el
/// vendedor adicional también puede ver (solo las suyas). Urgencia alta y vigencia de 1 hora: un aviso de pago viejo
/// ya no sirve.
/// </summary>
public static class PaymentReceivedPush
{
    public const string HiddenAmountTitle = "Recibiste un pago";

    /// <summary>Tope del nombre del vendedor adicional en el texto (se recorta con «…»).</summary>
    public const int SellerNameMaxLength = 60;

    public static readonly TimeSpan TimeToLive = TimeSpan.FromHours(1);

    private static readonly CultureInfo Mexico = CultureInfo.GetCultureInfo("es-MX");

    public static PushMessage Create(
        int saleId, int folio, decimal amount, string? sellerName, bool isOwnerOfSellerSale, bool hideAmounts)
    {
        var title = hideAmounts ? HiddenAmountTitle : $"Recibiste {FormatAmount(amount)}";
        var body = $"Venta {folio.ToString(CultureInfo.InvariantCulture)}";
        if (isOwnerOfSellerSale && !string.IsNullOrWhiteSpace(sellerName))
        {
            body += $" · Cobró {Shorten(sellerName.Trim())}";
        }

        return new PushMessage(
            title, body, DetailUrl(saleId), TagFor(saleId), PushUrgency.High, TimeToLive);
    }

    /// <summary>«$1,234.50».</summary>
    public static string FormatAmount(decimal amount) => amount.ToString("C2", Mexico);

    /// <summary>Detalle de la venta en «Ventas».</summary>
    public static string DetailUrl(int saleId) => $"/app/ventas/{saleId.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>El mismo que usará «cobro por celular vencido» (M7): uno reemplaza al otro en el dispositivo.</summary>
    public static string TagFor(int saleId) => $"sale-{saleId.ToString(CultureInfo.InvariantCulture)}";

    private static string Shorten(string name) =>
        name.Length <= SellerNameMaxLength ? name : string.Concat(name.AsSpan(0, SellerNameMaxLength - 1).TrimEnd(), "…");
}
