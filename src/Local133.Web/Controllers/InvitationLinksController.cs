using Local133.Infrastructure.Email;
using Local133.Infrastructure.Identity;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Local133.Web.Controllers;

/// <summary>
/// Ligas de invitación: la de la lista de espera (7.1, <c>/invitacion/{token}</c>) y la del dueño a un vendedor adicional
/// (8.3, <c>/equipo/invitacion/{token}</c>). Si la invitación sigue vigente, guarda el token en
/// <see cref="InvitationCookie"/> (sobrevive el viaje a Google o Facebook) y manda a Register con el correo fijo.
/// </summary>
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public class InvitationLinksController(
    Invitations invitations,
    SellerInvitations sellerInvitations,
    UserManager<ApplicationUser> userManager,
    TimeProvider clock) : Controller
{
    public const string UnusablePath = "/invitacion/no-disponible";

    /// <summary>Invitación de vendedor adicional vencida, usada, revocada o inexistente (8.3).</summary>
    public const string SellerUnusablePath = "/equipo/invitacion/no-disponible";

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

    /// <summary>Liga de la invitación del dueño a un vendedor adicional (8.3).</summary>
    [HttpGet("equipo/invitacion/{token}")]
    public async Task<IActionResult> FollowSeller(string token, CancellationToken cancellationToken)
    {
        NoIndex();
        if (User.Identity?.IsAuthenticated == true)
        {
            // Con sesión iniciada no se mezcla una cuenta existente con la invitación: a su inicio.
            return LocalRedirect(await PostLoginRedirect.HomeUrlAsync(userManager, await userManager.GetUserAsync(User)));
        }

        var invitation = await sellerInvitations.FindUsableAsync(token, cancellationToken);
        if (invitation is null)
        {
            return View("SellerUnusable");
        }

        InvitationCookie.Write(Response, token, invitation.ExpiresAt - clock.GetUtcNow());
        return Redirect(Url.Content("~/Identity/Account/Register"));
    }

    /// <summary>Destino de Register cuando la invitación de vendedor adicional venció o se usó mientras llenaba el formulario.</summary>
    [HttpGet("equipo/invitacion/no-disponible")]
    public IActionResult SellerUnusable()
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

    /// <summary>Para las pruebas y la pantalla del dueño: la misma ruta que arma el correo del vendedor adicional.</summary>
    public static string SellerPathFor(string token) => SellerInvitationEmails.LinkPathPrefix + token;
}
