using Local133.Domain.Common;

namespace Local133.Domain.Notifications;

/// <summary>
/// Qué notificaciones push quiere recibir un usuario (9.2). Una fila por usuario (dueño, vendedor adicional o admin);
/// sin fila valen los de <see cref="Defaults"/>. Como <c>PushSubscription</c>, pertenece al usuario y no al negocio: sin
/// filtro de tenant, siempre por <see cref="UserId"/>. Las subfases siguientes agregan sus interruptores (equipo,
/// corte del día, novedades, operación del admin). Cuenta y plan, la sesión en otro dispositivo y las alertas críticas
/// del admin no se pueden apagar.
/// </summary>
public class NotificationPreferences : Entity
{
    /// <summary><c>AspNetUsers.Id</c>. Único.</summary>
    public string UserId { get; private set; } = string.Empty;

    /// <summary>«Cobros» (M1): las ventas que cobró el propio usuario.</summary>
    public bool Payments { get; private set; } = true;

    /// <summary>«Cobros de tus vendedores adicionales» (M1, D3): solo cuenta para el dueño.</summary>
    public bool PaymentsBySellers { get; private set; } = true;

    /// <summary>«Ocultar montos» (P2): «Recibiste un pago» en lugar de «Recibiste $150.00».</summary>
    public bool HideAmounts { get; private set; }

    /// <summary>«Resúmenes y premios» (M13, M14, 9.4): resumen del mes, premios de referidos y días regalados. Solo el dueño.</summary>
    public bool SummariesAndRewards { get; private set; } = true;

    /// <summary>
    /// «Avisos de operación» (A7–A12, 9.6): push de las alertas de operación del admin. Solo el admin. Las críticas
    /// (A1–A5) no se pueden apagar, y las alertas siguen quedando en <c>/admin/alertas</c>.
    /// </summary>
    public bool AdminOperations { get; private set; } = true;

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Los valores de quien nunca ha guardado sus preferencias (no se guarda).</summary>
    public static NotificationPreferences Defaults(string userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return new NotificationPreferences { UserId = userId };
    }

    public void Update(
        bool payments, bool paymentsBySellers, bool hideAmounts, bool summariesAndRewards, bool adminOperations, DateTimeOffset now)
    {
        Payments = payments;
        PaymentsBySellers = paymentsBySellers;
        HideAmounts = hideAmounts;
        SummariesAndRewards = summariesAndRewards;
        AdminOperations = adminOperations;
        UpdatedAt = now;
    }
}
