namespace Local133.LandingPage.Hosting;

/// <summary>Qué hacen los botones de registro de la portada (7.1).</summary>
public enum LandingSignUpMode
{
    /// <summary>«Unirme a la lista de espera» ⇒ <c>{AppUrl}/lista-de-espera</c>.</summary>
    Waitlist,

    /// <summary>Registro abierto: «Prueba 15 días gratis» ⇒ <c>{AppUrl}</c> o <c>{AppUrl}/r/{código}</c>.</summary>
    Open,
}

/// <summary>Portada (sección <c>Landing</c>). No son secretos.</summary>
public sealed class LandingOptions
{
    public const string SectionName = "Landing";

    public const string DefaultAppUrl = "https://app.local133.com.mx";

    /// <summary>
    /// El portal: destino del botón «Empieza a cobrar» y de la API pública del recibo y del catálogo (2026-11-27). En
    /// desarrollo apunta a Local133.Web local.
    /// </summary>
    public string AppUrl { get; set; } = DefaultAppUrl;

    /// <summary>
    /// Texto y destino de los botones de registro (7.1). Solo eso: quien decide si se puede crear cuenta es el portal
    /// (<c>Registration:Mode</c>), que redirige a la pantalla correcta si los dos quedan distintos.
    /// </summary>
    public LandingSignUpMode SignUpMode { get; set; } = LandingSignUpMode.Waitlist;
}
