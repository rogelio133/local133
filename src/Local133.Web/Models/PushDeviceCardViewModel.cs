namespace Local133.Web.Models;

/// <summary>Tarjeta «este dispositivo» de las notificaciones push (<c>Views/Shared/_PushDeviceCard</c>; vendedor y admin).</summary>
/// <param name="IsAvailable">Hay llaves VAPID: sin ellas solo dice que no están disponibles.</param>
/// <param name="DeviceLabel">Dispositivo suscrito en esta sesión («Chrome en Android»), si lo hay.</param>
public sealed record PushDeviceCardViewModel(bool IsAvailable, string? DeviceLabel);
