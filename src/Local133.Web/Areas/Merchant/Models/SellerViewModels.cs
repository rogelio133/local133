using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Local133.Domain.Merchants;
using Local133.Domain.Waitlist;
using Local133.Web.Identity;
using Local133.Web.Models;

namespace Local133.Web.Areas.Merchant.Models;

/// <summary>Rutas de «Vendedores adicionales» (8.4).</summary>
public static class SellerUrls
{
    public const string List = "/app/vendedores";

    public static string Resend(int invitationId) => $"{List}/invitaciones/{Id(invitationId)}/reenviar";

    public static string Revoke(int invitationId) => $"{List}/invitaciones/{Id(invitationId)}/revocar";

    public static string Deactivate(int memberId) => $"{List}/{Id(memberId)}/desactivar";

    public static string Reactivate(int memberId) => $"{List}/{Id(memberId)}/reactivar";

    public static string Rename(int memberId) => $"{List}/{Id(memberId)}/renombrar";

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Formulario «Invitar»: nombre y correo de la persona (P2: solo ese correo puede aceptar).</summary>
public sealed class SellerInviteInput
{
    [Required(ErrorMessage = "Escribe su nombre.")]
    [StringLength(PersonName.MaxLength, ErrorMessage = "El nombre puede tener hasta {1} caracteres.")]
    [RegularExpression(PersonName.Pattern, ErrorMessage = OwnerNameMessages.Invalid)]
    [Display(Name = "Nombre")]
    public string? Name { get; set; }

    [Required(ErrorMessage = "Escribe su correo.")]
    [EmailAddress(ErrorMessage = "El correo no es válido.")]
    [StringLength(WaitlistEmail.MaxLength, ErrorMessage = "El correo puede tener hasta {1} caracteres.")]
    [Display(Name = "Correo")]
    public string? Email { get; set; }
}

/// <summary>Modal «Cambiar nombre».</summary>
public sealed class SellerRenameInput
{
    [Required(ErrorMessage = "Escribe su nombre.")]
    [StringLength(PersonName.MaxLength, ErrorMessage = "El nombre puede tener hasta {1} caracteres.")]
    [RegularExpression(PersonName.Pattern, ErrorMessage = OwnerNameMessages.Invalid)]
    [Display(Name = "Nombre")]
    public string? Name { get; set; }
}

/// <summary>Un vendedor adicional dado de alta.</summary>
public sealed record SellerMemberRow(int Id, string Name, string Email, bool IsActive, string StatusText)
{
    public string BadgeText => IsActive ? "Activo" : "Desactivado";

    public string BadgeClass => IsActive ? "text-bg-success" : "text-bg-secondary";
}

/// <summary>Una invitación abierta (sin usar ni revocar): vigente o vencida.</summary>
public sealed record SellerInvitationRow(int Id, string Name, string Email, bool IsExpired, string StatusText)
{
    public string BadgeText => IsExpired ? "Vencida" : "Pendiente";

    public string BadgeClass => IsExpired ? "text-bg-warning" : "text-bg-info";
}

/// <summary>
/// La liga de la invitación recién creada (P3): solo se muestra justo después de invitar o reenviar, porque en la base
/// queda el hash. Va por TempData (cifrado) del POST al GET.
/// </summary>
public sealed record SellerSharedLink(
    string Name, string Url, string Message, string WhatsAppUrl, string WhatsAppAppUrl, string WhatsAppWebUrl)
{
    public static SellerSharedLink Create(string name, string businessLabel, string url)
    {
        var message = $"Hola {name}, te invité a cobrar con Local133 en {businessLabel}. Crea tu cuenta con esta liga (vence en 7 días):\n{url}";
        return new SellerSharedLink(
            name, url, message,
            ReceiptLinks.WhatsAppUrl(message), ReceiptLinks.WhatsAppAppUrl(message), ReceiptLinks.WhatsAppWebUrl(message));
    }
}

/// <summary>Pantalla «Vendedores adicionales» (/app/vendedores, 8.4).</summary>
public sealed class SellersViewModel
{
    public IReadOnlyList<SellerMemberRow> Members { get; init; } = [];

    public IReadOnlyList<SellerInvitationRow> Invitations { get; init; } = [];

    /// <summary>Activos + invitaciones pendientes vigentes (P5).</summary>
    public int Used { get; init; }

    /// <summary><c>SystemSettings.MaxAdditionalSellers</c> si el plan los incluye; 0 si no.</summary>
    public int Max { get; init; }

    /// <summary>El plan incluye vendedores adicionales (Prueba, Pro u onboarding).</summary>
    public bool PlanAllows { get; init; }

    /// <summary>Negocio dado de baja: solo lectura (desactivar y revocar sí).</summary>
    public bool IsDisabled { get; init; }

    /// <summary>Aviso «Disponible con Pro» (Básico o vencido); nulo si el plan los incluye.</summary>
    public ProRequiredViewModel? ProRequired { get; init; }

    /// <summary>Modal «Invitar»: solo da nombres y validación a los campos (siempre vacíos).</summary>
    public SellerInviteInput Input { get; } = new();

    public SellerRenameInput Rename { get; } = new();

    public SellerSharedLink? SharedLink { get; init; }

    /// <summary>Invitar, reenviar y reactivar: con el plan, sin baja y dentro del límite (P5 y P7).</summary>
    public bool CanAdd => PlanAllows && !IsDisabled && Used < Max;

    /// <summary>Con el plan y sin baja, pero en el límite (o arriba, si se bajó el parámetro: P7).</summary>
    public bool IsAtLimit => PlanAllows && !IsDisabled && Used >= Max;

    /// <summary>
    /// Reenviar: una pendiente vigente libera su lugar al revocarse y la nueva lo vuelve a ocupar; una vencida necesita
    /// uno libre. Con el parámetro bajado (P7) puede no alcanzar.
    /// </summary>
    public bool CanResend(SellerInvitationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return PlanAllows && !IsDisabled && Used - (row.IsExpired ? 0 : 1) < Max;
    }

    /// <summary>Renombrar: cualquier plan, salvo dado de baja.</summary>
    public bool CanRename => !IsDisabled;

    public string CounterText => $"{Used.ToString(CultureInfo.InvariantCulture)} de {Max.ToString(CultureInfo.InvariantCulture)}";

    public bool IsEmpty => Members.Count == 0 && Invitations.Count == 0;
}
