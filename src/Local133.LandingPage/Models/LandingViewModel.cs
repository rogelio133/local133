using System.Text.Json;

namespace Local133.LandingPage.Models;

/// <param name="Words">Palabras que rotan en el hero y en el cierre (nunca vacía; el servidor pinta la primera).</param>
/// <param name="AppUrl">
/// Destino de los botones de registro: la lista de espera del portal (7.1) o, con el registro abierto, el portal o su
/// liga <c>/r/{código}</c> si llegó un código (5.10).
/// </param>
/// <param name="Chrome">Encabezado y pie (los mismos de las páginas legales).</param>
public sealed record LandingViewModel(
    IReadOnlyList<string> Words,
    string AppUrl,
    SiteChromeViewModel Chrome)
{
    /// <summary>Los botones de registro llevan a la lista de espera (<c>Landing:SignUpMode=Waitlist</c>, 7.1).</summary>
    public bool IsWaitlist => Chrome.IsWaitlist;

    /// <summary>Texto de un botón de registro: el de la lista de espera, o <paramref name="openText"/> con el registro abierto.</summary>
    public string SignUpText(string openText) => IsWaitlist ? Controllers.HomeController.WaitlistButtonText : openText;

    /// <summary>«Hecho para»: las mismas palabras en plural y con mayúscula inicial.</summary>
    public IReadOnlyList<string> MadeFor { get; } = MadeForLabels.For(Words);

    /// <summary>
    /// La palabra más larga: reserva el ancho de la palabra del cierre para que el título no se mueva al rotar.
    /// </summary>
    public string LongestWord { get; } = Words.MaxBy(word => word.Length) ?? string.Empty;

    /// <summary>JSON para <c>data-rotating-words</c>; nulo con una sola palabra (no hay nada que rotar).</summary>
    public string? RotatingWordsJson { get; } = Words.Count > 1 ? JsonSerializer.Serialize(Words) : null;
}
