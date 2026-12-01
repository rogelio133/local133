using System.Net;
using Local133.Application.Merchants;
using Local133.Domain.Audit;
using Local133.Domain.Merchants;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Identity;
using Local133.IntegrationTests.Identity;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Areas.Merchant.Models;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Merchants;

/// <summary>
/// Pantalla del dueño «Vendedores adicionales» (/app/vendedores, 8.4): invitar (la liga se ve una sola vez, P3),
/// reenviar, revocar, desactivar (cierra su sesión y no vuelve a entrar), reactivar (límite P5/P7 y plan) y renombrar.
/// </summary>
public class SellersScreenTests(Local133WebFactory factory) : WebTestBase(factory)
{
    private const string OwnerEmail = "duena@prueba.mx";
    private const string SellerEmail = "juan@prueba.mx";
    private const string Url = SellerUrls.List;

    [Fact]
    public async Task El_duenio_ve_la_pantalla_y_el_contador()
    {
        await CreateMerchantAsync(OwnerEmail);
        await CreateSellerAsync("activo@prueba.mx", OwnerEmail, "Ana Ruiz");
        await CreateSellerAsync("inactivo@prueba.mx", OwnerEmail, "Luis Gómez", active: false);
        await InviteSellerAsync(OwnerEmail, SellerEmail);

        var html = await ExternalLoginTests.HtmlAsync(await OwnerClientAsync(), Url);

        Assert.Contains("data-sellers-counter>2 de 3<", html);
        Assert.Contains("Ana Ruiz", html);
        Assert.Contains("Luis Gómez", html);
        Assert.Contains("Desactivado", html);
        Assert.Contains(SellerEmail, html);
        Assert.Contains("data-sellers-invite-open", html); // botón «Invitar»
        Assert.Contains("id=\"invite-seller\"", html); // su modal
        Assert.Contains("data-sellers-invite ", html);
        Assert.DoesNotContain("data-pro-required", html);
    }

    [Fact]
    public async Task Vendedor_adicional_recibe_403_y_anonimo_va_al_login()
    {
        await CreateMerchantAsync(OwnerEmail);
        await CreateSellerAsync(SellerEmail, OwnerEmail);

        var seller = await SellerClientAsync(SellerEmail);
        var denied = await seller.GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.StartsWith("/Identity/Account/AccessDenied", Location(denied));

        var anonymous = await CreateClient().GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        Assert.StartsWith("/Identity/Account/Login", Location(anonymous));
    }

    [Fact]
    public async Task Invitar_manda_el_correo_y_la_liga_se_ve_una_sola_vez()
    {
        await CreateMerchantAsync(OwnerEmail);
        var owner = await OwnerClientAsync();

        var response = await InviteAsync(owner, "  Juan   Pérez ", " Juan@Prueba.MX ");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(Url, Location(response));
        var link = Factory.Emails.Last(SellerEmail).Link;
        Assert.Contains(SellerInvitationEmails.LinkPathPrefix, link);

        var first = await ExternalLoginTests.HtmlAsync(owner, Url);
        Assert.Contains("data-sellers-shared-link", first);
        Assert.Contains(link, first);
        Assert.Contains("Invitación para Juan Pérez", first);
        Assert.Contains("Listo: invitamos a juan@prueba.mx", first);

        var second = await ExternalLoginTests.HtmlAsync(owner, Url);
        Assert.DoesNotContain("data-sellers-shared-link", second);
        Assert.DoesNotContain(link, second);
        Assert.Contains("Pendiente", second);
        Assert.Equal(1, await AuditCountAsync(AuditAction.SellerInvited));
    }

    [Fact]
    public async Task Formulario_invalido_regresa_a_la_pantalla_con_un_aviso()
    {
        await CreateMerchantAsync(OwnerEmail);
        var owner = await OwnerClientAsync();

        var response = await InviteAsync(owner, SellerDisplayName, "no-es-correo");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(Url, Location(response));
        Assert.Contains("El correo no es válido.", await ErrorToastPageAsync(owner));
        Assert.Empty(Factory.Emails.Sent);
        Assert.Equal(0, await AuditCountAsync(AuditAction.SellerInvited));
    }

    [Fact]
    public async Task Correo_con_cuenta_se_rechaza_con_un_aviso()
    {
        await CreateMerchantAsync(OwnerEmail);
        await CreateMerchantAsync(SellerEmail);
        var owner = await OwnerClientAsync();

        var response = await InviteAsync(owner, SellerDisplayName, SellerEmail);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("ya tiene una cuenta en Local133", await ErrorToastPageAsync(owner));
    }

    [Fact]
    public async Task En_el_limite_no_se_muestra_el_formulario_y_el_servidor_rechaza()
    {
        await CreateMerchantAsync(OwnerEmail);
        await SetMaxAdditionalSellersAsync(1);
        await InviteSellerAsync(OwnerEmail, "pendiente@prueba.mx");
        var owner = await OwnerClientAsync();

        var html = await ExternalLoginTests.HtmlAsync(owner, Url);
        Assert.Contains("data-sellers-limit", html);
        Assert.DoesNotContain("data-sellers-invite ", html);

        var response = await owner.PostAsync(Url, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Name"] = SellerDisplayName,
            ["Input.Email"] = SellerEmail,
            ["__RequestVerificationToken"] = await GetAntiforgeryTokenAsync(owner, Url),
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("máximo de 1", await ErrorToastPageAsync(owner));
    }

    [Fact]
    public async Task Reenviar_revoca_la_anterior_y_manda_otra_liga()
    {
        await CreateMerchantAsync(OwnerEmail);
        var firstToken = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var invitation = await OpenInvitationAsync();
        var owner = await OwnerClientAsync();

        var response = await PostActionAsync(owner, SellerUrls.Resend(invitation.Id));

        Assert.Equal(Url, Location(response));
        var secondToken = SellerTokenFromEmail(SellerEmail);
        Assert.NotEqual(firstToken, secondToken);
        Assert.NotNull((await InvitationAsync(invitation.Id)).RevokedAt);
        Assert.Equal(1, await AuditCountAsync(AuditAction.SellerInvitationResent));
        Assert.Contains(secondToken, await ExternalLoginTests.HtmlAsync(owner, Url));
    }

    [Fact]
    public async Task Reenviar_una_vencida_necesita_un_lugar_libre()
    {
        await CreateMerchantAsync(OwnerEmail);
        await SetMaxAdditionalSellersAsync(1);
        await InviteSellerAsync(OwnerEmail, SellerEmail);
        var invitation = await OpenInvitationAsync();
        Factory.Clock.FrozenAt = DateTimeOffset.UtcNow + MerchantInvitation.Lifetime + TimeSpan.FromMinutes(1);
        await CreateSellerAsync("activo@prueba.mx", OwnerEmail);
        var owner = await OwnerClientAsync();

        Assert.Contains("Vencida", await ExternalLoginTests.HtmlAsync(owner, Url));
        await PostActionAsync(owner, SellerUrls.Resend(invitation.Id));

        Assert.Null((await InvitationAsync(invitation.Id)).RevokedAt);
        Assert.Contains("máximo de 1", await ExternalLoginTests.HtmlAsync(owner, Url));
    }

    [Fact]
    public async Task Reenviar_una_usada_o_revocada_se_rechaza()
    {
        await CreateMerchantAsync(OwnerEmail);
        await InviteSellerAsync(OwnerEmail, SellerEmail);
        var invitation = await OpenInvitationAsync();
        var owner = await OwnerClientAsync();
        await PostActionAsync(owner, SellerUrls.Revoke(invitation.Id));
        var sent = Factory.Emails.Sent.Count;

        await PostActionAsync(owner, SellerUrls.Resend(invitation.Id));

        Assert.Equal(sent, Factory.Emails.Sent.Count);
        Assert.Contains(SellerMessages.InvitationNotOpen, await ExternalLoginTests.HtmlAsync(owner, Url));
    }

    [Fact]
    public async Task Revocar_desde_la_pantalla()
    {
        await CreateMerchantAsync(OwnerEmail);
        await InviteSellerAsync(OwnerEmail, SellerEmail);
        var invitation = await OpenInvitationAsync();
        var owner = await OwnerClientAsync();

        await PostActionAsync(owner, SellerUrls.Revoke(invitation.Id));

        Assert.NotNull((await InvitationAsync(invitation.Id)).RevokedAt);
        Assert.Equal(1, await AuditCountAsync(AuditAction.SellerInvitationRevoked));
        Assert.DoesNotContain("data-sellers-invitations", await ExternalLoginTests.HtmlAsync(owner, Url));
    }

    [Fact]
    public async Task Desactivar_cierra_su_sesion_y_ya_no_entra_con_contrasena()
    {
        await CreateMerchantAsync(OwnerEmail);
        var memberId = await CreateSellerAsync(SellerEmail, OwnerEmail);
        var seller = await SellerClientAsync(SellerEmail);
        Assert.Equal(HttpStatusCode.OK, (await seller.GetAsync("/app/cobrar")).StatusCode);

        var owner = await OwnerClientAsync();
        await PostActionAsync(owner, SellerUrls.Deactivate(memberId));

        var member = await MemberAsync(memberId);
        Assert.False(member.IsActive);
        Assert.NotNull(member.DeactivatedAt);
        Assert.Null(await SessionOfAsync(SellerEmail));
        Assert.Equal(1, await AuditCountAsync(AuditAction.SellerDeactivated));

        var page = await seller.GetAsync("/app/cobrar");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith("/Identity/Account/Login", Location(page));

        var login = await LoginAsync(CreateClient(), SellerEmail);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains(SellerAccess.DeactivatedMessage, WebUtility.HtmlDecode(await login.Content.ReadAsStringAsync()));

        // Con la contraseña equivocada no se revela que está desactivado.
        var wrong = await LoginAsync(CreateClient(), SellerEmail, "OtraClave123!");
        Assert.DoesNotContain(SellerAccess.DeactivatedMessage, WebUtility.HtmlDecode(await wrong.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Desactivado_no_entra_con_el_proveedor_externo()
    {
        await CreateMerchantAsync(OwnerEmail);
        var memberId = await CreateSellerAsync(SellerEmail, OwnerEmail);
        using (var scope = Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByEmailAsync(SellerEmail))!;
            var added = await users.AddLoginAsync(user,
                new UserLoginInfo(FakeExternalAuthHandler.SchemeName, Factory.ExternalUser.ProviderKey, "Falso"));
            Assert.True(added.Succeeded);
        }

        await SetSellerActiveAsync(memberId, false);
        var client = CreateClient();
        var callback = await client.GetAsync(await ExternalLoginTests.StartExternalLoginAsync(client));

        Assert.StartsWith("/Identity/Account/Login", Location(callback));
        Assert.Contains(SellerAccess.DeactivatedMessage, await ExternalLoginTests.HtmlAsync(client, Location(callback)!));
    }

    [Fact]
    public async Task Reactivar_dentro_del_limite_y_vuelve_a_entrar()
    {
        await CreateMerchantAsync(OwnerEmail);
        var memberId = await CreateSellerAsync(SellerEmail, OwnerEmail, active: false);
        var owner = await OwnerClientAsync();

        await PostActionAsync(owner, SellerUrls.Reactivate(memberId));

        var member = await MemberAsync(memberId);
        Assert.True(member.IsActive);
        Assert.Null(member.DeactivatedAt);
        Assert.Equal(1, await AuditCountAsync(AuditAction.SellerReactivated));
        Assert.Equal(HttpStatusCode.OK, (await (await SellerClientAsync(SellerEmail)).GetAsync("/app/cobrar")).StatusCode);
    }

    [Fact]
    public async Task Reactivar_se_rechaza_en_el_tope_aunque_se_haya_bajado_el_parametro()
    {
        await CreateMerchantAsync(OwnerEmail);
        await CreateSellerAsync("activo1@prueba.mx", OwnerEmail);
        await CreateSellerAsync("activo2@prueba.mx", OwnerEmail);
        var memberId = await CreateSellerAsync(SellerEmail, OwnerEmail, active: false);
        // P7: se baja a 1 con 2 activos; nadie se desactiva solo.
        await SetMaxAdditionalSellersAsync(1);
        var owner = await OwnerClientAsync();

        var html = await ExternalLoginTests.HtmlAsync(owner, Url);
        Assert.Contains("data-sellers-counter>2 de 1<", html);
        Assert.DoesNotContain("data-seller-reactivate>", html);

        await PostActionAsync(owner, SellerUrls.Reactivate(memberId));

        Assert.False((await MemberAsync(memberId)).IsActive);
        Assert.Equal(2, await WithSellerDbAsync(db => db.MerchantMembers.IgnoreQueryFilters().CountAsync(m => m.IsActive)));
        Assert.Contains("máximo de 1", await ExternalLoginTests.HtmlAsync(owner, Url));
    }

    [Theory]
    [InlineData("basico")]
    [InlineData("vencido")]
    public async Task Sin_el_plan_muestra_el_aviso_de_Pro_y_no_reactiva_pero_si_desactiva(string plan)
    {
        await CreateMerchantAsync(OwnerEmail);
        var activeId = await CreateSellerAsync("activo@prueba.mx", OwnerEmail);
        var inactiveId = await CreateSellerAsync(SellerEmail, OwnerEmail, active: false);
        if (plan == "basico")
        {
            await SeedBasicPlanAsync(OwnerEmail);
        }
        else
        {
            await SeedExpiredPlanAsync(OwnerEmail);
        }

        var owner = await OwnerClientAsync();
        var html = await ExternalLoginTests.HtmlAsync(owner, Url);
        Assert.Contains("data-pro-required", html);
        Assert.Contains("conservan su cuenta", html);
        Assert.DoesNotContain("data-sellers-invite ", html);
        Assert.DoesNotContain("data-sellers-counter", html);

        await PostActionAsync(owner, SellerUrls.Reactivate(inactiveId));
        Assert.False((await MemberAsync(inactiveId)).IsActive);
        Assert.Contains(SellerMessages.PlanNotIncluded, await ExternalLoginTests.HtmlAsync(owner, Url));

        await PostActionAsync(owner, SellerUrls.Deactivate(activeId));
        Assert.False((await MemberAsync(activeId)).IsActive);
    }

    [Fact]
    public async Task Renombrar_cambia_el_nombre_y_deja_auditoria()
    {
        await CreateMerchantAsync(OwnerEmail);
        var memberId = await CreateSellerAsync(SellerEmail, OwnerEmail);
        var owner = await OwnerClientAsync();

        await PostActionAsync(owner, SellerUrls.Rename(memberId), new() { ["Rename.Name"] = "  Ana   Ruiz " });

        Assert.Equal("Ana Ruiz", (await MemberAsync(memberId)).DisplayName);
        var audit = await WithSellerDbAsync(db => db.AuditLogs.AsNoTracking().SingleAsync(a => a.Action == AuditAction.SellerRenamed));
        Assert.Equal($"Cambió el nombre del vendedor adicional {SellerDisplayName} a Ana Ruiz.", audit.Summary);

        await PostActionAsync(owner, SellerUrls.Rename(memberId), new() { ["Rename.Name"] = "Ana 2" });
        Assert.Equal("Ana Ruiz", (await MemberAsync(memberId)).DisplayName);
    }

    [Fact]
    public async Task Un_duenio_no_toca_a_los_vendedores_ni_invitaciones_de_otro()
    {
        await CreateMerchantAsync(OwnerEmail);
        await CreateMerchantAsync("otra@prueba.mx");
        var memberId = await CreateSellerAsync(SellerEmail, "otra@prueba.mx");
        await InviteSellerAsync("otra@prueba.mx", "pendiente@prueba.mx");
        var invitation = await OpenInvitationAsync();
        var owner = await OwnerClientAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await PostActionAsync(owner, SellerUrls.Deactivate(memberId))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostActionAsync(owner, SellerUrls.Reactivate(memberId))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await PostActionAsync(owner, SellerUrls.Rename(memberId), new() { ["Rename.Name"] = "Otro Nombre" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostActionAsync(owner, SellerUrls.Resend(invitation.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostActionAsync(owner, SellerUrls.Revoke(invitation.Id))).StatusCode);

        Assert.True((await MemberAsync(memberId)).IsActive);
        Assert.Null((await InvitationAsync(invitation.Id)).RevokedAt);
        Assert.DoesNotContain(SellerEmail, await ExternalLoginTests.HtmlAsync(owner, Url));
    }

    [Fact]
    public async Task Negocio_dado_de_baja_no_invita_ni_renombra()
    {
        await CreateMerchantAsync(OwnerEmail);
        var memberId = await CreateSellerAsync(SellerEmail, OwnerEmail);
        await WithSellerDbAsync(db => db.Merchants.ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MerchantStatus.Disabled)));
        var owner = await OwnerClientAsync();

        var html = await ExternalLoginTests.HtmlAsync(owner, Url);
        Assert.Contains("data-sellers-disabled", html);
        Assert.DoesNotContain("data-sellers-invite ", html);

        var result = await TryInviteSellerAsync(OwnerEmail, "nuevo@prueba.mx");
        Assert.Equal(SellerMessages.MerchantDisabled, Assert.IsType<SellerActionResult.Rejected>(result).Message);

        await PostActionAsync(owner, SellerUrls.Rename(memberId), new() { ["Rename.Name"] = "Otro Nombre" });
        Assert.Equal(SellerDisplayName, (await MemberAsync(memberId)).DisplayName);

        // Desactivar sí se permite.
        await PostActionAsync(owner, SellerUrls.Deactivate(memberId));
        Assert.False((await MemberAsync(memberId)).IsActive);
    }

    private async Task<HttpClient> OwnerClientAsync()
    {
        var client = CreateClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, OwnerEmail)).StatusCode);
        return client;
    }

    /// <summary>La pantalla después de un rechazo: trae el toast de error (parcial _Notifications).</summary>
    private static async Task<string> ErrorToastPageAsync(HttpClient owner)
    {
        var html = await ExternalLoginTests.HtmlAsync(owner, Url);
        Assert.Contains("data-notification=\"error\"", html);
        return html;
    }

    private static Task<HttpResponseMessage> InviteAsync(HttpClient owner, string name, string email) =>
        PostFormAsync(owner, Url, new Dictionary<string, string> { ["Input.Name"] = name, ["Input.Email"] = email });

    /// <summary>POST de una acción de la lista (token de la pantalla); sigue sin redirigir.</summary>
    private static Task<HttpResponseMessage> PostActionAsync(
        HttpClient owner, string actionUrl, Dictionary<string, string>? fields = null) =>
        PostFormAsync(owner, Url, fields ?? [], actionUrl);

    private Task<MerchantInvitation> OpenInvitationAsync() =>
        WithSellerDbAsync(db => db.MerchantInvitations.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(i => i.UsedAt == null && i.RevokedAt == null));

    private Task<MerchantInvitation> InvitationAsync(int id) =>
        WithSellerDbAsync(db => db.MerchantInvitations.IgnoreQueryFilters().AsNoTracking().SingleAsync(i => i.Id == id));

    private Task<MerchantMember> MemberAsync(int id) =>
        WithSellerDbAsync(db => db.MerchantMembers.IgnoreQueryFilters().AsNoTracking().SingleAsync(m => m.Id == id));

    private Task<Guid?> SessionOfAsync(string email) =>
        WithSellerDbAsync(db => db.Users.Where(u => u.Email == email).Select(u => u.CurrentSessionId).SingleAsync());

    private Task<int> AuditCountAsync(AuditAction action) =>
        WithSellerDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == action));
}
