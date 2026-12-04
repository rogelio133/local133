using Local133.Application.Subscriptions;

namespace Local133.Application.Admin.Alerts;

/// <summary>
/// Avisos de operación del admin que nacen de un evento (9.6): pago de la suscripción (A7), lista de espera y vendedor
/// nuevo (A8). Buscan los nombres, arman el texto (<see cref="AdminAlertMessages"/>) y los levantan con
/// <see cref="IAdminAlerts"/>. Son informativas: solo push, y nacen cerradas. <b>Nunca lanzan</b>: se llaman después del
/// commit del webhook, del registro o del formulario público, y una alerta que no sale no puede tumbarlos.
/// </summary>
public interface IAdminOperationAlerts
{
    /// <summary>A7. Solo para pagos que llegaron por webhook o conciliación (el abono manual del admin no avisa).</summary>
    Task SubscriptionPaidAsync(SubscriptionPaymentCredited payment, CancellationToken cancellationToken = default);

    /// <summary>A8: alguien se anotó en la lista de espera.</summary>
    Task WaitlistJoinedAsync(int waitlistEntryId, CancellationToken cancellationToken = default);

    /// <summary>A8: se registró un vendedor (dueño). El alta de un vendedor adicional no avisa.</summary>
    Task MerchantSignedUpAsync(int merchantId, CancellationToken cancellationToken = default);
}
