namespace Local133.Web.Areas.Merchant.Models;

/// <summary>«Notificaciones» (/app/notificaciones, 9.1).</summary>
/// <param name="IsAvailable">Hay llaves VAPID: sin ellas la pantalla solo dice que no están disponibles.</param>
/// <param name="DeviceLabel">
/// Dispositivo suscrito en esta sesión («Chrome en Android»), si lo hay. Con la sesión única hay a lo más uno.
/// </param>
public sealed record NotificationsViewModel(bool IsAvailable, string? DeviceLabel);
