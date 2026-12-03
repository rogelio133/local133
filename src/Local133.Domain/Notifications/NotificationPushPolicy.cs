namespace Local133.Domain.Notifications;

/// <summary>Si un aviso en el sitio también sale por push al dueño (9.4) y con qué interruptor.</summary>
public enum NoticePushCategory
{
    /// <summary>Solo en el sitio (y por correo si lo lleva).</summary>
    None,

    /// <summary>Cuenta bancaria y plan: siempre sale, no se puede apagar (M3–M6, M8).</summary>
    Always,

    /// <summary>«Resúmenes y premios» (M13, M14): se apaga en las preferencias.</summary>
    SummariesAndRewards,
}

/// <summary>
/// Qué avisos de <see cref="Notification"/> salen también por push al dueño (9.4, catálogo del diseño de las
/// notificaciones push). El push va solo al dueño (<c>Merchant.UserId</c>): el vendedor adicional nunca recibe avisos de
/// la cuenta, del plan ni de los premios.
/// </summary>
public static class NotificationPushPolicy
{
    public static NoticePushCategory CategoryOf(NotificationType type) => type switch
    {
        NotificationType.BankAccountActive
            or NotificationType.BankAccountError
            or NotificationType.SubscriptionPaid
            or NotificationType.SubscriptionUpcoming
            or NotificationType.TrialEnding
            or NotificationType.PlanDaysEnding
            or NotificationType.SubscriptionDueToday
            or NotificationType.SubscriptionGrace
            or NotificationType.PlanExpired
            or NotificationType.PlanExpiredFollowUp => NoticePushCategory.Always,
        NotificationType.ReferralRewardGranted
            or NotificationType.ReferralRewardPending
            or NotificationType.ReferralRewardSkipped
            or NotificationType.MonthlySummary
            or NotificationType.ProDaysGranted => NoticePushCategory.SummariesAndRewards,
        // Welcome no está en el catálogo; PlanChangeAnnouncement es M15 (novedades, 9.7).
        _ => NoticePushCategory.None,
    };

    /// <param name="preferences">Las del dueño (sin fila, <see cref="NotificationPreferences.Defaults"/>).</param>
    public static bool ShouldPush(NotificationType type, NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        return CategoryOf(type) switch
        {
            NoticePushCategory.Always => true,
            NoticePushCategory.SummariesAndRewards => preferences.SummariesAndRewards,
            _ => false,
        };
    }
}
