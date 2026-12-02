using Local133.Domain.Common;

namespace Local133.Domain.Audit;

/// <summary>Qué hizo el admin (6.2) o, con los vendedores adicionales (8.3), el dueño del negocio.</summary>
public enum AuditAction
{
    /// <summary>Cambió los parámetros globales (<c>SystemSettings</c>).</summary>
    SettingsUpdated,

    /// <summary>Regaló días de Pro a un vendedor.</summary>
    ProDaysGranted,

    /// <summary>Abonó a mano un cargo de la suscripción.</summary>
    ChargeCreditedManually,

    /// <summary>Anuló el premio de un referido (los días que no se habían usado).</summary>
    ReferralRewardRevoked,

    /// <summary>Dio los premios de referidos que se quedaron pendientes.</summary>
    PendingReferralRewardsGranted,

    /// <summary>Reprocesó un webhook guardado en la bitácora (6.4).</summary>
    WebhookReprocessed,

    /// <summary>La migración del cambio de planes (2026-12) le dio días de Básico de transición (actor «sistema»).</summary>
    PlanTransition,

    /// <summary>
    /// Cambio de planes 2026-12 (global, actor «sistema»): lo inserta la migración <c>PlanChangeAnnouncement</c> al
    /// publicarse, y su hora es el corte del anuncio a los vendedores (5.16).
    /// </summary>
    PlanChange,

    /// <summary>Invitó a una persona de la lista de espera (o a alguien nuevo) a crear su cuenta (7.1).</summary>
    WaitlistInvited,

    /// <summary>Reenvió la invitación: revocó la vigente y mandó otra.</summary>
    WaitlistInvitationResent,

    /// <summary>Revocó la invitación vigente; la persona vuelve a la fila.</summary>
    WaitlistInvitationRevoked,

    /// <summary>Descartó a una persona de la lista de espera.</summary>
    WaitlistDiscarded,

    /// <summary>El dueño invitó a un vendedor adicional (8.3).</summary>
    SellerInvited,

    /// <summary>El dueño reenvió la invitación de un vendedor adicional: revocó la abierta y mandó otra.</summary>
    SellerInvitationResent,

    /// <summary>El dueño revocó la invitación de un vendedor adicional.</summary>
    SellerInvitationRevoked,

    /// <summary>El dueño desactivó a un vendedor adicional (8.4): ya no entra ni cobra.</summary>
    SellerDeactivated,

    /// <summary>El dueño reactivó a un vendedor adicional.</summary>
    SellerReactivated,

    /// <summary>El dueño le cambió el nombre a un vendedor adicional.</summary>
    SellerRenamed,

    /// <summary>
    /// Un vendedor adicional aceptó su invitación y creó su cuenta (8.6). Quien actúa es él mismo, no el dueño.
    /// </summary>
    SellerJoined,
}

/// <summary>
/// Bitácora de cambios del admin: precios, parámetros, acciones sobre el plan de un vendedor y reprocesos de webhooks. No pertenece a un
/// vendedor (sin filtro multi-tenant): solo la ve el admin. Se guarda en la misma transacción que el cambio.
/// </summary>
public class AuditLog : Entity
{
    public const int ActorUserIdMaxLength = 450;
    public const int ActorEmailMaxLength = 256;
    public const int SummaryMaxLength = 500;
    public const int NoteMaxLength = 500;

    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>Usuario de Identity del admin.</summary>
    public string ActorUserId { get; set; } = string.Empty;

    /// <summary>Correo del admin al momento del cambio.</summary>
    public string ActorEmail { get; set; } = string.Empty;

    public AuditAction Action { get; set; }

    /// <summary>Vendedor afectado; <c>null</c> en los cambios globales.</summary>
    public int? MerchantId { get; set; }

    /// <summary>Texto legible: «Regaló 10 días de Pro (hasta el 12 dic 2026)».</summary>
    public string Summary { get; set; } = string.Empty;

    /// <summary>Motivo que escribió el admin.</summary>
    public string? Note { get; set; }

    /// <summary>JSON con el detalle (cambios antes/después, fechas, ids).</summary>
    public string? Details { get; set; }

    /// <summary>Webhook reprocesado (<see cref="AuditAction.WebhookReprocessed"/>); <c>null</c> en lo demás.</summary>
    public int? WebhookEventId { get; set; }

    public static AuditLog Create(
        string actorUserId, string actorEmail, AuditAction action, int? merchantId, string summary, string? note,
        string? details, DateTimeOffset now, int? webhookEventId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote is { Length: > NoteMaxLength })
        {
            throw new ArgumentException($"El motivo admite hasta {NoteMaxLength} caracteres.", nameof(note));
        }

        return new AuditLog
        {
            OccurredAt = now,
            ActorUserId = Truncate(actorUserId.Trim(), ActorUserIdMaxLength),
            ActorEmail = Truncate(actorEmail?.Trim() ?? string.Empty, ActorEmailMaxLength),
            Action = action,
            MerchantId = merchantId,
            Summary = Truncate(summary.Trim(), SummaryMaxLength),
            Note = trimmedNote,
            Details = details,
            WebhookEventId = webhookEventId,
        };
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];
}
