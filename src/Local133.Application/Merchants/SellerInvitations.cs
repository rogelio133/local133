namespace Local133.Application.Merchants;

/// <summary>Dueño que actúa (queda en <c>AuditLogs</c> y como <c>CreatedByUserId</c> de la invitación).</summary>
public sealed record OwnerActor(string UserId, string Email);

/// <summary>
/// Resultado de una acción del dueño sobre sus vendedores adicionales: invitaciones (8.3) y miembros (8.4).
/// </summary>
public abstract record SellerActionResult
{
    private SellerActionResult()
    {
    }

    /// <summary>
    /// Hecho. <paramref name="Link"/> es la liga en claro (para «Copiar liga», P3): solo al invitar o reenviar, y solo
    /// se muestra esa vez (en la base queda el hash). Nula si no aplica.
    /// </summary>
    public sealed record Done(string Message, string? Link = null) : SellerActionResult;

    /// <summary>No se hizo (o se hizo a medias: el correo no salió); el mensaje es para el dueño.</summary>
    public sealed record Rejected(string Message, string? Link = null) : SellerActionResult;

    /// <summary>No existe o es de otro negocio.</summary>
    public sealed record NotFound : SellerActionResult;
}

/// <summary>
/// Invitaciones del dueño a vendedores adicionales (8.3; pantalla «Vendedores adicionales» desde la 8.4). Cada acción
/// toma el candado del renglón del negocio, en el mismo orden que el alta (<c>AccountRegistration.CreateSellerAsync</c>),
/// y deja su registro en <c>AuditLogs</c> (nunca el token).
/// </summary>
public interface ISellerInvitationActions
{
    /// <summary>
    /// Invita (o reenvía, P1): revoca la invitación abierta del mismo correo, crea otra y la manda por correo. Rechaza si
    /// el plan no incluye vendedores adicionales, si el negocio está dado de baja, si el correo ya tiene cuenta (P4) o si
    /// activos + invitaciones pendientes llegan al límite (P5).
    /// </summary>
    /// <param name="portalBaseUrl">Base absoluta del portal para la liga <c>/equipo/invitacion/{token}</c>.</param>
    Task<SellerActionResult> InviteAsync(
        int merchantId, string email, string displayName, string portalBaseUrl, OwnerActor actor,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reenvía una invitación abierta (vigente o vencida) con su mismo correo y nombre: es <see cref="InviteAsync"/>, que
    /// revoca la anterior. Rechaza si ya se usó o se revocó.
    /// </summary>
    Task<SellerActionResult> ResendAsync(
        int merchantId, int invitationId, string portalBaseUrl, OwnerActor actor,
        CancellationToken cancellationToken = default);

    /// <summary>Revoca una invitación abierta del negocio.</summary>
    Task<SellerActionResult> RevokeAsync(
        int merchantId, int invitationId, OwnerActor actor, CancellationToken cancellationToken = default);
}

/// <summary>
/// Acciones del dueño sobre sus vendedores adicionales ya dados de alta (8.4). Mismo candado y misma auditoría que
/// <see cref="ISellerInvitationActions"/>.
/// </summary>
public interface ISellerMemberActions
{
    /// <summary>
    /// Lo desactiva (ya no entra ni cobra) y cierra su sesión actual. Se permite con cualquier plan y estatus.
    /// </summary>
    Task<SellerActionResult> DeactivateAsync(
        int merchantId, int memberId, OwnerActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lo reactiva. Rechaza sin el plan, con el negocio dado de baja o si activos + invitaciones pendientes ya llegan al
    /// límite (P5 y P7).
    /// </summary>
    Task<SellerActionResult> ReactivateAsync(
        int merchantId, int memberId, OwnerActor actor, CancellationToken cancellationToken = default);

    /// <summary>Le cambia el nombre. Rechaza con el negocio dado de baja.</summary>
    Task<SellerActionResult> RenameAsync(
        int merchantId, int memberId, string displayName, OwnerActor actor, CancellationToken cancellationToken = default);
}

/// <summary>Mensajes para el dueño de las acciones sobre vendedores adicionales (8.3 y 8.4).</summary>
public static class SellerMessages
{
    public const string PlanNotIncluded = "Tu plan no incluye vendedores adicionales. Están en Pro.";
    public const string EmailTaken = "{0} ya tiene una cuenta en Local133. Usa otro correo.";
    public const string LimitReached = "Ya tienes el máximo de {0} vendedores adicionales (contando las invitaciones pendientes).";
    public const string MerchantDisabled = "Tu cuenta está dada de baja: no puedes invitar ni reactivar vendedores adicionales.";
    public const string InvitationNotOpen = "Esa invitación ya se usó o ya estaba revocada. Recarga la página.";
    public const string AlreadyInactive = "Ese vendedor adicional ya estaba desactivado.";
    public const string AlreadyActive = "Ese vendedor adicional ya estaba activo.";
    public const string RenameDisabled = "Tu cuenta está dada de baja: no puedes cambiar nombres.";
    public const string InvalidName = "Escribe el nombre solo con letras y espacios.";
}
