using System.Net;
using Local133.Application.Auth;
using Local133.Domain.Merchants;
using Local133.Infrastructure.Identity;
using Local133.Infrastructure.Persistence;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Infrastructure;

/// <summary>Vendedores adicionales de prueba (8.2): hasta la 8.3 no hay alta por invitación, se crean directo.</summary>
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

    /// <summary>Activa o desactiva al vendedor adicional directo en la base (la pantalla del dueño llega en la 8.4).</summary>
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
}
