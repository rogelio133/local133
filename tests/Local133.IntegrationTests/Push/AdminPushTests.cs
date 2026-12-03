using System.Net;
using Local133.Application.Auth;
using Local133.Application.Notifications.Push;
using Local133.Infrastructure.Notifications.Push;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Push;

/// <summary>
/// Push del admin (9.3): se suscribe desde <c>/admin/notificaciones</c>, recibe lo que va a
/// <see cref="PushAudience.Admins"/> (y nadie más) y su aviso de prueba lleva a su pantalla.
/// </summary>
public class AdminPushTests(Local133WebFactory factory) : PushTestBase(factory)
{
    private const string AdminEmail = "admin@prueba.mx";
    private const string AdminPage = "/admin/notificaciones";

    private static readonly PushMessage Message = new("Pey no responde", "Revisa Pey.", "/admin/alertas", "alert-1", PushUrgency.High);

    private async Task<HttpClient> AdminClientAsync(string email = AdminEmail)
    {
        await CreateConfirmedUserAsync(email, Roles.Admin);
        var client = CreateClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, email)).StatusCode);
        return client;
    }

    private async Task DeliverAsync(PushAudience audience)
    {
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PushDelivery>().DeliverAsync(new PushJob(audience, Message));
    }

    [Fact]
    public async Task Las_alertas_llegan_a_los_dispositivos_de_los_admins_y_no_a_los_vendedores()
    {
        var admin = await AdminClientAsync();
        var adminBrowser = NewBrowser();
        Assert.Equal(HttpStatusCode.OK, (await SubscribeAsync(admin, adminBrowser, AdminPage)).StatusCode);
        var second = await AdminClientAsync("admin2@prueba.mx");
        var secondBrowser = NewBrowser();
        await SubscribeAsync(second, secondBrowser, AdminPage);
        var owner = await OwnerClientAsync();
        await SubscribeAsync(owner, NewBrowser());

        await DeliverAsync(new PushAudience.Admins());

        Assert.Equal(
            new[] { adminBrowser.Endpoint, secondBrowser.Endpoint }.Order(),
            Factory.PushTransport.Sent.Select(s => s.Target.Endpoint).Order());
    }

    [Fact]
    public async Task Un_admin_con_otra_sesion_no_recibe()
    {
        var admin = await AdminClientAsync();
        await SubscribeAsync(admin, NewBrowser(), AdminPage);
        await WithDbAsync(db => db.Users.Where(u => u.Email == AdminEmail)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.CurrentSessionId, Guid.NewGuid())));

        await DeliverAsync(new PushAudience.Admins());

        Assert.Empty(Factory.PushTransport.Sent);
    }

    [Fact]
    public async Task El_aviso_de_prueba_del_admin_lleva_a_su_pantalla()
    {
        var admin = await AdminClientAsync();
        var browser = NewBrowser();
        await SubscribeAsync(admin, browser, AdminPage);

        var response = await SendAsync(admin, HttpMethod.Post, TestUrl, new { endpoint = browser.Endpoint }, tokenPage: AdminPage);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var (audience, message) = Assert.Single(Factory.Push.Sent);
        Assert.IsType<PushAudience.Device>(audience);
        Assert.Equal(PushApiController.AdminTestMessage, message);
        Assert.Equal("/admin/notificaciones", message.Url);
    }
}
