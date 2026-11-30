using System.ComponentModel.DataAnnotations;
using Local133.Domain.Merchants;
using Local133.Domain.Waitlist;
using Local133.Web.Identity;
using Code = Local133.Domain.Merchants.ReferralCode;

namespace Local133.Web.Models;

/// <summary>Formulario público de la lista de espera (7.1).</summary>
public sealed class WaitlistFormInput
{
    public const string PrivacyNotAcceptedMessage = "Debes aceptar el Aviso de privacidad.";

    [Required(ErrorMessage = OwnerNameMessages.Required)]
    [StringLength(PersonName.MaxLength, ErrorMessage = OwnerNameMessages.TooLong)]
    [RegularExpression(PersonName.Pattern, ErrorMessage = OwnerNameMessages.Invalid)]
    [Display(Name = "Tu nombre")]
    public string? Name { get; set; }

    [Required(ErrorMessage = "Escribe tu correo.")]
    [EmailAddress(ErrorMessage = "El correo no es válido.")]
    [StringLength(WaitlistEmail.MaxLength, ErrorMessage = "El correo puede tener hasta {1} caracteres.")]
    [Display(Name = "Correo")]
    public string? Email { get; set; }

    [StringLength(WaitlistEntry.BusinessTypeMaxLength, ErrorMessage = "El giro puede tener hasta {1} caracteres.")]
    [Display(Name = "¿Qué vendes? (opcional)")]
    public string? BusinessType { get; set; }

    /// <summary>Código de quien lo recomendó, oculto (de <c>?codigo=</c> o de la cookie de <c>/r/{código}</c>).</summary>
    [StringLength(Code.InputMaxLength)]
    public string? ReferralCode { get; set; }

    [Required(ErrorMessage = PrivacyNotAcceptedMessage)]
    [MustBeTrue(ErrorMessage = PrivacyNotAcceptedMessage)]
    [Display(Name = "Acepto el Aviso de privacidad")]
    public bool AcceptPrivacy { get; set; }

    /// <summary>Campo trampa contra bots: oculto con CSS; si llega con valor, no se guarda nada.</summary>
    public string? Website { get; set; }
}
