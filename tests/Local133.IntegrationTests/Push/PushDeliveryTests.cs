using Local133.Application.Notifications.Push;
using Local133.Domain.Notifications.Push;
using Local133.Infrastructure.Notifications.Push;
using Local133.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Push;

/// <summary>
/// Envío (9.1): solo a las suscripciones de la sesión vigente (P1), y la respuesta del servicio de push decide qué pasa
/// con cada una (aceptado, 404/410 o falla contada).
/// </summary>
public class PushDeliveryTests(Local133WebFactory factory) : PushTestBase(factory)
{
    private static readonly PushMessage Message = new("Local133", "Aviso de prueba", "/app/notificaciones", "prueba");

    private async Task DeliverAsync(PushAudience audience)
    {
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PushDelivery>().DeliverAsync(new PushJob(audience, Message));
    }

    [Fact]
    public async Task Manda_a_los_dispositivos_del_usuario_y_marca_el_exito()
    {
        var client = await OwnerClientAsync();
        var browser = NewBrowser();
        await SubscribeAsync(client, browser);
        var other = await OwnerClientAsync(OtherEmail);
        await SubscribeAsync(other, NewBrowser());

        await DeliverAsync(new PushAudience.User(await UserIdOfAsync(OwnerEmail)));

        var (target, message) = Assert.Single(Factory.PushTransport.Sent);
        Assert.Equal(new PushTarget(browser.Endpoint, browser.P256dh, browser.Auth), target);
        Assert.Equal(Message, message);
        var mine = (await SubscriptionsAsync()).Single(p => p.Endpoint == browser.Endpoint);
        Assert.NotNull(mine.LastSuccessAt);
        Assert.Equal(0, mine.FailureCount);
    }

    [Fact]
    public async Task No_manda_a_una_suscripcion_de_otra_sesion()
    {
        var client = await OwnerClientAsync();
        await SubscribeAsync(client, NewBrowser());
        // Como si la sesión hubiera cambiado sin pasar por el inicio de sesión (o la fila quedara de antes).
        await WithDbAsync(db => db.Users.Where(u => u.Email == OwnerEmail)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.CurrentSessionId, Guid.NewGuid())));

        await DeliverAsync(new PushAudience.User(await UserIdOfAsync(OwnerEmail)));

        Assert.Empty(Factory.PushTransport.Sent);
    }

    [Fact]
    public async Task A_un_dispositivo_solo_le_llega_si_es_del_usuario()
    {
        var owner = await OwnerClientAsync();
        var mine = NewBrowser();
        await SubscribeAsync(owner, mine);

        await DeliverAsync(new PushAudience.Device(await UserIdOfAsync(OwnerEmail), mine.Endpoint));
        await DeliverAsync(new PushAudience.Device("otro-usuario", mine.Endpoint));

        var (target, _) = Assert.Single(Factory.PushTransport.Sent);
        Assert.Equal(mine.Endpoint, target.Endpoint);
    }

    [Fact]
    public async Task Si_el_servicio_ya_no_la_reconoce_se_borra()
    {
        var client = await OwnerClientAsync();
        await SubscribeAsync(client, NewBrowser());
        Factory.PushTransport.Outcome = PushDeliveryOutcome.Gone;

        await DeliverAsync(new PushAudience.User(await UserIdOfAsync(OwnerEmail)));

        Assert.Empty(await SubscriptionsAsync());
    }

    [Fact]
    public async Task Las_fallas_se_cuentan_y_a_la_quinta_seguida_se_borra()
    {
        var client = await OwnerClientAsync();
        await SubscribeAsync(client, NewBrowser());
        var userId = await UserIdOfAsync(OwnerEmail);
        Factory.PushTransport.Outcome = PushDeliveryOutcome.Failed;

        for (var i = 1; i < PushSubscription.MaxConsecutiveFailures; i++)
        {
            await DeliverAsync(new PushAudience.User(userId));
            Assert.Equal(i, Assert.Single(await SubscriptionsAsync()).FailureCount);
        }

        // Un éxito reinicia la cuenta…
        Factory.PushTransport.Outcome = PushDeliveryOutcome.Delivered;
        await DeliverAsync(new PushAudience.User(userId));
        Assert.Equal(0, Assert.Single(await SubscriptionsAsync()).FailureCount);

        // …y cinco fallas seguidas la borran.
        Factory.PushTransport.Outcome = PushDeliveryOutcome.Failed;
        for (var i = 0; i < PushSubscription.MaxConsecutiveFailures; i++)
        {
            await DeliverAsync(new PushAudience.User(userId));
        }

        Assert.Empty(await SubscriptionsAsync());
    }

    [Fact]
    public async Task Una_excepcion_del_transporte_cuenta_como_falla_y_no_se_propaga()
    {
        var client = await OwnerClientAsync();
        await SubscribeAsync(client, NewBrowser());
        Factory.PushTransport.FailWith = new HttpRequestException("sin red");

        await DeliverAsync(new PushAudience.User(await UserIdOfAsync(OwnerEmail)));

        Assert.Equal(1, Assert.Single(await SubscriptionsAsync()).FailureCount);
    }
}
