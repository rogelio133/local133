namespace Local133.Web.Areas.Merchant.Models;

/// <summary>«Notificaciones» (/app/notificaciones, 9.1, 9.2 y 9.4).</summary>
/// <param name="IsAvailable">Hay llaves VAPID: sin ellas la tarjeta del dispositivo solo dice que no están disponibles.</param>
/// <param name="DeviceLabel">
/// Dispositivo suscrito en esta sesión («Chrome en Android»), si lo hay. Con la sesión única hay a lo más uno.
/// </param>
/// <param name="Preferences">Qué avisos quiere (9.2); se guardan aunque el push esté apagado.</param>
/// <param name="ShowSellersToggle">
/// Dueño con vendedores adicionales (también desactivados): ve «Cobros de tus vendedores adicionales».
/// </param>
/// <param name="IsOwner">El dueño: ve «Resúmenes y premios» y la nota de los avisos de su cuenta y su plan (9.4).</param>
public sealed record NotificationsViewModel(
    bool IsAvailable, string? DeviceLabel, NotificationPreferencesInput Preferences, bool ShowSellersToggle, bool IsOwner);

/// <summary>Formulario «Qué te avisamos» (9.2).</summary>
public sealed class NotificationPreferencesInput
{
    /// <summary>«Cobros»: las ventas que cobró la persona.</summary>
    public bool Payments { get; set; }

    /// <summary>«Cobros de tus vendedores adicionales» (solo el dueño; para los demás se conserva lo guardado).</summary>
    public bool PaymentsBySellers { get; set; }

    /// <summary>«Ocultar montos» (P2).</summary>
    public bool HideAmounts { get; set; }

    /// <summary>«Resúmenes y premios» (9.4; solo el dueño, para los demás se conserva lo guardado).</summary>
    public bool SummariesAndRewards { get; set; }
}
