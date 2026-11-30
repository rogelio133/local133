using Local133.Application.Waitlist;
using Local133.Domain.Legal;
using Local133.Infrastructure.Identity;
using Local133.Web.Hosting;
using Local133.Web.Identity;
using Local133.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Local133.Web.Controllers;

/// <summary>
/// Lista de espera pública (7.1). Con el registro abierto redirige a Register. La respuesta es la misma para un alta
/// nueva, un correo repetido, uno con cuenta y el campo trampa (D6): no revela qué correos existen.
/// </summary>
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("lista-de-espera")]
public class WaitlistController(
    IWaitlistSignup signup,
    IOptions<RegistrationOptions> registration,
    UserManager<ApplicationUser> userManager,
    ILogger<WaitlistController> logger) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? codigo)
    {
        if (await RedirectAwayAsync(codigo) is { } away)
        {
            return away;
        }

        return View(new WaitlistFormInput { ReferralCode = ReferralCookie.Proposed(Request, codigo) });
    }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(WaitlistRateLimit.PolicyName)]
    public async Task<IActionResult> Join(WaitlistFormInput input, CancellationToken cancellationToken)
    {
        if (await RedirectAwayAsync(input.ReferralCode) is { } away)
        {
            return away;
        }

        if (!string.IsNullOrEmpty(input.Website))
        {
            logger.LogInformation("Alta en la lista de espera con el campo trampa lleno: no se guardó");
            return RedirectToAction(nameof(Done));
        }

        if (!ModelState.IsValid)
        {
            return View(nameof(Index), input);
        }

        await signup.JoinAsync(
            new WaitlistSignupInput(
                input.Email!, input.Name!, input.BusinessType, input.ReferralCode,
                LegalDocuments.CurrentPrivacyNoticeVersion),
            cancellationToken);
        return RedirectToAction(nameof(Done));
    }

    [HttpGet("listo")]
    public IActionResult Done() => View();

    /// <summary>Con el registro abierto, a Register (con el código); con sesión, a su inicio.</summary>
    private async Task<IActionResult?> RedirectAwayAsync(string? referralCode)
    {
        if (registration.Value.IsOpen)
        {
            return Redirect(Url.Content("~" + RegistrationOptions.RegisterPathFor(referralCode)));
        }

        if (User.Identity?.IsAuthenticated == true)
        {
            return LocalRedirect(await PostLoginRedirect.HomeUrlAsync(userManager, await userManager.GetUserAsync(User)));
        }

        return null;
    }
}
