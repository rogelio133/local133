using Local133.Application.Auth;
using Local133.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Local133.Web.Identity;

/// <summary>
/// Sesión única (8.1): un usuario solo tiene sesión en un dispositivo. <see cref="AppSignInManager"/> guarda el id de
/// la sesión en <c>ApplicationUser.CurrentSessionId</c> y en el claim <see cref="AppClaimTypes.SessionId"/>; aquí se
/// compara en cada petición autenticada (antes del <c>SecurityStampValidator</c>).
/// </summary>
public static class SingleSession
{
    /// <summary>Parámetro del login que muestra el aviso (<c>?sesion=otro-dispositivo</c>).</summary>
    public const string QueryKey = "sesion";

    public const string QueryValue = "otro-dispositivo";

    public const string Message = "Tu sesión se abrió en otro dispositivo.";

    /// <summary>Header del 401 de <c>/api</c> y <c>/hubs</c> cuando la sesión se abrió en otro dispositivo.</summary>
    public const string ResponseHeader = "X-Session-Ended";

    /// <summary>Marca en <c>HttpContext.Items</c>: la cookie se rechazó porque hay una sesión más nueva.</summary>
    private static readonly object EndedKey = new();

    public static bool EndedElsewhere(HttpContext context) => context.Items.ContainsKey(EndedKey);

    /// <summary>
    /// Rechaza la cookie si su <c>sid</c> no es la sesión vigente del usuario: sin claim (cookie anterior a la 8.1),
    /// sin sesión vigente (cerró sesión) o con otra (se abrió en otro dispositivo; solo este caso lleva el aviso).
    /// </summary>
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var services = context.HttpContext.RequestServices;
        var userIdClaim = services.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.UserIdClaimType;
        var userId = context.Principal?.FindFirst(userIdClaim)?.Value;
        if (userId is null)
        {
            return; // No es una cookie de usuario de Identity: no hay nada que comparar.
        }

        var cookieSid = Guid.TryParse(context.Principal!.FindFirst(AppClaimTypes.SessionId)?.Value, out var sid) ? sid : (Guid?)null;
        var currentSid = await services.GetRequiredService<AppDbContext>().Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.CurrentSessionId)
            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

        if (cookieSid is not null && cookieSid == currentSid)
        {
            return;
        }

        if (cookieSid is not null && currentSid is not null)
        {
            context.HttpContext.Items[EndedKey] = true;
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
    }

    /// <summary>
    /// Para el <c>SecurityStampValidator</c>: el principal nuevo sale de la fábrica de claims, sin el <c>sid</c>; se
    /// copia del actual, o la sesión se cerraría sola en cada revalidación (30 min).
    /// </summary>
    public static Task KeepSessionId(SecurityStampRefreshingPrincipalContext context)
    {
        var sid = context.CurrentPrincipal?.FindFirst(AppClaimTypes.SessionId);
        if (sid is not null && context.NewPrincipal?.Identity is System.Security.Claims.ClaimsIdentity identity
            && !identity.HasClaim(c => c.Type == AppClaimTypes.SessionId))
        {
            identity.AddClaim(new System.Security.Claims.Claim(AppClaimTypes.SessionId, sid.Value));
        }
        return Task.CompletedTask;
    }
}
