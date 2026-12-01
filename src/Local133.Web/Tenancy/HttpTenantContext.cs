using System.Globalization;
using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Application.Tenancy;

namespace Local133.Web.Tenancy;

/// <summary>
/// Tenant de la petición web: un usuario con rol <c>Merchant</c> (dueño) o <c>Seller</c> (vendedor adicional, 8.2)
/// solo ve lo de su negocio (claim <see cref="AppClaimTypes.MerchantId"/>). Si le falta el claim no ve nada (falla
/// cerrada). Admin, anónimo (webhook) o fuera de una petición (jobs): sin alcance.
/// </summary>
public sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    /// <summary>Id que no existe: un vendedor sin claim no ve datos de nadie.</summary>
    public const int NoMerchant = -1;

    /// <summary>Id que no existe: un vendedor adicional sin claim de miembro no es nadie.</summary>
    public const int NoMember = -1;

    public bool IsMerchantScoped =>
        User is { } user && (user.IsInRole(Roles.Merchant) || user.IsInRole(Roles.Seller));

    public int? MerchantId => IsMerchantScoped ? ParseOr(AppClaimTypes.MerchantId, NoMerchant) : null;

    public int? MemberId => User is { } user && user.IsInRole(Roles.Seller) ? ParseOr(AppClaimTypes.MemberId, NoMember) : null;

    private ClaimsPrincipal? User => accessor.HttpContext?.User;

    private int ParseOr(string claimType, int fallback)
    {
        var value = User!.FindFirst(claimType)?.Value;
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : fallback;
    }
}
