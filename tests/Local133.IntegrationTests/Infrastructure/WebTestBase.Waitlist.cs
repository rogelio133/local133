using System.Net;
using Local133.Application.Admin;
using Local133.Application.Waitlist;
using Local133.Domain.Waitlist;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Infrastructure;

/// <summary>Ayudas de la lista de espera y del registro por invitación (7.1).</summary>
public abstract partial class WebTestBase
{
    /// <summary>Admin de mentira para las invitaciones creadas desde las pruebas (no necesita existir).</summary>
    protected static readonly AdminActor TestAdmin = new("admin-de-prueba", "admin@prueba.mx");

    protected const string WaitlistUrl = "/lista-de-espera";

    /// <summary>Cliente del sitio con el registro cerrado (<see cref="Local133WebFactory.InviteOnly"/>).</summary>
    protected HttpClient CreateInviteOnlyClient() => CreateClientFor(Factory.InviteOnly);

    protected static HttpClient CreateClientFor(WebApplicationFactory<Program> site) => site.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
        BaseAddress = new Uri("https://localhost"),
    });

    /// <summary>
    /// Anota a la persona como el admin (D7), la invita y regresa el token de la liga del correo. El token en claro solo
    /// sale del correo, como en producción.
    /// </summary>
    protected async Task<string> InviteAsync(string email, string name = OwnerName)
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<IAdminWaitlistActions>()
                .InviteNewAsync(email, name, "https://localhost", TestAdmin);
            Assert.IsType<AdminPlanResult.Done>(result);
        }

        return TokenFromEmail(email);
    }

    /// <summary>Token de la última invitación que se le mandó a <paramref name="email"/>.</summary>
    protected string TokenFromEmail(string email)
    {
        var mail = Factory.Emails.Sent.Last(e => e.To == WaitlistEmail.Normalize(email) && e.Subject == InvitationEmails.Subject);
        var link = mail.Link;
        var start = link.IndexOf(InvitationEmails.LinkPathPrefix, StringComparison.Ordinal);
        Assert.True(start >= 0, link);
        return link[(start + InvitationEmails.LinkPathPrefix.Length)..];
    }

    /// <summary>Abre la liga de la invitación (escribe la cookie) y comprueba que lleva a Register.</summary>
    protected static async Task FollowInvitationAsync(HttpClient client, string token)
    {
        var response = await client.GetAsync("/invitacion/" + token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Identity/Account/Register", Location(response));
    }

    protected async Task<T> WithWaitlistDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected Task<WaitlistEntry?> EntryAsync(string email) =>
        WithWaitlistDbAsync(db => db.WaitlistEntries.AsNoTracking().SingleOrDefaultAsync(e => e.Email == WaitlistEmail.Normalize(email)));

    protected Task<List<Invitation>> InvitationsOfAsync(string email) =>
        WithWaitlistDbAsync(db => db.Invitations.AsNoTracking()
            .Where(i => i.Email == WaitlistEmail.Normalize(email)).OrderBy(i => i.Id).ToListAsync());

    /// <summary>Alta en la lista como si viniera del formulario (sin pasar por HTTP).</summary>
    protected async Task JoinWaitlistAsync(string email, string name = OwnerName, string? referralCode = null)
    {
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IWaitlistSignup>().JoinAsync(
            new WaitlistSignupInput(email, name, null, referralCode, Local133.Domain.Legal.LegalDocuments.CurrentPrivacyNoticeVersion));
    }
}
