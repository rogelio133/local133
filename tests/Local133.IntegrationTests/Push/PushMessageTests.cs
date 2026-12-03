using Local133.Application.Notifications.Push;
using Local133.Domain.Notifications.Push;

namespace Local133.IntegrationTests.Push;

/// <summary>
/// Reglas del payload del push y de la suscripción que manda el navegador (9.1). Sin SQL Server: corre en CI.
/// </summary>
public sealed class PushMessageTests
{
    [Theory]
    [InlineData("/app/ventas/12")]
    [InlineData("/")]
    [InlineData("/app/notificaciones?x=1#y")]
    public void Acepta_URLs_relativas_al_sitio(string url) =>
        Assert.Equal(url, new PushMessage("Local133", "Aviso", url, "tag").Url);

    [Theory]
    [InlineData("https://otro.example/app")]
    [InlineData("//otro.example/app")]
    [InlineData("/\\otro.example")]
    [InlineData("app/ventas")]
    [InlineData("javascript:alert(1)")]
    public void Rechaza_URLs_que_salen_del_sitio(string url) =>
        Assert.Throws<ArgumentException>(() => new PushMessage("Local133", "Aviso", url, "tag"));

    [Fact]
    public void Exige_titulo_cuerpo_y_tag_dentro_del_tope()
    {
        Assert.Throws<ArgumentException>(() => new PushMessage(" ", "Aviso", "/app", "tag"));
        Assert.Throws<ArgumentException>(() => new PushMessage("Local133", "", "/app", "tag"));
        Assert.Throws<ArgumentException>(() => new PushMessage("Local133", "Aviso", "/app", ""));
        Assert.Throws<ArgumentException>(() => new PushMessage(new string('a', PushMessage.TitleMaxLength + 1), "Aviso", "/app", "tag"));
        Assert.Throws<ArgumentException>(() => new PushMessage("Local133", new string('a', PushMessage.BodyMaxLength + 1), "/app", "tag"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PushMessage("Local133", "Aviso", "/app", "tag", timeToLive: TimeSpan.Zero));
    }

    [Fact]
    public void El_JSON_solo_lleva_lo_que_lee_el_service_worker()
    {
        var message = new PushMessage(" Recibiste $150.00 ", "Venta #123", "/app/ventas/123", "sale-123", PushUrgency.High);

        Assert.Equal(
            """{"title":"Recibiste $150.00","body":"Venta #123","url":"/app/ventas/123","tag":"sale-123"}""",
            message.ToJson());
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(message.ToJson()) <= PushMessage.PayloadMaxBytes);
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://web.push.apple.com/QGx", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://u:p@fcm.googleapis.com/x", false)]
    [InlineData("fcm.googleapis.com/x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Endpoint_https_absoluto_y_sin_credenciales(string? endpoint, bool valid) =>
        Assert.Equal(valid, SavePushSubscriptionCommandValidator.IsValidEndpoint(endpoint));

    [Fact]
    public void Endpoint_dentro_del_tope_de_la_columna()
    {
        var prefix = "https://fcm.googleapis.com/";
        Assert.True(SavePushSubscriptionCommandValidator.IsValidEndpoint(prefix + new string('a', PushSubscription.EndpointMaxLength - prefix.Length)));
        Assert.False(SavePushSubscriptionCommandValidator.IsValidEndpoint(prefix + new string('a', PushSubscription.EndpointMaxLength - prefix.Length + 1)));
    }

    [Theory]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA", true)]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA==", true)]
    [InlineData("AAAAAAAAAAAAAAAAAAAA-_", true)]
    [InlineData("AAAAAAAAAAAAAAAAAAAA+/", false)]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA", false)]
    [InlineData(null, false)]
    public void Llave_auth_base64url_de_22_caracteres(string? key, bool valid) =>
        Assert.Equal(valid, SavePushSubscriptionCommandValidator.IsBase64Url(key, PushSubscription.AuthLength));
}
