using System.Threading.Channels;
using Local133.Application.Notifications.Push;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Local133.Infrastructure.Notifications.Push;

/// <summary>Un envío pendiente: la audiencia se resuelve en el despachador, no al encolar.</summary>
public sealed record PushJob(PushAudience Audience, PushMessage Message);

/// <summary>
/// Cola en memoria de cada instancia (9.1): quien avisa (webhook, job, petición) solo encola y sigue; el
/// <see cref="PushDispatcher"/> la vacía. Si el sitio se reinicia con mensajes en la cola, se pierden: el pago y el
/// aviso en el sitio ya están guardados.
/// </summary>
public sealed class PushQueue(IOptions<WebPushOptions> options)
{
    private readonly Channel<PushJob> _channel = Channel.CreateBounded<PushJob>(
        new BoundedChannelOptions(Math.Max(1, options.Value.QueueCapacity))
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
        });

    /// <summary>Regresa <c>false</c> si la cola está llena (el mensaje se descarta).</summary>
    public bool TryEnqueue(PushJob job) => _channel.Writer.TryWrite(job);

    public ChannelReader<PushJob> Reader => _channel.Reader;
}

/// <inheritdoc cref="IPushSender"/>
internal sealed class QueuedPushSender(
    PushQueue queue,
    IOptionsMonitor<WebPushOptions> options,
    ILogger<QueuedPushSender> logger) : IPushSender
{
    private static int _warnedNotConfigured;

    public Task EnqueueAsync(PushAudience audience, PushMessage message, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!options.CurrentValue.IsConfigured)
            {
                // Como la API key de Pey: el sitio sigue; se avisa una sola vez por proceso.
                if (Interlocked.Exchange(ref _warnedNotConfigured, 1) == 0)
                {
                    logger.LogWarning(
                        "Push sin configurar (faltan WebPush:PublicKey, WebPush:PrivateKey o WebPush:Subject): no se mandan notificaciones");
                }

                return Task.CompletedTask;
            }

            if (!queue.TryEnqueue(new PushJob(audience, message)))
            {
                logger.LogWarning("La cola de push está llena: se descartó el aviso {Tag}", message.Tag);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo encolar el aviso push {Tag}", message.Tag);
        }

        return Task.CompletedTask;
    }
}
