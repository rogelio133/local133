using Local133.Web.Models;

namespace Local133.Web.Areas.Admin.Models;

/// <summary>Interruptores del admin en <c>/admin/notificaciones</c> (9.6).</summary>
public sealed class AdminNotificationPreferencesInput
{
    /// <summary>«Avisos de operación» (A7–A12): push de las alertas de operación. Las críticas llegan siempre.</summary>
    public bool AdminOperations { get; set; } = true;
}

/// <summary><c>/admin/notificaciones</c>: la tarjeta del dispositivo (9.3) y «Avisos de operación» (9.6).</summary>
public sealed record AdminNotificationsViewModel(PushDeviceCardViewModel Device, AdminNotificationPreferencesInput Preferences);
