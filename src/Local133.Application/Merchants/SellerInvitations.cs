namespace Local133.Application.Merchants;

/// <summary>Dueño que invita (queda en <c>AuditLogs</c> y como <c>CreatedByUserId</c> de la invitación).</summary>
public sealed record OwnerActor(string UserId, string Email);

/// <summary>Resultado de una acción sobre las invitaciones de vendedores adicionales.</summary>
public abstract record SellerInvitationResult
{
    private SellerInvitationResult()
    {
    }

    /// <summary>Hecho. <paramref name="Link"/> es la liga en claro (para «Copiar liga», P3); nula si no aplica.</summary>
    public sealed record Done(string Message, string? Link = null) : SellerInvitationResult;

    /// <summary>No se hizo (o se hizo a medias: el correo no salió); el mensaje es para el dueño.</summary>
    public sealed record Rejected(string Message, string? Link = null) : SellerInvitationResult;

    public sealed record NotFound : SellerInvitationResult;
}

/// <summary>
/// Invitaciones del dueño a vendedores adicionales (8.3; la pantalla llega en la 8.4). Cada acción toma el candado del
/// renglón del negocio, en el mismo orden que el alta (<c>AccountRegistration.CreateSellerAsync</c>), y deja su registro
/// en <c>AuditLogs</c> (nunca el token).
/// </summary>
public interface ISellerInvitationActions
{
    /// <summary>
    /// Invita (o reenvía, P1): revoca la invitación abierta del mismo correo, crea otra y la manda por correo. Rechaza si
    /// el plan no incluye vendedores adicionales, si el correo ya tiene cuenta (P4) o si activos + invitaciones abiertas
    /// llegan al límite (P5, provisional hasta la 8.4).
    /// </summary>
    /// <param name="portalBaseUrl">Base absoluta del portal para la liga <c>/equipo/invitacion/{token}</c>.</param>
    Task<SellerInvitationResult> InviteAsync(
        int merchantId, string email, string displayName, string portalBaseUrl, OwnerActor actor,
        CancellationToken cancellationToken = default);

    /// <summary>Revoca una invitación abierta del negocio.</summary>
    Task<SellerInvitationResult> RevokeAsync(
        int merchantId, int invitationId, OwnerActor actor, CancellationToken cancellationToken = default);
}
