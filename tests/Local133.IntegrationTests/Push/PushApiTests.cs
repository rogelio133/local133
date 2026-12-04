using System.Net;
using System.Net.Http.Json;
using Local133.Application.Notifications.Push;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Controllers;

namespace Local133.IntegrationTests.Push;

/// <summary>
/// API de «este dispositivo» (9.1): clave pública, alta y reasignación, baja solo de lo propio, aviso de prueba, token
/// antiforgery en el encabezado, validación y límite por usuario.
/// </summary>
public class PushApiTests(Local133WebFactory factory) : PushTestBase(factory)
{
    [Fact]
    public async Task La_clave_publica_sale_de_la_configuracion()
    {
        var client = await OwnerClientAsync();

        var response = await client.GetAsync("/api/push/clave-publica");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PushApiController.PublicKeyResponse>();
        Assert.Equal(Local133WebFactory.PushPublicKey, body!.PublicKey);
    }

    [Fact]
    public async Task Sin_llaves_la_clave_publica_da_404_y_la_pantalla_dice_que_no_estan_disponibles()
    {
        await using var site = Factory.WithSettings(new Dictionary<string, string?> { ["WebPush:PrivateKey"] = "" });
        await CreateMerchantAsync(OwnerEmail);
        var client = site.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, OwnerEmail)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/push/clave-publica")).StatusCode);
        var html = await (await client.GetAsync(PageUrl)).Content.ReadAsStringAsync();
        Assert.Contains("data-push-state=\"unavailable\"", html);
        Assert.Contains("data-push-available=\"false\"", html);
        Assert.DoesNotContain("data-push-sync", html);
    }

    [Fact]
    public async Task Anonimo_recibe_401()
    {
        var client = CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/push/clave-publica")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await SendAsync(client, HttpMethod.Post, SubscriptionsUrl, NewBrowser().Json, withToken: false)).StatusCode);
    }

    [Fact]
    public async Task Suscribir_guarda_el_dispositivo_ligado_a_la_sesion()
    {
        var client = await OwnerClientAsync();
        var browser = NewBrowser();

        var response = await SubscribeAsync(client, browser);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Chrome en Android", (await response.Content.ReadFromJsonAsync<PushApiController.SubscribeResponse>())!.DeviceLabel);
        var saved = Assert.Single(await SubscriptionsAsync());
        Assert.Equal(await UserIdOfAsync(OwnerEmail), saved.UserId);
        Assert.Equal(await SessionIdOfAsync(OwnerEmail), saved.SessionId);
        Assert.Equal(browser.Endpoint, saved.Endpoint);
        Assert.Equal(browser.P256dh, saved.P256dh);
        Assert.Equal(browser.Auth, saved.Auth);
        Assert.Equal("Chrome en Android", saved.DeviceLabel);

        // La pantalla lo muestra como «este dispositivo».
        Assert.Contains("Chrome en Android", await (await client.GetAsync(PageUrl)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Suscribir_dos_veces_el_mismo_navegador_no_lo_duplica()
    {
        var client = await OwnerClientAsync();
        var browser = NewBrowser();

        await SubscribeAsync(client, browser);
        var again = await SubscribeAsync(client, browser with { Auth = NewBrowser().Auth });

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var saved = Assert.Single(await SubscriptionsAsync());
        Assert.NotEqual(browser.Auth, saved.Auth);
    }

    [Fact]
    public async Task El_mismo_navegador_con_otro_usuario_se_reasigna()
    {
        var owner = await OwnerClientAsync();
        var browser = NewBrowser();
        await SubscribeAsync(owner, browser);

        var other = await OwnerClientAsync(OtherEmail);
        Assert.Equal(HttpStatusCode.OK, (await SubscribeAsync(other, browser)).StatusCode);

        var saved = Assert.Single(await SubscriptionsAsync());
        Assert.Equal(await UserIdOfAsync(OtherEmail), saved.UserId);
        Assert.Equal(await SessionIdOfAsync(OtherEmail), saved.SessionId);
    }

    [Fact]
    public async Task Sin_token_antiforgery_responde_400_y_no_guarda()
    {
        var client = await OwnerClientAsync();

        var response = await SendAsync(client, HttpMethod.Post, SubscriptionsUrl, NewBrowser().Json, withToken: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await SubscriptionsAsync());
    }

    public static TheoryData<string, string, string> InvalidSubscriptions => new()
    {
        // Endpoint sin https, relativo o con credenciales.
        { "http://fcm.googleapis.com/fcm/send/abc", Valid.P256dh, Valid.Auth },
        { "/fcm/send/abc", Valid.P256dh, Valid.Auth },
        { "https://usuario:clave@fcm.googleapis.com/fcm/send/abc", Valid.P256dh, Valid.Auth },
        { "https://fcm.googleapis.com/" + new string('a', 1000), Valid.P256dh, Valid.Auth },
        // Llaves que no son base64url del largo exacto.
        { Valid.Endpoint, Valid.P256dh[..80], Valid.Auth },
        { Valid.Endpoint, Valid.P256dh[..86] + "+", Valid.Auth },
        { Valid.Endpoint, Valid.P256dh, "" },
    };

    private static readonly BrowserSubscription Valid = NewBrowser();

    [Theory]
    [MemberData(nameof(InvalidSubscriptions))]
    public async Task Una_suscripcion_invalida_responde_400(string endpoint, string p256dh, string auth)
    {
        var client = await OwnerClientAsync();

        var response = await SubscribeAsync(client, new BrowserSubscription(endpoint, p256dh, auth));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Empty(await SubscriptionsAsync());
    }

    [Fact]
    public async Task Las_llaves_con_relleno_se_aceptan_sin_el()
    {
        var client = await OwnerClientAsync();
        var browser = NewBrowser();

        var response = await SubscribeAsync(client, browser with { P256dh = browser.P256dh + "=", Auth = browser.Auth + "==" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = Assert.Single(await SubscriptionsAsync());
        Assert.Equal(browser.P256dh, saved.P256dh);
        Assert.Equal(browser.Auth, saved.Auth);
    }

    [Fact]
    public async Task Quitar_borra_solo_la_propia()
    {
        var owner = await OwnerClientAsync();
        var mine = NewBrowser();
        await SubscribeAsync(owner, mine);
        var other = await OwnerClientAsync(OtherEmail);
        var theirs = NewBrowser();
        await SubscribeAsync(other, theirs);

        // El dueño intenta borrar la del otro: misma respuesta, nada cambia.
        Assert.Equal(HttpStatusCode.NoContent,
            (await SendAsync(owner, HttpMethod.Delete, SubscriptionsUrl, new { endpoint = theirs.Endpoint })).StatusCode);
        Assert.Equal(2, (await SubscriptionsAsync()).Count);

        Assert.Equal(HttpStatusCode.NoContent,
            (await SendAsync(owner, HttpMethod.Delete, SubscriptionsUrl, new { endpoint = mine.Endpoint })).StatusCode);
        var left = Assert.Single(await SubscriptionsAsync());
        Assert.Equal(theirs.Endpoint, left.Endpoint);
    }

    [Fact]
    public async Task El_aviso_de_prueba_se_encola_solo_a_este_dispositivo()
    {
        var client = await OwnerClientAsync();
        var browser = NewBrowser();
        await SubscribeAsync(client, browser);

        var response = await SendAsync(client, HttpMethod.Post, TestUrl, new { endpoint = browser.Endpoint });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var (audience, message) = Assert.Single(Factory.Push.SentWithoutSignups);
        Assert.Equal(new PushAudience.Device(await UserIdOfAsync(OwnerEmail), browser.Endpoint), audience);
        Assert.Equal(PushApiController.TestMessage, message);
        Assert.Equal("/app/notificaciones", message.Url);
    }

    [Fact]
    public async Task El_aviso_de_prueba_a_un_dispositivo_ajeno_o_sin_suscribir_da_404()
    {
        var owner = await OwnerClientAsync();
        var other = await OwnerClientAsync(OtherEmail);
        var theirs = NewBrowser();
        await SubscribeAsync(other, theirs);

        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(owner, HttpMethod.Post, TestUrl, new { endpoint = theirs.Endpoint })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(owner, HttpMethod.Post, TestUrl, new { endpoint = NewBrowser().Endpoint })).StatusCode);
        Assert.Empty(Factory.Push.SentWithoutSignups);
    }

    [Fact]
    public async Task El_aviso_de_prueba_tiene_limite_por_usuario()
    {
        await using var site = Factory.WithSettings(new Dictionary<string, string?>
        {
            ["RateLimiting:PushTestPermitLimit"] = "2",
        });
        await CreateMerchantAsync(OwnerEmail);
        var client = site.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, OwnerEmail)).StatusCode);
        var browser = NewBrowser();
        Assert.Equal(HttpStatusCode.OK, (await SubscribeAsync(client, browser)).StatusCode);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            statuses.Add((await SendAsync(client, HttpMethod.Post, TestUrl, new { endpoint = browser.Endpoint })).StatusCode);
        }

        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task El_admin_tambien_puede_suscribirse()
    {
        await CreateConfirmedUserAsync("admin@prueba.mx", Local133.Application.Auth.Roles.Admin);
        var admin = CreateClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(admin, "admin@prueba.mx")).StatusCode);

        var response = await SubscribeAsync(admin, NewBrowser(), tokenPage: "/Identity/Account/Manage");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(await UserIdOfAsync("admin@prueba.mx"), Assert.Single(await SubscriptionsAsync()).UserId);
    }
}
