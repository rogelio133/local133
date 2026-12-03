using System.Net;
using Local133.Domain.Notifications;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Persistence;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Local133.IntegrationTests.Identity.ExternalLoginTests;

namespace Local133.IntegrationTests.Identity;

/// <summary>
/// Bienvenida del vendedor nuevo (ajustes 2026-12-02): un correo con los primeros pasos cuando su cuenta ya sirve (al
/// crearse confirmada o al confirmar el correo, nunca junto con el de confirmación) y la ventana de Inicio una sola vez.
/// Ninguna de las dos para el vendedor adicional.
/// </summary>
public class WelcomeTests(Local133WebFactory factory) : WebTestBase(factory)
{
    private const string Email = "nueva@prueba.mx";
    private const string ProviderEmail = "externo@prueba.mx"; // el que manda FakeExternalUser por defecto
    private const string Modal = "data-welcome-modal";

    [Fact]
    public async Task Alta_con_invitacion_manda_la_bienvenida_una_vez_y_sin_correo_de_confirmacion()
    {
        var token = await InviteAsync(Email);
        var client = CreateInviteOnlyClient();
        await FollowInvitationAsync(client, token);

        Assert.Equal("/app", Location(await RegisterAsync(client, Email)));

        var welcome = Assert.Single(WelcomeEmails(Email));
        var html = WebUtility.HtmlDecode(welcome.Html);
        Assert.Contains("¡Hola, María!", html); // primer nombre de OwnerName
        // Título de cada paso en negritas, antes de los dos puntos.
        Assert.Contains("<strong>1. Registra tu CLABE:</strong> con ella empieza", html);
        Assert.Contains("<strong>2. Completa tu información:</strong> nombre del negocio", html);
        Assert.Contains("<strong>3. Carga tus productos:</strong> arma tu catálogo", html);
        Assert.Contains("<strong>4. Instala la app:</strong> para una mejor experiencia, entra a Más › Instalar app", html);
        Assert.Contains("<strong>5. Activa las notificaciones:</strong> entra a Más › Notificaciones y actívalas", html);
        Assert.EndsWith("/app/cuenta-bancaria", welcome.Link);
        Assert.DoesNotContain(Factory.Emails.Sent, e => e.Subject == AccountEmails.ConfirmSubject);
        Assert.Equal(1, await WelcomeNotificationsAsync());
    }

    [Fact]
    public async Task Alta_sin_confirmar_manda_la_bienvenida_al_confirmar_el_correo_y_no_la_repite()
    {
        var client = CreateClient();
        Assert.StartsWith("/Identity/Account/RegisterConfirmation", Location(await RegisterAsync(client, Email)));

        // Solo el de confirmación: la bienvenida espera a que la cuenta sirva.
        Assert.Empty(WelcomeEmails(Email));
        var confirmLink = Factory.Emails.Last(Email).Link;

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(confirmLink)).StatusCode);
        Assert.Single(WelcomeEmails(Email));

        // Abrir la liga otra vez no la repite.
        await client.GetAsync(confirmLink);
        Assert.Single(WelcomeEmails(Email));
        Assert.Equal(1, await WelcomeNotificationsAsync());
    }

    [Fact]
    public async Task Alta_con_proveedor_externo_manda_la_bienvenida()
    {
        var client = CreateClient();
        var callback = await StartExternalLoginAsync(client);

        Assert.Equal("/app", Location(await ConfirmExternalAsync(client, callback, ProviderEmail)));

        Assert.Single(WelcomeEmails(ProviderEmail));
    }

    [Fact]
    public async Task Alta_del_vendedor_adicional_no_manda_bienvenida()
    {
        const string owner = "duena@prueba.mx";
        const string seller = "juan@prueba.mx";
        await CreateMerchantAsync(owner);
        var token = await InviteSellerAsync(owner, seller);
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        Assert.Equal("/app/cobrar", Location(await PostFormAsync(client, "/Identity/Account/Register", SellerRegisterFields(seller))));

        Assert.Empty(WelcomeEmails(seller));
        Assert.Equal(0, await WelcomeNotificationsAsync());
    }

    [Fact]
    public async Task La_ventana_de_bienvenida_sale_solo_la_primera_vez()
    {
        await CreateMerchantAsync(Email);
        var client = CreateClient();
        await LoginAsync(client, Email);

        var first = await HtmlAsync(client, "/app");
        Assert.Contains(Modal, first);
        Assert.Contains("¡Te damos la bienvenida, María!", first);
        Assert.Contains("/js/welcome-modal.", first); // con huella: welcome-modal.{hash}.js
        Assert.Contains("4. Instala la app", first);
        Assert.Contains("href=\"/app/mas\"", first);
        Assert.Contains("data-welcome-install-step=\"4\"", first);
        Assert.Contains("5. Activa las notificaciones", first);
        Assert.Contains("href=\"/app/notificaciones\"", first);

        var second = await HtmlAsync(client, "/app");
        Assert.DoesNotContain(Modal, second);
        Assert.DoesNotContain("/js/welcome-modal.", second);
    }

    [Fact]
    public async Task La_ventana_no_sale_si_ya_la_vio()
    {
        await CreateMerchantAsync(Email);
        await WithDbAsync(db => db.Merchants.ExecuteUpdateAsync(s => s.SetProperty(m => m.WelcomeShownAt, DateTimeOffset.UtcNow)));
        var client = CreateClient();
        await LoginAsync(client, Email);

        Assert.DoesNotContain(Modal, await HtmlAsync(client, "/app"));
    }

    [Fact]
    public async Task El_vendedor_adicional_no_ve_la_ventana()
    {
        const string owner = "duena@prueba.mx";
        const string seller = "juan@prueba.mx";
        await CreateMerchantAsync(owner);
        await CreateSellerAsync(seller, owner);
        var client = await SellerClientAsync(seller);

        Assert.DoesNotContain(Modal, await HtmlAsync(client, "/app"));
        // Tampoco la gasta: el dueño la ve en su primera entrada.
        Assert.Null(await WithDbAsync(db => db.Merchants.Select(m => m.WelcomeShownAt).SingleAsync()));
    }

    private IReadOnlyList<SentEmail> WelcomeEmails(string to) =>
        Factory.Emails.Sent
            .Where(e => e.Subject == MerchantEmails.WelcomeSubject && string.Equals(e.To, to, StringComparison.OrdinalIgnoreCase))
            .ToList();

    private Task<int> WelcomeNotificationsAsync() =>
        WithDbAsync(db => db.Notifications.IgnoreQueryFilters().CountAsync(n => n.Type == NotificationType.Welcome));

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
