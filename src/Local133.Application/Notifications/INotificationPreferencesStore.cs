using Local133.Domain.Notifications;

namespace Local133.Application.Notifications;

/// <summary>Preferencias de notificaciones de un usuario (9.2, «Notificaciones»). Cada usuario solo toca las suyas.</summary>
public interface INotificationPreferencesStore
{
    /// <summary>Las del usuario; sin fila, <see cref="NotificationPreferences.Defaults"/> (sin guardarla).</summary>
    Task<NotificationPreferences> GetAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Alta o cambio (una fila por usuario).</summary>
    Task SaveAsync(string userId, NotificationPreferenceChoices choices, CancellationToken cancellationToken = default);
}

/// <summary>Los interruptores de «Qué te avisamos» (9.2 y 9.4).</summary>
public sealed record NotificationPreferenceChoices(
    bool Payments, bool PaymentsBySellers, bool HideAmounts, bool SummariesAndRewards)
{
    public static NotificationPreferenceChoices From(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        return new(preferences.Payments, preferences.PaymentsBySellers, preferences.HideAmounts, preferences.SummariesAndRewards);
    }
}
