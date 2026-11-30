using Local133.Domain.Merchants;
using Local133.LandingPage.Hosting;
using Local133.LandingPage.Models;
using Local133.Web.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Local133.LandingPage.Controllers;

/// <summary>Portada pública y página de error.</summary>
public class HomeController(IOptions<HomeHeroOptions> heroOptions, IOptions<LandingOptions> landingOptions) : Controller
{
    /// <summary>Página del portal (Local133.Web) a la que lleva «Iniciar sesión».</summary>
    public const string LoginPath = "/Identity/Account/Login";

    /// <summary>Lista de espera del portal (7.1), destino de los botones de registro en <see cref="LandingSignUpMode.Waitlist"/>.</summary>
    public const string WaitlistPath = "/lista-de-espera";

    /// <summary>Texto de todos los botones de registro con la lista de espera.</summary>
    public const string WaitlistButtonText = "Unirme a la lista de espera";

    /// <summary>El mismo, corto, para la barra de escritorio del encabezado.</summary>
    public const string WaitlistShortButtonText = "Unirme a la lista";

    /// <param name="codigo">
    /// Código de invitación (5.10: «Cobrado con Local133» del recibo y pie del catálogo público). Si tiene la forma de
    /// un código, los botones de registro lo llevan (ver <see cref="SignUpUrl"/>). «Iniciar sesión» y las ligas legales
    /// (<see cref="LegalController"/>) nunca lo llevan.
    /// </param>
    [HttpGet("")]
    public IActionResult Index(string? codigo)
    {
        var options = landingOptions.Value;
        var signUpUrl = SignUpUrl(options.AppUrl, codigo, options.SignUpMode);
        return View(new LandingViewModel(
            heroOptions.Value.GetWords(),
            signUpUrl,
            SiteChromeViewModel.For(options.AppUrl, signUpUrl, homeUrl: "", options.SignUpMode)));
    }

    /// <summary>
    /// Destino de los botones de registro. Con <see cref="LandingSignUpMode.Waitlist"/> (7.1),
    /// <c>{AppUrl}/lista-de-espera</c>, más <c>?codigo=</c> si el código tiene la forma válida. Con
    /// <see cref="LandingSignUpMode.Open"/>, el portal, o su liga <c>/r/{código}</c> (que lo guarda y lleva al registro;
    /// si no existe, el portal manda al registro sin código).
    /// </summary>
    public static string SignUpUrl(string appUrl, string? referralCode, LandingSignUpMode mode)
    {
        var code = ReferralCode.Normalize(referralCode);
        var valid = ReferralCode.IsValid(code);
        if (mode == LandingSignUpMode.Waitlist)
        {
            return PortalUrl(appUrl, WaitlistPath) + (valid ? "?codigo=" + code : string.Empty);
        }

        return valid ? PortalUrl(appUrl, ReferralCode.PathFor(code)) : appUrl;
    }

    /// <summary>Una página del portal (<paramref name="path"/> empieza con <c>/</c>).</summary>
    public static string PortalUrl(string appUrl, string path) => appUrl.TrimEnd('/') + path;

    /// <summary>Destino de <c>UseExceptionHandler("/error")</c>.</summary>
    [Route("error")]
    public IActionResult Error()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        return View();
    }
}
