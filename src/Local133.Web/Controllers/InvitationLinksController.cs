using Local133.Infrastructure.Email;
using Local133.Infrastructure.Identity;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Local133.Web.Controllers;

/// <summary>
/// Liga del correo de invitación (7.1): <c>/invitacion/{token}</c>. Si la invitación sigue vigente, guarda el token en
/// <see cref="InvitationCookie"/> (sobrevive el viaje a Google o Facebook) y manda a Register con el correo fijo.
/// </summary>
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public class InvitationLinksController(Invitations invitations, UserManager<ApplicationUser> userManager, TimeProvider clock) : Controller
{
    public const string UnusablePath = "/invitacion/no-disponible";

    [HttpGet("invitacion/{token}")]
    public async Task<IActionResult> Follow(string token, CancellationToken cancellationToken)
    {
        NoIndex();
        if (User.Identity?.IsAuthenticated == true)
        {
            return LocalRedirect(await PostLoginRedirect.HomeUrlAsync(userManager, await userManager.GetUserAsync(User)));
        }

        var invitation = await invitations.FindUsableAsync(token, cancellationToken);
        if (invitation is null)
        {
            return View("Unusable");
        }

        InvitationCookie.Write(Response, token, invitation.ExpiresAt - clock.GetUtcNow());
        return Redirect(Url.Content("~/Identity/Account/Register"));
    }

    /// <summary>Destino de Register cuando la invitación venció o se usó mientras llenaba el formulario.</summary>
    [HttpGet("invitacion/no-disponible")]
    public IActionResult Unusable()
    {
        NoIndex();
        return View();
    }

    private void NoIndex()
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.CacheControl = "private, no-store";
    }

    /// <summary>Para las pruebas y el admin: la misma ruta que arma el correo.</summary>
    public static string PathFor(string token) => InvitationEmails.LinkPathPrefix + token;
}
