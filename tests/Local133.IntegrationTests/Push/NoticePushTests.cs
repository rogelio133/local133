using Local133.Application.Notifications.Push;

namespace Local133.IntegrationTests.Push;

/// <summary>Push de un aviso del sitio (9.4): recorte del texto, URL y tag. Sin SQL Server: corre en CI.</summary>
public sealed class NoticePushTests
{
    [Fact]
    public void Usa_el_titulo_el_texto_y_la_ruta_del_aviso()
    {
        var message = NoticePush.Create(42, "Tu plan Pro vence hoy", "Renuévalo hoy para no perder Pro.", "/app/plan");

        Assert.Equal("Tu plan Pro vence hoy", message.Title);
        Assert.Equal("Renuévalo hoy para no perder Pro.", message.Body);
        Assert.Equal("/app/plan", message.Url);
        Assert.Equal("notice-42", message.Tag);
        Assert.Equal(PushUrgency.Normal, message.Urgency);
        Assert.Equal(PushMessage.DefaultTimeToLive, message.TimeToLive);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://otro.example/app")]
    [InlineData("//otro.example")]
    public void Sin_ruta_propia_abre_el_inicio(string? url) =>
        Assert.Equal(NoticePush.DefaultUrl, NoticePush.Create(1, "Aviso", "Texto.", url).Url);

    [Fact]
    public void Un_texto_largo_se_corta_en_la_ultima_oracion_que_cabe()
    {
        var first = "En noviembre cobraste $18,400 en 120 ventas.";
        var second = "Con una terminal habrías pagado unos $650.00 de comisión (estimación con 3.5 % + IVA).";
        var third = "Tu plan Pro cuesta $199 al mes y con él cobras con QR, al celular y con tu catálogo en línea.";
        var body = $"{first} {second} {third}";
        Assert.True(body.Length > PushMessage.BodyMaxLength);

        var message = NoticePush.Create(1, "Tu resumen de noviembre", body, "/app/ventas");

        Assert.Equal($"{first} {second}", message.Body);
    }

    [Fact]
    public void Sin_oracion_que_quepa_se_corta_con_puntos_suspensivos()
    {
        var title = new string('a', 80);

        var message = NoticePush.Create(1, title, "Texto.", "/app");

        Assert.Equal(PushMessage.TitleMaxLength, message.Title.Length);
        Assert.EndsWith("…", message.Title);
    }

    [Fact]
    public void Un_punto_decimal_no_cuenta_como_fin_de_oracion() =>
        Assert.Equal("Cobraste $1…", NoticePush.Fit("Cobraste $1.50 hoy en tu puesto", 12));

    [Fact]
    public void Sin_texto_usa_el_titulo() =>
        Assert.Equal("Aviso", NoticePush.Create(1, "Aviso", " ", "/app").Body);
}
