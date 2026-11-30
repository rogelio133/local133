using System.Net;
using System.Text.RegularExpressions;
using Local133.Application.Admin;
using Local133.Application.Waitlist;
using Local133.Domain.Waitlist;
using Local133.Infrastructure.Identity;
using Local133.Infrastructure.Persistence;
using Local133.IntegrationTests.Identity;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Waitlist;

/// <summary>
/// Candado del registro (7.1) con <c>Registration:Mode=InviteOnly</c>: sin invitación vigente no se crea ninguna cuenta,
/// ni con contraseña ni con Google/Facebook; con invitación, la cuenta nace confirmada y la invitación queda usada.
/// </summary>
public class RegistrationLockTests(Local133WebFactory factory) : WebTestBase(factory)
{
    private const string Email = "invitada@prueba.mx";
    private const string RegisterUrl = "/Identity/Account/Register";

    [Theory]
    [InlineData("", WaitlistUrl)]
    [InlineData("?codigo=abc-234", WaitlistUrl + "?codigo=ABC234")]
    [InlineData("?codigo=%3Cx%3E", WaitlistUrl)]
    public async Task Register_sin_invitacion_lleva_a_la_lista_de_espera_con_el_codigo(string query, string expected)
    {
        var response = await CreateInviteOnlyClient().GetAsync(RegisterUrl + query);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(expected, Location(response));
    }

    [Fact]
    public async Task Post_de_Register_sin_invitacion_no_crea_nada()
    {
        var client = CreateInviteOnlyClient();

        var response = await PostFormAsync(client, WaitlistUrl, RegisterFields(Email), RegisterUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/invitacion/no-disponible", Location(response));
        Assert.Equal(0, await UsersCountAsync());
    }

    [Fact]
    public async Task Con_invitacion_valida_la_cuenta_nace_confirmada_entra_y_marca_la_invitacion()
    {
        var token = await InviteAsync(Email, "Ana López");
        var client = CreateInviteOnlyClient();
        await FollowInvitationAsync(client, token);

        var form = await ExternalLoginTests.HtmlAsync(client, RegisterUrl);
        Assert.Contains("Tienes una invitación para <strong>invitada@prueba.mx</strong>", form);
        Assert.Contains("value=\"Ana López\"", form);
        AssertReadonlyEmail(form);

        var response = await RegisterAsync(client, Email);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/app", Location(response));
        var user = await WithWaitlistDbAsync(db => db.Users.AsNoTracking().SingleAsync());
        Assert.True(user.EmailConfirmed);
        var entry = await EntryAsync(Email);
        Assert.Equal(WaitlistStatus.Registered, entry!.Status);
        Assert.NotNull(entry.MerchantId);
        Assert.NotNull(Assert.Single(await InvitationsOfAsync(Email)).UsedAt);
        // Sin correo de confirmación: solo el de la invitación.
        Assert.DoesNotContain(Factory.Emails.Sent, e => e.Subject == AccountEmails.ConfirmSubject);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(InvitationCookie.Name + "=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task El_correo_del_formulario_se_ignora_y_la_cuenta_es_la_de_la_invitacion()
    {
        var token = await InviteAsync(Email);
        var client = CreateInviteOnlyClient();
        await FollowInvitationAsync(client, token);

        Assert.Equal(HttpStatusCode.Redirect, (await RegisterAsync(client, "otra@prueba.mx")).StatusCode);

        var user = await WithWaitlistDbAsync(db => db.Users.AsNoTracking().SingleAsync());
        Assert.Equal(Email, user.Email);
    }

    [Fact]
    public async Task AccountRegistration_rechaza_otro_correo_sin_token_o_con_token_invalido()
    {
        var token = await InviteAsync(Email);

        Assert.Equal(InvitationMessages.EmailMismatchError, await CreateDirectAsync("otra@prueba.mx", token));
        Assert.Equal(InvitationMessages.RequiredError, await CreateDirectAsync(Email, null));
        Assert.Equal(InvitationMessages.InvalidError, await CreateDirectAsync(Email, new string('a', 43)));
        Assert.Equal(0, await UsersCountAsync());
        Assert.Null(Assert.Single(await InvitationsOfAsync(Email)).UsedAt);
    }

    [Fact]
    public async Task Vencida_no_sirve()
    {
        var token = await InviteAsync(Email);
        Factory.Clock.FrozenAt = DateTimeOffset.UtcNow + Invitation.Lifetime + TimeSpan.FromMinutes(1);

        var response = await CreateInviteOnlyClient().GetAsync("/invitacion/" + token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Tu invitación venció o ya se usó", await response.Content.ReadAsStringAsync());
        Assert.Equal(InvitationMessages.InvalidError, await CreateDirectAsync(Email, token));
    }

    [Fact]
    public async Task Si_vence_mientras_llena_el_formulario_no_crea_la_cuenta()
    {
        var token = await InviteAsync(Email);
        var client = CreateInviteOnlyClient();
        await FollowInvitationAsync(client, token);
        var antiforgery = await GetAntiforgeryTokenAsync(client, RegisterUrl);
        Factory.Clock.FrozenAt = DateTimeOffset.UtcNow + Invitation.Lifetime + TimeSpan.FromMinutes(1);

        var fields = new Dictionary<string, string>(RegisterFields(Email)) { ["__RequestVerificationToken"] = antiforgery };
        var response = await client.PostAsync(RegisterUrl, new FormUrlEncodedContent(fields));

        Assert.Equal("/invitacion/no-disponible", Location(response));
        Assert.Equal(0, await UsersCountAsync());
    }

    [Fact]
    public async Task Usada_no_sirve_otra_vez()
    {
        var token = await InviteAsync(Email);
        var first = CreateInviteOnlyClient();
        await FollowInvitationAsync(first, token);
        Assert.Equal("/app", Location(await RegisterAsync(first, Email)));

        var again = await CreateInviteOnlyClient().GetAsync("/invitacion/" + token);

        Assert.Contains("Tu invitación venció o ya se usó", await again.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Revocada_no_sirve()
    {
        var token = await InviteAsync(Email);
        var entry = await EntryAsync(Email);
        using (var scope = Factory.Services.CreateScope())
        {
            Assert.IsType<AdminPlanResult.Done>(
                await scope.ServiceProvider.GetRequiredService<IAdminWaitlistActions>().RevokeAsync(entry!.Id, TestAdmin));
        }

        var response = await CreateInviteOnlyClient().GetAsync("/invitacion/" + token);

        Assert.Contains("Tu invitación venció o ya se usó", await response.Content.ReadAsStringAsync());
        Assert.Equal(WaitlistStatus.Pending, (await EntryAsync(Email))!.Status);
    }

    [Fact]
    public async Task Dos_registros_con_el_mismo_token_solo_uno_pasa()
    {
        var token = await InviteAsync(Email);
        var clients = new[] { CreateInviteOnlyClient(), CreateInviteOnlyClient() };
        var posts = new List<(HttpClient Client, Dictionary<string, string> Fields)>();
        foreach (var client in clients)
        {
            await FollowInvitationAsync(client, token);
            posts.Add((client, new Dictionary<string, string>(RegisterFields(Email))
            {
                ["__RequestVerificationToken"] = await GetAntiforgeryTokenAsync(client, RegisterUrl),
            }));
        }

        var responses = await Task.WhenAll(posts.Select(p => p.Client.PostAsync(RegisterUrl, new FormUrlEncodedContent(p.Fields))));

        Assert.Single(responses, r => Location(r) == "/app");
        Assert.Equal(1, await UsersCountAsync());
        Assert.NotNull(Assert.Single(await InvitationsOfAsync(Email)).UsedAt);
    }

    [Fact]
    public async Task Google_o_Facebook_sin_cuenta_ni_invitacion_regresa_a_Login_con_el_aviso()
    {
        var client = CreateInviteOnlyClient();
        var callback = await ExternalLoginTests.StartExternalLoginAsync(client);

        var response = await client.GetAsync(callback);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Identity/Account/Login", Location(response));
        var login = await ExternalLoginTests.HtmlAsync(client, Location(response)!);
        Assert.Contains("Para crear tu cuenta necesitas una invitación", login);
        Assert.Contains("href=\"/lista-de-espera\"", login);
        Assert.Equal(0, await UsersCountAsync());
    }

    [Fact]
    public async Task Google_o_Facebook_con_invitacion_crea_la_cuenta_con_el_correo_de_la_invitacion()
    {
        Factory.ExternalUser.Email = "otro-del-proveedor@prueba.mx";
        var token = await InviteAsync(Email);
        var client = CreateInviteOnlyClient();
        await FollowInvitationAsync(client, token);
        var callback = await ExternalLoginTests.StartExternalLoginAsync(client);

        var page = await ExternalLoginTests.HtmlAsync(client, callback);
        AssertReadonlyEmail(page);

        var response = await ExternalLoginTests.ConfirmExternalAsync(client, callback, "cambiado@prueba.mx");

        Assert.Equal("/app", Location(response));
        var user = await WithWaitlistDbAsync(db => db.Users.AsNoTracking().SingleAsync());
        Assert.Equal(Email, user.Email);
        Assert.True(user.EmailConfirmed);
        Assert.Equal(WaitlistStatus.Registered, (await EntryAsync(Email))!.Status);
    }

    [Fact]
    public async Task Con_la_cuenta_externa_ya_ligada_entra_como_siempre()
    {
        // Alta con el proveedor en el sitio abierto; luego entra con el registro cerrado.
        var open = CreateClient();
        var openCallback = await ExternalLoginTests.StartExternalLoginAsync(open);
        Assert.Equal(HttpStatusCode.OK, (await open.GetAsync(openCallback)).StatusCode);
        Assert.Equal("/app", Location(await ExternalLoginTests.ConfirmExternalAsync(open, openCallback, Factory.ExternalUser.Email!)));

        var client = CreateInviteOnlyClient();
        var callback = await ExternalLoginTests.StartExternalLoginAsync(client);
        var response = await client.GetAsync(callback);

        Assert.Equal("/app", Location(response));
    }

    [Fact]
    public async Task La_liga_r_guarda_el_codigo_y_lleva_a_la_lista_de_espera()
    {
        await CreateMerchantAsync("quien-invita@prueba.mx");
        var code = await WithWaitlistDbAsync(db => db.Merchants.Select(m => m.ReferralCode).SingleAsync());

        var response = await CreateInviteOnlyClient().GetAsync("/r/" + code);

        Assert.Equal(WaitlistUrl + "?codigo=" + code, Location(response));
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(ReferralCookie.Name + "=" + code, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Con_sesion_la_liga_de_la_invitacion_lleva_a_su_inicio()
    {
        var token = await InviteAsync(Email);
        await CreateMerchantAsync("vendedor@prueba.mx");
        var client = CreateInviteOnlyClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, "vendedor@prueba.mx")).StatusCode);

        var response = await client.GetAsync("/invitacion/" + token);

        Assert.Equal("/app", Location(response));
    }

    [Fact]
    public async Task Las_ligas_de_crear_cuenta_dicen_lista_de_espera()
    {
        var client = CreateInviteOnlyClient();

        var home = await ExternalLoginTests.HtmlAsync(client, "/");
        var login = await ExternalLoginTests.HtmlAsync(client, "/Identity/Account/Login");

        Assert.Contains("href=\"/lista-de-espera\">Únete a la lista de espera</a>", home);
        Assert.Contains("href=\"/lista-de-espera\">Únete a la lista de espera</a>", login);
        Assert.DoesNotContain("href=\"/Identity/Account/Register", home + login);
    }

    // --- Registro abierto ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Abierto_la_lista_de_espera_lleva_a_Register_con_el_codigo()
    {
        var response = await CreateClient().GetAsync(WaitlistUrl + "?codigo=abc234");

        Assert.Equal("/Identity/Account/Register?codigo=ABC234", Location(response));
    }

    [Fact]
    public async Task Abierto_se_registra_sin_invitacion_como_antes()
    {
        var client = CreateClient();

        var response = await RegisterAsync(client, "libre@prueba.mx");

        Assert.StartsWith("/Identity/Account/RegisterConfirmation", Location(response));
        Assert.Equal(1, await UsersCountAsync());
    }

    [Fact]
    public async Task Abierto_una_invitacion_vigente_tambien_se_consume()
    {
        var token = await InviteAsync(Email);
        var client = CreateClient();
        await FollowInvitationAsync(client, token);

        Assert.Equal("/app", Location(await RegisterAsync(client, Email)));

        Assert.Equal(WaitlistStatus.Registered, (await EntryAsync(Email))!.Status);
    }

    private static Dictionary<string, string> RegisterFields(string email) => new()
    {
        ["Input.OwnerName"] = OwnerName,
        ["Input.Email"] = email,
        ["Input.Password"] = Password,
        ["Input.ConfirmPassword"] = Password,
        ["Input.AcceptLegal"] = "true",
    };

    private static void AssertReadonlyEmail(string html)
    {
        var input = Regex.Match(html, "<input[^>]*id=\"Input_Email\"[^>]*>").Value;
        Assert.Contains("readonly", input);
        Assert.Contains("value=\"invitada@prueba.mx\"", input);
    }

    private Task<int> UsersCountAsync() => WithWaitlistDbAsync(db => db.Users.CountAsync());

    /// <summary>Llama directo al alta del sitio cerrado y regresa el código del primer error (o <c>null</c> si pasó).</summary>
    private async Task<string?> CreateDirectAsync(string email, string? token)
    {
        using var scope = Factory.InviteOnly.Services.CreateScope();
        var user = new ApplicationUser { UserName = email, Email = email }.AcceptLegalDocuments(DateTimeOffset.UtcNow);
        var result = await scope.ServiceProvider.GetRequiredService<AccountRegistration>()
            .CreateMerchantAsync(user, OwnerName, Password, invitationToken: token);
        return result.Succeeded ? null : result.Errors.First().Code;
    }
}
