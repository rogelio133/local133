using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Infrastructure.Identity;
using Local133.Infrastructure.Persistence;
using Local133.Web.Hubs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Local133.Web.Identity;

/// <summary>
/// Sesión única (8.1). Todo inicio de sesión (contraseña, Google, alta, confirmación de correo) pasa por
/// <see cref="SignInWithClaimsAsync"/>: genera una sesión nueva, la guarda en <c>CurrentSessionId</c>, la pone en el
/// claim <see cref="AppClaimTypes.SessionId"/> y avisa a la sesión anterior (<see cref="SalesHub.SessionEndedEvent"/>).
/// <see cref="RefreshSignInAsync"/> conserva la sesión de la cookie; <see cref="SignOutAsync"/> la limpia. Las dos
/// borran los dispositivos suscritos a push de la sesión que termina (9.1).
/// </summary>
public sealed class AppSignInManager(
    UserManager<ApplicationUser> userManager,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory,
    IOptions<IdentityOptions> optionsAccessor,
    ILogger<SignInManager<ApplicationUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<ApplicationUser> confirmation,
    AppDbContext db,
    IHubContext<SalesHub> hub)
    : SignInManager<ApplicationUser>(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
{
    /// <summary>Sesión de la cookie actual mientras corre <see cref="RefreshSignInAsync"/> (no se rota).</summary>
    private Guid? refreshingSessionId;

    public override async Task RefreshSignInAsync(ApplicationUser user)
    {
        // El resultado de AuthenticateAsync queda en caché por petición: base vuelve a pedirlo sin revalidar.
        var auth = await Context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        refreshingSessionId = SessionIdOf(auth.Principal);
        try
        {
            await base.RefreshSignInAsync(user);
        }
        finally
        {
            refreshingSessionId = null;
        }
    }

    public override async Task SignInWithClaimsAsync(
        ApplicationUser user, AuthenticationProperties? authenticationProperties, IEnumerable<Claim> additionalClaims)
    {
        var sessionId = refreshingSessionId ?? await StartSessionAsync(user);
        await base.SignInWithClaimsAsync(
            user, authenticationProperties,
            additionalClaims.Append(new Claim(AppClaimTypes.SessionId, sessionId.ToString())));
    }

    /// <summary>
    /// Un vendedor adicional desactivado por el dueño (8.4) no inicia sesión: con contraseña o con Google queda
    /// en <c>NotAllowed</c>, y Login/ExternalLogin muestran <see cref="SellerAccess.DeactivatedMessage"/>.
    /// </summary>
    public override async Task<bool> CanSignInAsync(ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return await base.CanSignInAsync(user) && !await SellerAccess.IsDeactivatedAsync(db, user.Id);
    }

    public override async Task SignOutAsync()
    {
        var userId = UserManager.GetUserId(Context.User);
        var sessionId = SessionIdOf(Context.User);
        if (userId is not null && sessionId is not null)
        {
            // Solo si sigue siendo la sesión vigente: cerrar una sesión vieja no saca a la nueva.
            await db.Users
                .Where(u => u.Id == userId && u.CurrentSessionId == sessionId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.CurrentSessionId, (Guid?)null));
            // Push (9.1, P1): los dispositivos de esta sesión dejan de recibir avisos.
            await db.PushSubscriptions
                .Where(p => p.UserId == userId && p.SessionId == sessionId)
                .ExecuteDeleteAsync();
        }
        await base.SignOutAsync();
    }

    private async Task<Guid> StartSessionAsync(ApplicationUser user)
    {
        var previous = await db.Users.AsNoTracking()
            .Where(u => u.Id == user.Id)
            .Select(u => u.CurrentSessionId)
            .FirstOrDefaultAsync();

        var sessionId = Guid.NewGuid();
        // ExecuteUpdate y no UserManager.UpdateAsync: no rota el ConcurrencyStamp ni corre los validadores del usuario.
        await db.Users
            .Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.CurrentSessionId, sessionId));
        user.CurrentSessionId = sessionId;

        // Push (9.1, P1): la sesión anterior pierde sus dispositivos; el nuevo se vuelve a suscribir solo (push.js).
        // La 9.5 (M10) encola aquí «Tu sesión se abrió en otro dispositivo» a estas suscripciones antes de borrarlas.
        await db.PushSubscriptions.Where(p => p.UserId == user.Id).ExecuteDeleteAsync();

        if (previous is { } old)
        {
            try
            {
                await hub.Clients.Group(SalesHub.SessionGroupFor(old)).SendAsync(SalesHub.SessionEndedEvent);
            }
            catch (Exception ex)
            {
                // El aviso es cortesía: la sesión vieja queda fuera igual en su siguiente petición.
                Logger.LogWarning(ex, "No se pudo avisar por SignalR el cierre de la sesión anterior.");
            }
        }

        return sessionId;
    }

    private static Guid? SessionIdOf(ClaimsPrincipal? principal) =>
        Guid.TryParse(principal?.FindFirst(AppClaimTypes.SessionId)?.Value, out var sid) ? sid : null;
}
