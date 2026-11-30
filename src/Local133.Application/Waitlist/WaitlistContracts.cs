using Local133.Application.Admin;

namespace Local133.Application.Waitlist;

/// <summary>Datos del formulario público de la lista de espera (ya validados por el sitio).</summary>
public sealed record WaitlistSignupInput(
    string Email, string Name, string? BusinessType, string? ReferralCode, string PrivacyNoticeVersion);

/// <summary>Alta en la lista de espera (7.1).</summary>
public interface IWaitlistSignup
{
    /// <summary>
    /// Anota a la persona. Si el correo ya está en la lista o ya tiene cuenta, no hace nada y no lo dice (D6): el sitio
    /// responde lo mismo en los tres casos.
    /// </summary>
    Task JoinAsync(WaitlistSignupInput input, CancellationToken cancellationToken = default);
}

/// <summary>
/// Acciones del admin sobre la lista de espera (7.1). Cada una deja su registro en <c>AuditLogs</c> (quién, qué y a qué
/// correo; nunca el token).
/// </summary>
public interface IAdminWaitlistActions
{
    /// <summary>
    /// Invita (o reenvía): revoca la invitación abierta si hay, crea otra, la manda por correo y deja la entrada
    /// <c>Invited</c>.
    /// </summary>
    /// <param name="portalBaseUrl">Base absoluta del portal para la liga <c>/invitacion/{token}</c>.</param>
    Task<AdminPlanResult> InviteAsync(int entryId, string portalBaseUrl, AdminActor actor, CancellationToken cancellationToken = default);

    /// <summary>Invita a alguien que no se anotó (D7): crea la entrada y la invitación juntas.</summary>
    Task<AdminPlanResult> InviteNewAsync(
        string email, string name, string portalBaseUrl, AdminActor actor, CancellationToken cancellationToken = default);

    /// <summary>Revoca la invitación abierta; la entrada vuelve a <c>Pending</c>.</summary>
    Task<AdminPlanResult> RevokeAsync(int entryId, AdminActor actor, CancellationToken cancellationToken = default);

    /// <summary>Descarta la entrada (y revoca su invitación abierta, si hay).</summary>
    Task<AdminPlanResult> DiscardAsync(int entryId, AdminActor actor, CancellationToken cancellationToken = default);
}
