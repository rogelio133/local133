using System.Net;
using Local133.Application.Merchants;
using Local133.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Push;

/// <summary>
/// P1 (9.1): la suscripción va ligada a la sesión. Entrar en otro dispositivo, cerrar sesión o que el dueño desactive
/// al vendedor adicional borran sus dispositivos, y ya no reciben avisos.
/// </summary>
public class PushSessionTests(Local133WebFactory factory) : PushTestBase(factory)
{
    private const string SellerEmail = "ayudante@prueba.mx";

    [Fact]
    public async Task Entrar_en_otro_dispositivo_borra_los_de_la_sesion_anterior()
    {
        var first = await OwnerClientAsync();
        await SubscribeAsync(first, NewBrowser());
        var oldSession = await SessionIdOfAsync(OwnerEmail);

        var second = CreateClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(second, OwnerEmail)).StatusCode);

        Assert.NotEqual(oldSession, await SessionIdOfAsync(OwnerEmail));
        Assert.Empty(await SubscriptionsAsync());

        // El nuevo dispositivo se suscribe con su sesión.
        var browser = NewBrowser();
        await SubscribeAsync(second, browser);
        Assert.Equal(await SessionIdOfAsync(OwnerEmail), Assert.Single(await SubscriptionsAsync()).SessionId);
    }

    [Fact]
    public async Task Entrar_otra_vez_no_toca_los_dispositivos_de_otro_usuario()
    {
        var other = await OwnerClientAsync(OtherEmail);
        await SubscribeAsync(other, NewBrowser());

        await OwnerClientAsync();

        Assert.Equal(await UserIdOfAsync(OtherEmail), Assert.Single(await SubscriptionsAsync()).UserId);
    }

    [Fact]
    public async Task Cerrar_sesion_borra_los_de_esa_sesion()
    {
        var client = await OwnerClientAsync();
        await SubscribeAsync(client, NewBrowser());

        var logout = await PostFormAsync(client, "/app", new Dictionary<string, string>(), "/Identity/Account/Logout");

        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Empty(await SubscriptionsAsync());
    }

    [Fact]
    public async Task Desactivar_al_vendedor_adicional_borra_sus_dispositivos()
    {
        await OwnerClientAsync();
        var memberId = await CreateSellerAsync(SellerEmail, OwnerEmail);
        var seller = await SellerClientAsync(SellerEmail);
        Assert.Equal(HttpStatusCode.OK, (await SubscribeAsync(seller, NewBrowser())).StatusCode);

        using (var scope = Factory.Services.CreateScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<ISellerMemberActions>().DeactivateAsync(
                await MerchantIdOfAsync(OwnerEmail), memberId, new OwnerActor(await UserIdOfAsync(OwnerEmail), OwnerEmail));
            Assert.IsType<SellerActionResult.Done>(result);
        }

        Assert.Empty(await SubscriptionsAsync());
    }
}
