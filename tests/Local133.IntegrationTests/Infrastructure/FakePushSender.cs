using System.Collections.Concurrent;
using Local133.Application.Notifications.Push;

namespace Local133.IntegrationTests.Infrastructure;

/// <summary>
/// Push simulado (9.1): registra lo que se encola en lugar de mandarlo (como <see cref="FakePaymentGateway"/>). Ninguna
/// prueba del sitio llama a un servicio de push real.
/// </summary>
public sealed class FakePushSender : IPushSender
{
    public ConcurrentQueue<(PushAudience Audience, PushMessage Message)> Sent { get; } = new();

    public void Reset() => Sent.Clear();

    public Task EnqueueAsync(PushAudience audience, PushMessage message, CancellationToken cancellationToken = default)
    {
        Sent.Enqueue((audience, message));
        return Task.CompletedTask;
    }
}
