using Local133.Domain.Notifications;

namespace Local133.Application.Notifications;

/// <summary>Preferencias de notificaciones de un usuario (9.2, «Notificaciones»). Cada usuario solo toca las suyas.</summary>
public interface INotificationPreferencesStore
{
    /// <summary>Las del usuario; sin fila, <see cref="NotificationPreferences.Defaults"/> (sin guardarla).</summary>
    Task<NotificationPreferences> GetAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Alta o cambio (una fila por usuario).</summary>
    Task SaveAsync(
        string userId, bool payments, bool paymentsBySellers, bool hideAmounts, CancellationToken cancellationToken = default);
}
