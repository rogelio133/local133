namespace Local133.Web.Models;

/// <summary>
/// Liga «Crear cuenta» del portal (parcial <c>_SignUpLink</c>). Con <c>Registration:Mode=InviteOnly</c> (7.1) dice
/// «Únete a la lista de espera» y va a <c>/lista-de-espera</c>; con <c>Open</c>, <paramref name="OpenText"/> a Register.
/// </summary>
/// <param name="ShortWaitlistText">Texto corto para la barra superior (a 320 px el completo no cabe junto a «Entrar»).</param>
public sealed record SignUpLinkViewModel(
    string OpenText, string? CssClass = null, string? Id = null, string? ReturnUrl = null, bool ShortWaitlistText = false)
{
    public const string WaitlistText = "Únete a la lista de espera";
    public const string WaitlistShortText = "Lista de espera";
}
