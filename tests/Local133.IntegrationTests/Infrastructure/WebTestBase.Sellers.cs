using System.Net;
using Local133.Application.Auth;
using Local133.Application.Merchants;
using Local133.Domain.Merchants;
using Local133.Domain.Waitlist;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Identity;
using Local133.Infrastructure.Persistence;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Infrastructure;

/// <summary>Vendedores adicionales de prueba: directo en la base (8.2) o por invitación del dueño (8.3).</summary>
public abstract partial class WebTestBase
{
    /// <summary>Nombre con el que se crean los vendedores adicionales de prueba.</summary>
    public const string SellerDisplayName = "Juan Pérez";

    /// <summary>
    /// Vendedor adicional del negocio de <paramref name="ownerEmail"/>: usuario confirmado con términos aceptados, rol
    /// <c>Seller</c> y su <see cref="MerchantMember"/> (activo o desactivado). Devuelve el id del miembro.
    /// </summary>
    protected async Task<int> CreateSellerAsync(
        string sellerEmail, string ownerEmail, string displayName = SellerDisplayName, bool active = true)
    {
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;

        var user = new ApplicationUser { UserName = sellerEmail, Email = sellerEmail, EmailConfirmed = true };
        user.AcceptLegalDocuments(now);
        AssertSucceeded(await users.CreateAsync(user, Password));
        AssertSucceeded(await users.AddToRoleAsync(user, Roles.Seller));

        var ownerId = await db.Users.Where(u => u.Email == ownerEmail).Select(u => u.Id).SingleAsync();
        var merchantId = await db.Merchants.Where(m => m.UserId == ownerId).Select(m => m.Id).SingleAsync();
        var member = MerchantMember.Create(merchantId, user.Id, displayName, ownerId, now);
        if (!active)
        {
            member.Deactivate(now);
        }

        db.MerchantMembers.Add(member);
        await db.SaveChangesAsync();
        return member.Id;
    }

    /// <summary>Activa o desactiva al vendedor adicional directo en la base (sin pasar por la pantalla del dueño ni cerrar su sesión).</summary>
    protected async Task SetSellerActiveAsync(int memberId, bool active)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var member = await db.MerchantMembers.IgnoreQueryFilters().SingleAsync(m => m.Id == memberId);
        if (active)
        {
            member.Reactivate();
        }
        else
        {
            member.Deactivate(DateTimeOffset.UtcNow);
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Cliente con la sesión del vendedor adicional (ya creado con <see cref="CreateSellerAsync"/>).</summary>
    protected async Task<HttpClient> SellerClientAsync(string sellerEmail)
    {
        var client = CreateClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, sellerEmail)).StatusCode);
        return client;
    }

    /// <summary>Id del negocio del dueño <paramref name="ownerEmail"/>.</summary>
    protected async Task<int> MerchantIdOfAsync(string ownerEmail)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ownerId = await db.Users.Where(u => u.Email == ownerEmail).Select(u => u.Id).SingleAsync();
        return await db.Merchants.Where(m => m.UserId == ownerId).Select(m => m.Id).SingleAsync();
    }

    /// <summary>
    /// Invitación del dueño a un vendedor adicional con el servicio (sin la pantalla de la 8.4). Devuelve el resultado.
    /// </summary>
    protected async Task<SellerActionResult> TryInviteSellerAsync(
        string ownerEmail, string sellerEmail, string displayName = SellerDisplayName)
    {
        var merchantId = await MerchantIdOfAsync(ownerEmail);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ownerId = await db.Users.Where(u => u.Email == ownerEmail).Select(u => u.Id).SingleAsync();
        return await scope.ServiceProvider.GetRequiredService<ISellerInvitationActions>()
            .InviteAsync(merchantId, sellerEmail, displayName, "https://localhost", new OwnerActor(ownerId, ownerEmail));
    }

    /// <summary>Invita y regresa el token de la liga del correo (como en producción, solo sale del correo).</summary>
    protected async Task<string> InviteSellerAsync(string ownerEmail, string sellerEmail, string displayName = SellerDisplayName)
    {
        Assert.IsType<SellerActionResult.Done>(await TryInviteSellerAsync(ownerEmail, sellerEmail, displayName));
        return SellerTokenFromEmail(sellerEmail);
    }

    /// <summary>Token de la última invitación de vendedor adicional que se le mandó a <paramref name="email"/>.</summary>
    protected string SellerTokenFromEmail(string email)
    {
        var mail = Factory.Emails.Sent.Last(e =>
            e.To == WaitlistEmail.Normalize(email) && e.Html.Contains(SellerInvitationEmails.LinkPathPrefix, StringComparison.Ordinal));
        var link = mail.Link;
        var start = link.IndexOf(SellerInvitationEmails.LinkPathPrefix, StringComparison.Ordinal);
        Assert.True(start >= 0, link);
        return link[(start + SellerInvitationEmails.LinkPathPrefix.Length)..];
    }

    /// <summary>Abre la liga de la invitación de vendedor adicional (escribe la cookie) y comprueba que lleva a Register.</summary>
    protected static async Task FollowSellerInvitationAsync(HttpClient client, string token)
    {
        var response = await client.GetAsync(SellerInvitationEmails.LinkPathPrefix + token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Identity/Account/Register", Location(response));
    }

    /// <summary>Campos del alta del vendedor adicional en Register.</summary>
    protected static Dictionary<string, string> SellerRegisterFields(string email, string name = SellerDisplayName) => new()
    {
        ["Input.OwnerName"] = name,
        ["Input.Email"] = email,
        ["Input.Password"] = Password,
        ["Input.ConfirmPassword"] = Password,
        ["Input.AcceptLegal"] = "true",
    };

    /// <summary>Lee de la base sin alcance de tenant.</summary>
    protected async Task<T> WithSellerDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>Cambia el tope de vendedores adicionales (<c>SystemSettings.MaxAdditionalSellers</c>).</summary>
    protected Task SetMaxAdditionalSellersAsync(int max) =>
        WithSellerDbAsync(db => db.SystemSettings.ExecuteUpdateAsync(s => s.SetProperty(x => x.MaxAdditionalSellers, max)));
}
