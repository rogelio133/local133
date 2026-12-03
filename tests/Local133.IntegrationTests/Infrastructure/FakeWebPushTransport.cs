using System.Collections.Concurrent;
using Local133.Application.Notifications.Push;
using Local133.Infrastructure.Notifications.Push;

namespace Local133.IntegrationTests.Infrastructure;

/// <summary>
/// Servicio de push simulado para <see cref="PushDelivery"/> (9.1): registra cada envío y responde
/// <see cref="Outcome"/> (o lanza <see cref="FailWith"/>).
/// </summary>
public sealed class FakeWebPushTransport : IWebPushTransport
{
    public ConcurrentQueue<(PushTarget Target, PushMessage Message)> Sent { get; } = new();

    public PushDeliveryOutcome Outcome { get; set; } = PushDeliveryOutcome.Delivered;

    public Exception? FailWith { get; set; }

    public void Reset()
    {
        Sent.Clear();
        Outcome = PushDeliveryOutcome.Delivered;
        FailWith = null;
    }

    public Task<PushDeliveryOutcome> SendAsync(PushTarget target, PushMessage message, CancellationToken cancellationToken = default)
    {
        Sent.Enqueue((target, message));
        return FailWith is { } ex ? Task.FromException<PushDeliveryOutcome>(ex) : Task.FromResult(Outcome);
    }
}
