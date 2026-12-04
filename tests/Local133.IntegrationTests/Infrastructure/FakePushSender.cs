using System.Collections.Concurrent;
using Local133.Application.Admin.Alerts;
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

    /// <summary>
    /// <see cref="Sent"/> sin el aviso «Nuevo vendedor registrado» a los admins (A8, 9.6) que deja cada vendedor creado
    /// con <c>CreateMerchantAsync</c> en la preparación de una prueba.
    /// </summary>
    public IReadOnlyList<(PushAudience Audience, PushMessage Message)> SentWithoutSignups =>
        Sent.Where(s => !(s.Audience is PushAudience.Admins && s.Message.Title == AdminAlertMessages.MerchantSignedUpTitle)).ToList();

    public Task EnqueueAsync(PushAudience audience, PushMessage message, CancellationToken cancellationToken = default)
    {
        Sent.Enqueue((audience, message));
        return Task.CompletedTask;
    }
}
