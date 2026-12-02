using System.Globalization;
using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Infrastructure.Identity;
using Local133.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Local133.Web.Identity;

/// <summary>
/// Agrega a la sesión el id del negocio del usuario (<see cref="AppClaimTypes.MerchantId"/>), que usa
/// <see cref="Tenancy.HttpTenantContext"/>: el suyo si es dueño, o el del negocio al que pertenece si es vendedor
/// adicional <b>activo</b> (8.2), junto con <see cref="AppClaimTypes.MemberId"/>. Un vendedor adicional desactivado no
/// recibe claims de negocio (falla cerrada: las políticas lo dejan fuera). Corre al iniciar sesión y en cada
/// revalidación del security stamp.
/// </summary>
public sealed class AppClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<IdentityOptions> options,
    AppDbContext db)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        var merchantId = await db.Merchants.Where(m => m.UserId == user.Id).Select(m => (int?)m.Id).SingleOrDefaultAsync();
        if (merchantId is { } id)
        {
            identity.AddClaim(new Claim(AppClaimTypes.MerchantId, Format(id)));
            return identity;
        }

        // Sin filtro de tenant: en la revalidación del security stamp la petición ya viene con alcance.
        var member = await db.MerchantMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.UserId == user.Id && m.IsActive)
            .Select(m => new { m.Id, m.MerchantId })
            .SingleOrDefaultAsync();
        if (member is not null)
        {
            identity.AddClaim(new Claim(AppClaimTypes.MerchantId, Format(member.MerchantId)));
            identity.AddClaim(new Claim(AppClaimTypes.MemberId, Format(member.Id)));
        }

        return identity;
    }

    private static string Format(int id) => id.ToString(CultureInfo.InvariantCulture);
}
