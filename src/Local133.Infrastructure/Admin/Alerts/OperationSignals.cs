using Local133.Application.Admin.Alerts;
using Local133.Domain.Alerts;

namespace Local133.Infrastructure.Admin.Alerts;

/// <summary>
/// Contadores en memoria de <see cref="IOperationSignals"/> (singleton, por proceso). Solo guardan instantes: reportar
/// una señal nunca toca la base ni lanza, así que se puede llamar desde dentro del <c>HttpClient</c> de Pey.
/// </summary>
public sealed class OperationSignals(TimeProvider clock) : IOperationSignals
{
    /// <summary>Lo que guarda cada contador: más que cualquier ventana razonable de <see cref="AdminAlertOptions"/>.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromHours(2);

    private readonly Lock gate = new();
    private readonly SlidingWindowCounter peyAuthentication = new(Retention);
    private readonly SlidingWindowCounter peyUnavailable = new(Retention);
    private readonly SlidingWindowCounter invalidSignatures = new(Retention);

    public void PeyAuthenticationFailed() => Record(peyAuthentication);

    public void PeyUnavailable() => Record(peyUnavailable);

    public void WebhookSignatureRejected() => Record(invalidSignatures);

    public OperationSignalCounts CountsSince(
        DateTimeOffset now, TimeSpan peyAuthenticationWindow, TimeSpan peyUnavailableWindow, TimeSpan signatureWindow)
    {
        lock (gate)
        {
            return new OperationSignalCounts(
                peyAuthentication.CountSince(now, peyAuthenticationWindow),
                peyUnavailable.CountSince(now, peyUnavailableWindow),
                invalidSignatures.CountSince(now, signatureWindow));
        }
    }

    /// <summary>Para las pruebas: el singleton vive lo que la fábrica.</summary>
    public void Clear()
    {
        lock (gate)
        {
            peyAuthentication.Clear();
            peyUnavailable.Clear();
            invalidSignatures.Clear();
        }
    }

    private void Record(SlidingWindowCounter counter)
    {
        lock (gate)
        {
            counter.Record(clock.GetUtcNow());
        }
    }
}
