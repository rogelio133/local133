using System.ComponentModel.DataAnnotations;
using Local133.Domain.Merchants;
using Code = Local133.Domain.Merchants.ReferralCode;

namespace Local133.Web.Identity;

/// <summary>
/// Base de los formularios de alta de vendedor (Register y ExternalLogin): el nombre de la persona (4.0), el código de
/// invitación opcional (5.8) y la casilla legal. Los campos los pintan los parciales <c>_OwnerNameField</c> y
/// <c>_ReferralCodeField</c> con <c>&lt;partial for="Input" /&gt;</c>.
/// </summary>
public abstract class MerchantSignUpInput : LegalAcceptanceInput
{
    [Required(ErrorMessage = OwnerNameMessages.Required)]
    [StringLength(PersonName.MaxLength, ErrorMessage = OwnerNameMessages.TooLong)]
    [RegularExpression(PersonName.Pattern, ErrorMessage = OwnerNameMessages.Invalid)]
    [Display(Name = "Tu nombre")]
    public string? OwnerName { get; set; }

    /// <summary>Código de quien lo invitó (opcional). Se normaliza con <see cref="Code.Normalize"/>.</summary>
    [StringLength(Code.InputMaxLength, ErrorMessage = ReferralCodeMessages.Format)]
    [RegularExpression(Code.InputPattern, ErrorMessage = ReferralCodeMessages.Format)]
    [Display(Name = "Código de invitación (opcional)")]
    public string? ReferralCode { get; set; }
}

public static class OwnerNameMessages
{
    public const string Required = "Escribe tu nombre.";
    public const string TooLong = "Tu nombre puede tener hasta {1} caracteres.";
    public const string Invalid = "Escribe solo letras y espacios.";
}

public static class ReferralCodeMessages
{
    /// <summary><c>IdentityError.Code</c> del código que no existe (la página lo pone en el campo).</summary>
    public const string UnknownCodeError = "UnknownReferralCode";

    public const string Format = "El código tiene 6 letras y números.";
    public const string Unknown = "No encontramos ese código de invitación. Revísalo o deja el campo vacío.";
}

/// <summary>Errores y avisos del registro por invitación (7.1).</summary>
public static class InvitationMessages
{
    /// <summary><c>IdentityError.Code</c>: el registro está cerrado y no hay invitación.</summary>
    public const string RequiredError = "InvitationRequired";

    /// <summary><c>IdentityError.Code</c>: la invitación venció, ya se usó, se revocó o no existe.</summary>
    public const string InvalidError = "InvitationInvalid";

    /// <summary><c>IdentityError.Code</c>: el correo no es el que recibió la invitación (D3).</summary>
    public const string EmailMismatchError = "InvitationEmailMismatch";

    public const string Required = "Para crear tu cuenta necesitas una invitación. Únete a la lista de espera.";
    public const string Invalid = "Tu invitación venció o ya se usó.";
    public const string EmailMismatch = "Tu invitación es para otro correo. Crea tu cuenta con el correo al que te llegó.";

    /// <summary>TempData que Login pinta como alerta con la liga a la lista de espera.</summary>
    public const string LoginNoticeKey = "invitation-required";
}

/// <summary>Errores y avisos del alta de un vendedor adicional por invitación del dueño (8.3).</summary>
public static class SellerInvitationMessages
{
    /// <summary><c>IdentityError.Code</c>: la invitación venció, ya se usó, se revocó o no existe.</summary>
    public const string InvalidError = "SellerInvitationInvalid";

    /// <summary><c>IdentityError.Code</c>: el correo no es el de la invitación (P2).</summary>
    public const string EmailMismatchError = "SellerInvitationEmailMismatch";

    /// <summary><c>IdentityError.Code</c>: el correo ya tiene una cuenta (P4).</summary>
    public const string EmailTakenError = "SellerInvitationEmailTaken";

    /// <summary><c>IdentityError.Code</c>: el negocio ya tiene el máximo de vendedores adicionales activos.</summary>
    public const string LimitReachedError = "SellerInvitationLimitReached";

    public const string Invalid = "Tu invitación venció o ya se usó. Pídele una nueva a quien te invitó.";
    public const string EmailMismatch = "Tu invitación es para {0}. Entra con la cuenta de Google o Facebook de ese correo, o crea tu cuenta con contraseña.";
    public const string EmailTaken = "Ese correo ya tiene una cuenta en Local133. Pídele a quien te invitó que use otro correo.";
    public const string LimitReached = "El negocio ya tiene el máximo de vendedores adicionales. Pídele a quien te invitó que revise su lista.";

    /// <summary>TempData con el aviso que ExternalLogin deja para Register (correo distinto o con cuenta).</summary>
    public const string RegisterNoticeKey = "seller-invitation-notice";
}
