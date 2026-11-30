using System.Net;
using Local133.Domain.Audit;
using Local133.Domain.Waitlist;
using Local133.Infrastructure.Email;
using Local133.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Local133.IntegrationTests.Admin;

/// <summary>Pantalla del admin de la lista de espera (7.1): acceso, invitar, reenviar, revocar, descartar y auditoría.</summary>
public class AdminWaitlistTests(Local133WebFactory factory) : AdminTestBase(factory)
{
    private const string ListUrl = "/admin/lista-de-espera";
    private const string Person = "persona@prueba.mx";

    [Fact]
    public async Task Solo_entra_el_admin()
    {
        var anonymous = await CreateClient().GetAsync(ListUrl);
        Assert.StartsWith("/Identity/Account/Login", Location(anonymous));

        await CreateMerchantAsync("vendedor@prueba.mx");
        var merchant = CreateClient();
        await LoginAsync(merchant, "vendedor@prueba.mx");
        Assert.StartsWith("/Identity/Account/AccessDenied", Location(await merchant.GetAsync(ListUrl)));

        var admin = await AdminAsync();
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(ListUrl)).StatusCode);
    }

    [Fact]
    public async Task La_lista_muestra_las_pendientes_con_sus_datos()
    {
        await JoinWaitlistAsync(Person, "Luis Pérez", "ABC234");
        var admin = await AdminAsync();

        var html = await (await admin.GetAsync(ListUrl)).Content.ReadAsStringAsync();

        Assert.Contains("Luis Pérez", html);
        Assert.Contains(Person, html);
        Assert.Contains("ABC234", html);
        Assert.Contains("data-waitlist-invite", html);
        Assert.Contains("href=\"/admin/lista-de-espera\"", html); // liga del menú
        Assert.Contains("data-waitlist-new-open", html); // botón «Invitar a alguien»
        Assert.Contains("id=\"waitlist-new\"", html); // su modal
        Assert.DoesNotContain("data-notification=", html); // sin avisos pendientes
    }

    [Fact]
    public async Task Los_chips_de_estatus_empiezan_con_todas_y_atenuan_los_contadores_en_cero()
    {
        // Ajustes 2026-11-30: «Todas» primero; sin estatus en la URL siguen activas las pendientes.
        await JoinWaitlistAsync(Person, "Luis Pérez", "ABC234");
        var admin = await AdminAsync();

        var html = await (await admin.GetAsync(ListUrl)).Content.ReadAsStringAsync();

        var tabs = System.Text.RegularExpressions.Regex.Matches(html, "data-waitlist-tab=\"(?<slug>[^\"]+)\"")
            .Select(match => match.Groups["slug"].Value);
        Assert.Equal(new[] { "todas", "pendientes", "invitadas", "registradas", "descartadas" }, tabs);
        Assert.Contains("data-filter-chips", html);
        Assert.Matches("class=\"filter-chip is-active\" aria-current=\"page\"\\s+href=\"/admin/lista-de-espera\" data-waitlist-tab=\"pendientes\"", html);
        Assert.Contains("<span class=\"filter-chip-count\">1</span>", html);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(html, "<span class=\"filter-chip-count is-zero\">0</span>").Count);
    }

    [Fact]
    public async Task Invitar_manda_la_liga_sin_guardar_el_token_y_queda_en_la_bitacora()
    {
        await JoinWaitlistAsync(Person);
        var entry = await EntryAsync(Person);
        var admin = await AdminAsync();

        var response = await PostFormAsync(admin, ListUrl, new Dictionary<string, string> { ["volver"] = ListUrl }, $"{ListUrl}/{entry!.Id}/invitar");

        Assert.Equal(ListUrl, Location(response));
        var mail = Factory.Emails.Last(Person);
        Assert.Equal(InvitationEmails.Subject, mail.Subject);
        Assert.StartsWith("https://localhost/invitacion/", mail.Link);
        var token = TokenFromEmail(Person);
        var invitation = Assert.Single(await InvitationsOfAsync(Person));
        Assert.Equal(Invitation.HashToken(token), invitation.TokenHash);
        Assert.NotEqual(token, invitation.TokenHash);
        Assert.Equal(WaitlistStatus.Invited, (await EntryAsync(Person))!.Status);
        var audit = await WithDbAsync(db => db.AuditLogs.AsNoTracking().SingleAsync(a => a.Action == AuditAction.WaitlistInvited));
        Assert.Contains(Person, audit.Summary);
        Assert.DoesNotContain(token, audit.Details ?? "");
        var html = await (await admin.GetAsync(ListUrl + "?estatus=invitadas")).Content.ReadAsStringAsync();
        AssertToast(html, "success", "Listo: invitamos a persona@prueba.mx", autoHide: true);
        // Se muestra una sola vez.
        Assert.DoesNotContain("data-notification=", await (await admin.GetAsync(ListUrl + "?estatus=invitadas")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Reenviar_revoca_la_anterior()
    {
        await JoinWaitlistAsync(Person);
        var entry = await EntryAsync(Person);
        var admin = await AdminAsync();
        await PostFormAsync(admin, ListUrl, new Dictionary<string, string>(), $"{ListUrl}/{entry!.Id}/invitar");
        var first = TokenFromEmail(Person);

        await PostFormAsync(admin, ListUrl, new Dictionary<string, string>(), $"{ListUrl}/{entry.Id}/invitar");

        var second = TokenFromEmail(Person);
        Assert.NotEqual(first, second);
        var invitations = await InvitationsOfAsync(Person);
        Assert.Equal(2, invitations.Count);
        Assert.NotNull(invitations[0].RevokedAt);
        Assert.Null(invitations[1].RevokedAt);
        Assert.Equal(1, await WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == AuditAction.WaitlistInvitationResent)));
        Assert.Contains("Tu invitación venció o ya se usó",
            await (await CreateInviteOnlyClient().GetAsync("/invitacion/" + first)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Revocar_la_regresa_a_la_fila()
    {
        var token = await InviteAsync(Person);
        var entry = await EntryAsync(Person);
        var admin = await AdminAsync();

        await PostFormAsync(admin, ListUrl, new Dictionary<string, string>(), $"{ListUrl}/{entry!.Id}/revocar");

        Assert.Equal(WaitlistStatus.Pending, (await EntryAsync(Person))!.Status);
        Assert.NotNull(Assert.Single(await InvitationsOfAsync(Person)).RevokedAt);
        Assert.Equal(1, await WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == AuditAction.WaitlistInvitationRevoked)));
        Assert.Contains("Tu invitación venció o ya se usó",
            await (await CreateInviteOnlyClient().GetAsync("/invitacion/" + token)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Descartar_la_saca_de_la_fila()
    {
        await JoinWaitlistAsync(Person);
        var entry = await EntryAsync(Person);
        var admin = await AdminAsync();

        await PostFormAsync(admin, ListUrl, new Dictionary<string, string>(), $"{ListUrl}/{entry!.Id}/descartar");

        Assert.Equal(WaitlistStatus.Discarded, (await EntryAsync(Person))!.Status);
        Assert.Equal(1, await WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == AuditAction.WaitlistDiscarded)));
    }

    [Fact]
    public async Task Invitar_a_alguien_nuevo_crea_la_entrada_y_la_invitacion()
    {
        var admin = await AdminAsync();

        var response = await PostFormAsync(admin, ListUrl, new Dictionary<string, string>
        {
            ["New.Email"] = " Nueva@Prueba.mx ",
            ["New.Name"] = "Rosa Díaz",
        }, $"{ListUrl}/nueva");

        Assert.Equal(ListUrl + "?estatus=invitadas", Location(response));
        var entry = await EntryAsync("nueva@prueba.mx");
        Assert.NotNull(entry);
        Assert.True(entry.AddedByAdmin);
        Assert.Equal(WaitlistStatus.Invited, entry.Status);
        Assert.Equal("Rosa Díaz", entry.Name);
        Assert.Equal(InvitationEmails.Subject, Factory.Emails.Last("nueva@prueba.mx").Subject);
    }

    [Fact]
    public async Task No_invita_un_correo_que_ya_tiene_cuenta()
    {
        await CreateMerchantAsync("vendedor@prueba.mx");
        var admin = await AdminAsync();

        await PostFormAsync(admin, ListUrl, new Dictionary<string, string>
        {
            ["New.Email"] = "vendedor@prueba.mx",
            ["New.Name"] = "Vendedor",
        }, $"{ListUrl}/nueva");

        Assert.Null(await EntryAsync("vendedor@prueba.mx"));
        Assert.DoesNotContain(Factory.Emails.Sent, e => e.Subject == InvitationEmails.Subject);
        var html = await (await admin.GetAsync(ListUrl + "?estatus=invitadas")).Content.ReadAsStringAsync();
        AssertToast(html, "error", "vendedor@prueba.mx ya tiene una cuenta en Local133.", autoHide: false);
    }

    [Fact]
    public async Task Si_no_sale_el_correo_avisa_que_hay_que_reenviar()
    {
        await JoinWaitlistAsync(Person);
        var entry = await EntryAsync(Person);
        var admin = await AdminAsync();
        Factory.Emails.FailWith = new InvalidOperationException("Resend caído");

        await PostFormAsync(admin, ListUrl, new Dictionary<string, string>(), $"{ListUrl}/{entry!.Id}/invitar");
        Factory.Emails.FailWith = null;

        Assert.Equal(WaitlistStatus.Invited, (await EntryAsync(Person))!.Status);
        AssertToast(await (await admin.GetAsync(ListUrl)).Content.ReadAsStringAsync(), "error", "no salió el correo", autoHide: false);
    }

    /// <summary>El aviso sale como toast (parcial _Notifications): tipo, si se borra solo y el texto.</summary>
    private static void AssertToast(string html, string kind, string text, bool autoHide)
    {
        var start = html.IndexOf($"data-notification=\"{kind}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"No hay toast de tipo {kind}.");
        var toastStart = html.LastIndexOf("<div class=\"toast ", start, StringComparison.Ordinal);
        var toast = html[toastStart..html.IndexOf("</button>", start, StringComparison.Ordinal)];
        Assert.Contains($"data-bs-autohide=\"{(autoHide ? "true" : "false")}\"", toast);
        Assert.Contains(text, toast);
    }
}
