using System.Net;
using Local133.Application.Auth;
using Local133.Domain.Audit;
using Local133.Domain.Merchants;
using Local133.Infrastructure.Identity;
using Local133.IntegrationTests.Identity;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Merchants;

/// <summary>
/// Alta del vendedor adicional con la invitación del dueño (8.3), con contraseña y con proveedor externo. Todas con
/// <c>Registration:Mode=InviteOnly</c> (<see cref="Local133WebFactory.InviteOnly"/>): la invitación del dueño brinca el
/// candado del registro.
/// </summary>
public class SellerSignUpTests(Local133WebFactory factory) : WebTestBase(factory)
{
    private const string OwnerEmail = "duena@prueba.mx";
    private const string SellerEmail = "juan@prueba.mx";
    private const string RegisterUrl = "/Identity/Account/Register";

    [Fact]
    public async Task Register_muestra_el_negocio_el_correo_fijo_y_sin_codigo_de_referido()
    {
        await CreateMerchantAsync(OwnerEmail);
        await WithSellerDbAsync(db => db.Merchants.ExecuteUpdateAsync(s => s.SetProperty(m => m.BusinessName, "Tacos Doña Mary")));
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        var form = await ExternalLoginTests.HtmlAsync(client, RegisterUrl);

        Assert.Contains("<strong>Tacos Doña Mary</strong> te invitó a cobrar con Local133", form);
        Assert.Contains($"value=\"{SellerDisplayName}\"", form);
        var email = System.Text.RegularExpressions.Regex.Match(form, "<input[^>]*id=\"Input_Email\"[^>]*>").Value;
        Assert.Contains("readonly", email);
        Assert.Contains($"value=\"{SellerEmail}\"", email);
        Assert.DoesNotContain("Input.ReferralCode", form);
    }

    [Fact]
    public async Task Alta_con_contrasena_crea_al_vendedor_adicional_y_entra_a_cobrar()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        var response = await PostFormAsync(client, RegisterUrl, SellerRegisterFields(SellerEmail, "Juan Antonio Pérez"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/app/cobrar", Location(response));
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(InvitationCookie.Name + "=;", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/app/cobrar")).StatusCode);

        var merchantId = await MerchantIdOfAsync(OwnerEmail);
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(SellerEmail);
        Assert.NotNull(user);
        Assert.True(user.EmailConfirmed);
        Assert.NotNull(user.TermsAcceptedAt);
        Assert.True(await users.IsInRoleAsync(user, Roles.Seller));
        Assert.False(await users.IsInRoleAsync(user, Roles.Merchant));

        var db = scope.ServiceProvider.GetRequiredService<Local133.Infrastructure.Persistence.AppDbContext>();
        Assert.False(await db.Merchants.AnyAsync(m => m.UserId == user.Id));
        var member = await db.MerchantMembers.SingleAsync(m => m.UserId == user.Id);
        Assert.Equal(merchantId, member.MerchantId);
        Assert.Equal("Juan Antonio Pérez", member.DisplayName);
        Assert.True(member.IsActive);
        var ownerId = await db.Users.Where(u => u.Email == OwnerEmail).Select(u => u.Id).SingleAsync();
        Assert.Equal(ownerId, member.InvitedByUserId);

        var invitation = await db.MerchantInvitations.SingleAsync();
        Assert.NotNull(invitation.UsedAt);
        Assert.Equal(member.Id, invitation.MerchantMemberId);
        // Nace confirmada (P2): sin correo de confirmación.
        Assert.DoesNotContain(Factory.Emails.Sent, e => e.Subject == AccountEmails.ConfirmSubject);

        // Auditoría del alta (8.6): la hace el vendedor adicional, en el negocio del dueño.
        var audit = await db.AuditLogs.SingleAsync(a => a.Action == AuditAction.SellerJoined);
        Assert.Equal(merchantId, audit.MerchantId);
        Assert.Equal(user.Id, audit.ActorUserId);
        Assert.Contains("Juan Antonio Pérez", audit.Summary);
    }

    [Fact]
    public async Task El_correo_alterado_en_el_formulario_se_ignora()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        var response = await PostFormAsync(client, RegisterUrl, SellerRegisterFields("otro@prueba.mx"));

        Assert.Equal("/app/cobrar", Location(response));
        Assert.Equal(SellerEmail, await WithSellerDbAsync(db => db.Users.Where(u => u.Email != OwnerEmail).Select(u => u.Email).SingleAsync()));
    }

    [Fact]
    public async Task Vencida_mientras_llena_el_formulario_no_crea_nada()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);
        var antiforgery = await GetAntiforgeryTokenAsync(client, RegisterUrl);

        Factory.Clock.FrozenAt = DateTimeOffset.UtcNow + MerchantInvitation.Lifetime + TimeSpan.FromMinutes(1);
        var fields = new Dictionary<string, string>(SellerRegisterFields(SellerEmail)) { ["__RequestVerificationToken"] = antiforgery };
        var response = await client.PostAsync(RegisterUrl, new FormUrlEncodedContent(fields));

        Assert.Equal("/equipo/invitacion/no-disponible", Location(response));
        Assert.Equal(1, await UsersCountAsync());

        // La cookie ya no sirve: Register vuelve a la lista de espera (registro cerrado), no a la invitación vencida.
        Assert.Equal(WaitlistUrl, Location(await client.GetAsync(RegisterUrl)));
    }

    [Fact]
    public async Task Usada_no_sirve_otra_vez()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var first = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(first, token);
        Assert.Equal("/app/cobrar", Location(await PostFormAsync(first, RegisterUrl, SellerRegisterFields(SellerEmail))));

        var second = await CreateInviteOnlyClient().GetAsync("/equipo/invitacion/" + token);

        Assert.Contains("data-seller-invitation-unusable", await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Dos_altas_simultaneas_con_la_misma_liga_crean_una_sola_cuenta()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var posts = new List<(HttpClient Client, Dictionary<string, string> Fields)>();
        for (var i = 0; i < 3; i++)
        {
            var client = CreateInviteOnlyClient();
            await FollowSellerInvitationAsync(client, token);
            posts.Add((client, new Dictionary<string, string>(SellerRegisterFields(SellerEmail))
            {
                ["__RequestVerificationToken"] = await GetAntiforgeryTokenAsync(client, RegisterUrl),
            }));
        }

        var responses = await Task.WhenAll(posts.Select(p => p.Client.PostAsync(RegisterUrl, new FormUrlEncodedContent(p.Fields))));

        Assert.Single(responses, r => Location(r) == "/app/cobrar");
        Assert.DoesNotContain(responses, r => r.StatusCode == HttpStatusCode.InternalServerError);
        Assert.Equal(2, await UsersCountAsync());
        Assert.Equal(1, await WithSellerDbAsync(db => db.MerchantMembers.IgnoreQueryFilters().CountAsync()));
        // Las altas que se revirtieron no dejan auditoría (8.6).
        Assert.Equal(1, await WithSellerDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == AuditAction.SellerJoined)));
    }

    [Fact]
    public async Task Correo_que_ya_tiene_cuenta_no_acepta_la_invitacion()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        await CreateMerchantAsync(SellerEmail);
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        var response = await PostFormAsync(client, RegisterUrl, SellerRegisterFields(SellerEmail));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(SellerInvitationMessages.EmailTaken, await DecodedAsync(response));
        Assert.Equal(0, await WithSellerDbAsync(db => db.MerchantMembers.IgnoreQueryFilters().CountAsync()));
    }

    [Fact]
    public async Task Con_el_tope_alcanzado_no_se_crea_nada()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        await CreateSellerAsync("activo@prueba.mx", OwnerEmail);
        await SetMaxAdditionalSellersAsync(1);
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        var response = await PostFormAsync(client, RegisterUrl, SellerRegisterFields(SellerEmail));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(SellerInvitationMessages.LimitReached, await DecodedAsync(response));
        Assert.Null(await WithSellerDbAsync(db => db.Users.SingleOrDefaultAsync(u => u.Email == SellerEmail)));
        Assert.Null(await WithSellerDbAsync(db => db.MerchantInvitations.IgnoreQueryFilters().Select(i => i.UsedAt).SingleAsync()));
    }

    [Fact]
    public async Task Con_el_plan_basico_la_cuenta_se_crea_pero_no_cobra()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        await SeedBasicPlanAsync(OwnerEmail);
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        Assert.Equal("/app/cobrar", Location(await PostFormAsync(client, RegisterUrl, SellerRegisterFields(SellerEmail))));
        Assert.Equal(1, await WithSellerDbAsync(db => db.MerchantMembers.IgnoreQueryFilters().CountAsync(m => m.IsActive)));
    }

    [Fact]
    public async Task Alta_con_proveedor_del_mismo_correo_liga_la_cuenta()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        Factory.ExternalUser.Email = "Juan@Prueba.mx";
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        var callback = await ExternalLoginTests.StartExternalLoginAsync(client);
        var form = await ExternalLoginTests.HtmlAsync(client, callback);
        Assert.Contains("te invitó a cobrar con Local133", form);
        Assert.Contains($"value=\"{SellerDisplayName}\"", form);
        Assert.DoesNotContain("Input.ReferralCode", form);

        var confirm = await ExternalLoginTests.ConfirmExternalAsync(client, callback, SellerEmail, ownerName: SellerDisplayName);

        Assert.Equal("/app/cobrar", Location(confirm));
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(SellerEmail);
        Assert.NotNull(user);
        Assert.True(user.EmailConfirmed);
        Assert.False(await users.HasPasswordAsync(user));
        Assert.True(await users.IsInRoleAsync(user, Roles.Seller));
        Assert.Equal(FakeExternalAuthHandler.SchemeName, Assert.Single(await users.GetLoginsAsync(user)).LoginProvider);
        Assert.Equal(1, await WithSellerDbAsync(db => db.MerchantMembers.IgnoreQueryFilters().CountAsync(m => m.UserId == user.Id)));
        Assert.Equal(1, await WithSellerDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == AuditAction.SellerJoined && a.ActorUserId == user.Id)));
    }

    [Theory]
    [InlineData("otro@prueba.mx")]
    [InlineData(null)]
    public async Task Proveedor_con_otro_correo_regresa_a_register_con_el_aviso(string? providerEmail)
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        Factory.ExternalUser.Email = providerEmail;
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        var callback = await client.GetAsync(await ExternalLoginTests.StartExternalLoginAsync(client));

        Assert.StartsWith(RegisterUrl, Location(callback));
        var register = await ExternalLoginTests.HtmlAsync(client, Location(callback)!);
        Assert.Contains($"Tu invitación es para {SellerEmail}", register);
        Assert.Equal(1, await UsersCountAsync());
    }

    [Fact]
    public async Task Proveedor_con_correo_que_ya_tiene_cuenta_avisa_p4()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        await CreateMerchantAsync(SellerEmail);
        Factory.ExternalUser.Email = SellerEmail;
        var client = CreateInviteOnlyClient();
        await FollowSellerInvitationAsync(client, token);

        var callback = await client.GetAsync(await ExternalLoginTests.StartExternalLoginAsync(client));

        Assert.StartsWith(RegisterUrl, Location(callback));
        Assert.Contains(SellerInvitationMessages.EmailTaken, await ExternalLoginTests.HtmlAsync(client, Location(callback)!));
        Assert.Equal(0, await WithSellerDbAsync(db => db.MerchantMembers.IgnoreQueryFilters().CountAsync()));
    }

    private Task<int> UsersCountAsync() => WithSellerDbAsync(db => db.Users.CountAsync());

    private static async Task<string> DecodedAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
}
