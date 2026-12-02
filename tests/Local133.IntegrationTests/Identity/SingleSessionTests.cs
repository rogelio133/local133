using System.Net;
using Local133.Application.Auth;
using Local133.IntegrationTests.Infrastructure;
using Local133.Infrastructure.Identity;
using Local133.Infrastructure.Persistence;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Local133.IntegrationTests.Identity;

/// <summary>
/// 8.1, sesión única: un usuario solo tiene sesión en un dispositivo; la sesión nueva cierra la anterior
/// (<see cref="AppSignInManager"/> y <see cref="SingleSession"/>).
/// </summary>
public class SingleSessionTests(Local133WebFactory factory) : WebTestBase(factory)
{
    private const string MerchantEmail = "sesion@prueba.mx";
    private const string AdminEmail = "admin-sesion@prueba.mx";
    private const string LoginPath = "/Identity/Account/Login";
    private const string EndedQuery = SingleSession.QueryKey + "=" + SingleSession.QueryValue;

    [Fact]
    public async Task Entrar_en_otro_dispositivo_cierra_la_sesion_anterior()
    {
        await CreateMerchantAsync(MerchantEmail);
        var first = CreateClient();
        var oldCookie = AuthCookieOf(await LoginAsync(first, MerchantEmail));
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/app")).StatusCode);

        var second = CreateClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(second, MerchantEmail)).StatusCode);

        // Vistas: al login con el aviso.
        var page = await first.GetAsync("/app");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith(LoginPath, Location(page));
        Assert.Contains(EndedQuery, Location(page));

        // /api: 401 con el header para el JS de la pantalla del QR.
        var api = await RawGetAsync("/api/sales/1", oldCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
        Assert.True(api.Headers.Contains(SingleSession.ResponseHeader));

        // La sesión nueva sigue entrando.
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/app")).StatusCode);
    }

    [Fact]
    public async Task El_admin_tambien_tiene_una_sola_sesion()
    {
        await CreateConfirmedUserAsync(AdminEmail, Roles.Admin);
        var first = CreateClient();
        await LoginAsync(first, AdminEmail);
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/admin/clientes")).StatusCode);

        await LoginAsync(CreateClient(), AdminEmail);

        var page = await first.GetAsync("/admin/clientes");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Contains(EndedQuery, Location(page));
    }

    [Fact]
    public async Task Cerrar_sesion_limpia_la_sesion_vigente()
    {
        await CreateMerchantAsync(MerchantEmail);
        var client = CreateClient();
        var cookie = AuthCookieOf(await LoginAsync(client, MerchantEmail));
        Assert.NotNull(await SessionIdAsync(MerchantEmail));

        Assert.Equal(HttpStatusCode.Redirect, (await PostFormAsync(client, "/Identity/Account/Manage", new Dictionary<string, string>(), "/Identity/Account/Logout")).StatusCode);

        Assert.Null(await SessionIdAsync(MerchantEmail));
        // La cookie copiada antes de salir ya no sirve (y no lleva el aviso: nadie entró en otro dispositivo).
        var page = await RawGetAsync("/app", cookie);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith(LoginPath, Location(page));
        Assert.DoesNotContain(EndedQuery, Location(page));
    }

    [Fact]
    public async Task Cambiar_la_contrasena_conserva_la_sesion()
    {
        await CreateMerchantAsync(MerchantEmail);
        var client = CreateClient();
        await LoginAsync(client, MerchantEmail);
        var before = await SessionIdAsync(MerchantEmail);

        // ChangePassword usa RefreshSignInAsync: emite otra cookie con el mismo sid.
        var change = await PostFormAsync(client, "/Identity/Account/Manage/ChangePassword", new Dictionary<string, string>
        {
            ["Input.OldPassword"] = Password,
            ["Input.NewPassword"] = "Nueva12345",
            ["Input.ConfirmPassword"] = "Nueva12345",
        });
        Assert.Equal(HttpStatusCode.Redirect, change.StatusCode);

        Assert.Equal(before, await SessionIdAsync(MerchantEmail));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/app")).StatusCode);
    }

    [Fact]
    public async Task Revalidar_el_security_stamp_conserva_la_sesion()
    {
        await CreateMerchantAsync(MerchantEmail);
        await using var site = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
        var client = site.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost"),
        });
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, MerchantEmail)).StatusCode);

        // Cada petición regenera el principal con la fábrica de claims; sin copiar el sid la segunda ya quedaría fuera.
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/app")).StatusCode);
        }
    }

    [Fact]
    public async Task Una_cookie_sin_sid_queda_fuera()
    {
        await CreateMerchantAsync(MerchantEmail);
        await LoginAsync(CreateClient(), MerchantEmail); // hay una sesión vigente

        // Cookie como las anteriores a la 8.1: el principal de la fábrica de claims, sin local133:sid.
        string cookie;
        using (var scope = Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var principal = await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>()
                .CreateAsync((await users.FindByEmailAsync(MerchantEmail))!);
            Assert.False(principal.HasClaim(c => c.Type == AppClaimTypes.SessionId));
            var options = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(IdentityConstants.ApplicationScheme);
            var now = Factory.Clock.GetUtcNow();
            var ticket = new AuthenticationTicket(principal,
                new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = now.AddHours(1) },
                IdentityConstants.ApplicationScheme);
            cookie = options.TicketDataFormat.Protect(ticket);
        }

        var page = await RawGetAsync("/app", cookie);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith(LoginPath, Location(page));
    }

    [Fact]
    public async Task El_login_muestra_el_aviso_solo_con_el_parametro()
    {
        var client = CreateClient();

        Assert.Contains("Tu sesión se abrió en otro dispositivo.",
            await ExternalLoginTests.HtmlAsync(client, $"{LoginPath}?{EndedQuery}"));
        Assert.DoesNotContain("Tu sesión se abrió en otro dispositivo.", await ExternalLoginTests.HtmlAsync(client, LoginPath));
    }

    private async Task<Guid?> SessionIdAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.Where(u => u.Email == email).Select(u => u.CurrentSessionId).SingleAsync();
    }

    /// <summary>Valor de la cookie de sesión que puso la respuesta (para usarla después como «el otro dispositivo»).</summary>
    private static string AuthCookieOf(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies), "La respuesta no puso cookies.");
        var auth = Assert.Single(cookies, c => c.StartsWith("local133.auth=", StringComparison.Ordinal));
        return auth["local133.auth=".Length..auth.IndexOf(';')];
    }

    /// <summary>GET con solo la cookie de sesión dada, sin guardar lo que responda el servidor.</summary>
    private async Task<HttpResponseMessage> RawGetAsync(string url, string authCookie)
    {
        var client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
            BaseAddress = new Uri("https://localhost"),
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Cookie", $"local133.auth={authCookie}");
        return await client.SendAsync(request);
    }
}
