namespace Local133.Web.Hosting;

/// <summary>
/// Cobro simulado para grabar videos (sección <c>Demo</c>). Con <see cref="SimulatedSale"/> en <c>true</c>,
/// <c>/app/cobrar/demo</c> muestra la pantalla real del QR con un QR que lleva a <see cref="QrUrl"/> y, a los pocos
/// segundos, pasa a «Pago recibido». No llama a Pey, no recibe webhooks y no guarda nada en la base. Apagado por
/// defecto (404); en desarrollo se prende en <c>appsettings.Development.json</c> y en otro ambiente con
/// <c>Demo__SimulatedSale=true</c>.
/// </summary>
public sealed class DemoOptions
{
    public const string SectionName = "Demo";

    public bool SimulatedSale { get; set; }

    /// <summary>Contenido del QR simulado (no es un QR CoDi: ninguna app bancaria lo puede pagar).</summary>
    public string QrUrl { get; set; } = "https://local133.com.mx";
}
