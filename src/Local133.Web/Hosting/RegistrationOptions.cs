using Local133.Domain.Merchants;

namespace Local133.Web.Hosting;

/// <summary>Quién puede crear cuenta (7.1).</summary>
public enum RegistrationMode
{
    /// <summary>Solo con una invitación del admin; sin ella, todo lleva a la lista de espera.</summary>
    InviteOnly,

    /// <summary>Registro abierto (como antes de la 7.1); la lista de espera redirige a Register.</summary>
    Open,
}

/// <summary>
/// Sección <c>Registration</c> del portal. Es la que manda: la portada (<c>Landing:SignUpMode</c>) solo cambia el texto
/// y el destino de sus botones. Falla cerrado: sin configuración, <see cref="RegistrationMode.InviteOnly"/>.
/// </summary>
public sealed class RegistrationOptions
{
    public const string SectionName = "Registration";

    public const string WaitlistPath = "/lista-de-espera";

    public const string RegisterPath = "/Identity/Account/Register";

    public RegistrationMode Mode { get; set; } = RegistrationMode.InviteOnly;

    public bool IsOpen => Mode == RegistrationMode.Open;

    /// <summary><c>/lista-de-espera</c> con <c>?codigo=</c> si el código tiene la forma válida.</summary>
    public static string WaitlistPathFor(string? referralCode) => WithCode(WaitlistPath, referralCode);

    /// <summary>Register con <c>?codigo=</c> si el código tiene la forma válida.</summary>
    public static string RegisterPathFor(string? referralCode) => WithCode(RegisterPath, referralCode);

    private static string WithCode(string path, string? referralCode)
    {
        var code = ReferralCode.Normalize(referralCode);
        return ReferralCode.IsValid(code) ? path + "?codigo=" + code : path;
    }
}
