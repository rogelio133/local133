using System.Net;
using Local133.Application.Merchants;
using Local133.Domain.Audit;
using Local133.Domain.Common;
using Local133.Domain.Merchants;
using Local133.Infrastructure.Email;
using Local133.IntegrationTests.Identity;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Merchants;

/// <summary>
/// Invitación del dueño a un vendedor adicional (8.3): el servicio que la emite (la pantalla llega en la 8.4), su correo
/// y la liga <c>/equipo/invitacion/{token}</c>.
/// </summary>
public class SellerInvitationTests(Local133WebFactory factory) : WebTestBase(factory)
{
    private const string OwnerEmail = "duena@prueba.mx";
    private const string SellerEmail = "juan@prueba.mx";

    [Fact]
    public async Task Invitar_manda_el_correo_con_la_liga_y_deja_auditoria()
    {
        await CreateMerchantAsync(OwnerEmail);
        await SeedTrialAsync(OwnerEmail);
        await UpdateBusinessNameAsync("Tacos Doña Mary");

        var result = Assert.IsType<SellerInvitationResult.Done>(await TryInviteSellerAsync(OwnerEmail, " Juan@Prueba.MX "));

        var mail = Factory.Emails.Last(SellerEmail);
        Assert.Equal("Tacos Doña Mary te invitó a cobrar con Local133", mail.Subject);
        Assert.Contains("¡Hola, Juan!", mail.Html);
        Assert.StartsWith("https://localhost" + SellerInvitationEmails.LinkPathPrefix, mail.Link);
        Assert.Equal(mail.Link, result.Link);

        var invitation = Assert.Single(await InvitationsAsync());
        Assert.Equal(SellerEmail, invitation.Email);
        Assert.Equal(SellerDisplayName, invitation.DisplayName);
        Assert.Equal(await MerchantIdOfAsync(OwnerEmail), invitation.MerchantId);
        Assert.DoesNotContain(SellerTokenFromEmail(SellerEmail), invitation.TokenHash);

        var audit = await WithSellerDbAsync(db => db.AuditLogs.AsNoTracking().SingleAsync());
        Assert.Equal(AuditAction.SellerInvited, audit.Action);
        Assert.Equal(OwnerEmail, audit.ActorEmail);
        Assert.Equal(invitation.MerchantId, audit.MerchantId);
        Assert.DoesNotContain(SellerTokenFromEmail(SellerEmail), audit.Details);
    }

    [Fact]
    public async Task Reenviar_revoca_la_anterior_y_solo_sirve_la_nueva()
    {
        await CreateMerchantAsync(OwnerEmail);
        var first = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var second = await InviteSellerAsync(OwnerEmail, SellerEmail);

        var invitations = await InvitationsAsync();
        Assert.Equal(2, invitations.Count);
        Assert.NotNull(invitations[0].RevokedAt);
        Assert.Null(invitations[1].RevokedAt);
        Assert.Equal(1, await WithSellerDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == AuditAction.SellerInvitationResent)));

        var client = CreateInviteOnlyClient();
        await AssertUnusableAsync(client, first);
        await FollowSellerInvitationAsync(client, second);
    }

    [Fact]
    public async Task Revocar_deja_la_liga_sin_servir_y_queda_en_la_auditoria()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var invitation = Assert.Single(await InvitationsAsync());

        var result = await RevokeAsync(invitation.Id);

        Assert.IsType<SellerInvitationResult.Done>(result);
        Assert.IsType<SellerInvitationResult.Rejected>(await RevokeAsync(invitation.Id));
        Assert.Equal(1, await WithSellerDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == AuditAction.SellerInvitationRevoked)));
        await AssertUnusableAsync(CreateInviteOnlyClient(), token);
    }

    [Fact]
    public async Task Basico_y_vencido_no_invitan()
    {
        await CreateMerchantAsync(OwnerEmail);
        await SeedBasicPlanAsync(OwnerEmail);
        Assert.IsType<SellerInvitationResult.Rejected>(await TryInviteSellerAsync(OwnerEmail, SellerEmail));

        await SeedExpiredPlanAsync(OwnerEmail);
        Assert.IsType<SellerInvitationResult.Rejected>(await TryInviteSellerAsync(OwnerEmail, SellerEmail));

        Assert.Empty(await InvitationsAsync());
        Assert.Empty(Factory.Emails.Sent);
    }

    [Fact]
    public async Task Correo_que_ya_tiene_cuenta_no_se_invita()
    {
        await CreateMerchantAsync(OwnerEmail);
        await CreateMerchantAsync(SellerEmail);

        var result = Assert.IsType<SellerInvitationResult.Rejected>(await TryInviteSellerAsync(OwnerEmail, SellerEmail));

        Assert.Contains("ya tiene una cuenta", result.Message);
        Assert.Empty(await InvitationsAsync());
    }

    [Fact]
    public async Task Activos_e_invitaciones_pendientes_cuentan_contra_el_limite()
    {
        await CreateMerchantAsync(OwnerEmail);
        await SetMaxAdditionalSellersAsync(2);
        await CreateSellerAsync("activo@prueba.mx", OwnerEmail);
        await InviteSellerAsync(OwnerEmail, "pendiente@prueba.mx");

        var result = Assert.IsType<SellerInvitationResult.Rejected>(await TryInviteSellerAsync(OwnerEmail, SellerEmail));

        Assert.Contains("máximo de 2", result.Message);
        // Reenviar a una pendiente no suma: se revoca la anterior antes de contar.
        Assert.IsType<SellerInvitationResult.Done>(await TryInviteSellerAsync(OwnerEmail, "pendiente@prueba.mx"));
    }

    [Fact]
    public async Task Si_el_correo_no_sale_la_invitacion_queda_y_regresa_la_liga()
    {
        await CreateMerchantAsync(OwnerEmail);
        Factory.Emails.FailWith = new InvalidOperationException("Resend caído");

        var result = Assert.IsType<SellerInvitationResult.Rejected>(await TryInviteSellerAsync(OwnerEmail, SellerEmail));

        Assert.Contains("no salió el correo", result.Message);
        Assert.Contains(SellerInvitationEmails.LinkPathPrefix, result.Link);
        Assert.Single(await InvitationsAsync());
    }

    [Fact]
    public async Task Liga_vigente_guarda_la_cookie_y_lleva_a_register_sin_indexar()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);

        var response = await CreateInviteOnlyClient().GetAsync(SellerInvitationEmails.LinkPathPrefix + token);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Identity/Account/Register", Location(response));
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(InvitationCookie.Name + "=", StringComparison.Ordinal));
        Assert.Equal("noindex, nofollow", response.Headers.GetValues("X-Robots-Tag").Single());
    }

    [Fact]
    public async Task Liga_vencida_o_inexistente_muestra_que_no_esta_disponible()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var client = CreateInviteOnlyClient();

        await AssertUnusableAsync(client, new string('a', InvitationToken.Length));
        await AssertUnusableAsync(client, "no-es-un-token");

        Factory.Clock.FrozenAt = DateTimeOffset.UtcNow + MerchantInvitation.Lifetime + TimeSpan.FromMinutes(1);
        await AssertUnusableAsync(client, token);
    }

    [Fact]
    public async Task Con_sesion_iniciada_la_liga_lleva_a_su_inicio()
    {
        await CreateMerchantAsync(OwnerEmail);
        var token = await InviteSellerAsync(OwnerEmail, SellerEmail);
        var client = CreateClient();
        await LoginAsync(client, OwnerEmail);

        var response = await client.GetAsync(SellerInvitationEmails.LinkPathPrefix + token);

        Assert.Equal("/app", Location(response));
    }

    [Fact]
    public async Task Pagina_de_no_disponible_no_manda_a_la_lista_de_espera()
    {
        var html = await ExternalLoginTests.HtmlAsync(CreateInviteOnlyClient(), "/equipo/invitacion/no-disponible");

        Assert.Contains("Pídele una nueva a quien te invitó", html);
        Assert.DoesNotContain("Ir a la lista de espera", html);
    }

    private async Task AssertUnusableAsync(HttpClient client, string token)
    {
        var response = await client.GetAsync(SellerInvitationEmails.LinkPathPrefix + token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("data-seller-invitation-unusable", await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.Any(c => c.StartsWith(InvitationCookie.Name + "=", StringComparison.Ordinal)));
    }

    private Task<List<MerchantInvitation>> InvitationsAsync() =>
        WithSellerDbAsync(db => db.MerchantInvitations.IgnoreQueryFilters().AsNoTracking().OrderBy(i => i.Id).ToListAsync());

    private async Task<SellerInvitationResult> RevokeAsync(int invitationId)
    {
        var merchantId = await MerchantIdOfAsync(OwnerEmail);
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISellerInvitationActions>()
            .RevokeAsync(merchantId, invitationId, new OwnerActor("duena-id", OwnerEmail));
    }

    private Task UpdateBusinessNameAsync(string name) =>
        WithSellerDbAsync(db => db.Merchants.ExecuteUpdateAsync(s => s.SetProperty(m => m.BusinessName, name)));
}
