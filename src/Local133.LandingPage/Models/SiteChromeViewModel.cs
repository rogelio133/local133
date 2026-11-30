using Local133.LandingPage.Controllers;
using Local133.LandingPage.Hosting;

namespace Local133.LandingPage.Models;

/// <summary>Encabezado y pie de la portada (<c>Views/Shared/_Header</c> y <c>_Footer</c>), también en las páginas legales.</summary>
/// <param name="SignUpUrl">
/// Destino del botón de registro del encabezado: la lista de espera del portal (7.1) o, con el registro abierto, el
/// portal o su liga <c>/r/{código}</c> (ver <see cref="HomeController.SignUpUrl"/>).
/// </param>
/// <param name="LoginUrl">«Iniciar sesión» en el portal; nunca lleva el código.</param>
/// <param name="HomeUrl">
/// Prefijo de las anclas de las secciones: <c>""</c> en la portada (<c>#precios</c>) y <c>"/"</c> en las demás páginas
/// (<c>/#precios</c>).
/// </param>
/// <param name="IsWaitlist">Los botones de registro dicen «Unirme a la lista de espera» (<c>Landing:SignUpMode</c>).</param>
public sealed record SiteChromeViewModel(string SignUpUrl, string LoginUrl, string HomeUrl, bool IsWaitlist)
{
    /// <summary>Texto del botón de registro del encabezado y del menú del celular.</summary>
    public string SignUpText => IsWaitlist ? HomeController.WaitlistButtonText : "Prueba 15 días gratis";

    /// <summary>
    /// Texto del botón en la barra de escritorio: con la lista de espera, uno corto, porque el completo se parte en dos
    /// renglones entre 992 y ~1100 px.
    /// </summary>
    public string SignUpShortText => IsWaitlist ? HomeController.WaitlistShortButtonText : SignUpText;

    /// <summary>Liga a una sección de la portada (<paramref name="id"/> sin <c>#</c>).</summary>
    public string Section(string id) => $"{HomeUrl}#{id}";

    /// <summary>Logo: el inicio de la portada, o la portada desde otra página.</summary>
    public string BrandUrl => HomeUrl.Length == 0 ? "#inicio" : HomeUrl;

    public static SiteChromeViewModel For(string appUrl, string signUpUrl, string homeUrl, LandingSignUpMode mode) =>
        new(signUpUrl, HomeController.PortalUrl(appUrl, HomeController.LoginPath), homeUrl, mode == LandingSignUpMode.Waitlist);
}
