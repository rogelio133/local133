using Local133.Application.Notifications.Push;
using Local133.Domain.Notifications.Push;
using Local133.Infrastructure.Persistence;
using Local133.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.Notifications.Push;

/// <summary>
/// Manda un push a las suscripciones vigentes de la audiencia y aplica la respuesta del servicio: aceptado ⇒
/// <see cref="PushSubscription.MarkSuccess"/>; 404/410 ⇒ se borra; otra falla ⇒ se cuenta, y a la quinta seguida se
/// borra.
/// </summary>
public sealed class PushDelivery(
    AppDbContext db,
    IWebPushTransport transport,
    TimeProvider clock,
    ILogger<PushDelivery> logger)
{
    public async Task DeliverAsync(PushJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        var subscriptions = await Resolve(job.Audience).ToListAsync(cancellationToken);
        if (subscriptions.Count == 0)
        {
            logger.LogInformation("El aviso {Tag} no tiene suscripciones vigentes ({Audience}): no se manda",
                job.Message.Tag, job.Audience.GetType().Name);
        }

        foreach (var subscription in subscriptions)
        {
            var outcome = await SendAsync(subscription, job.Message, cancellationToken);
            switch (outcome)
            {
                case PushDeliveryOutcome.Delivered:
                    subscription.MarkSuccess(clock.GetUtcNow());
                    break;
                case PushDeliveryOutcome.Gone:
                    logger.LogInformation("El servicio de push ya no reconoce la suscripción {PushSubscriptionId} ({PushHost}): se borra",
                        subscription.Id, PushLog.HostOf(subscription.Endpoint));
                    db.PushSubscriptions.Remove(subscription);
                    break;
                default:
                    if (subscription.MarkFailure())
                    {
                        logger.LogWarning("La suscripción {PushSubscriptionId} ({PushHost}) falló {Failures} veces seguidas: se borra",
                            subscription.Id, PushLog.HostOf(subscription.Endpoint), subscription.FailureCount);
                        db.PushSubscriptions.Remove(subscription);
                    }

                    break;
            }
        }

        if (subscriptions.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Solo las de la sesión vigente del usuario (P1): un dispositivo sin sesión nunca recibe avisos.</summary>
    private IQueryable<PushSubscription> Resolve(PushAudience audience)
    {
        var current =
            from p in db.PushSubscriptions
            join u in db.Users on p.UserId equals u.Id
            where u.CurrentSessionId == p.SessionId
            select p;
        return audience switch
        {
            PushAudience.User user => current.Where(p => p.UserId == user.UserId),
            PushAudience.Device device => current.Where(p => p.UserId == device.UserId && p.Endpoint == device.Endpoint),
            PushAudience.Admins admins => current.Where(p =>
                db.UserRoles.Any(r => r.UserId == p.UserId && r.RoleId == IdentityRoleConfiguration.AdminRoleId)
                // Avisos de operación (9.6): sin fila de preferencias, encendidos.
                && (!admins.Operations || !db.NotificationPreferences.Any(n => n.UserId == p.UserId && !n.AdminOperations))),
            _ => throw new ArgumentOutOfRangeException(nameof(audience), audience, "Audiencia de push desconocida."),
        };
    }

    private async Task<PushDeliveryOutcome> SendAsync(
        PushSubscription subscription, PushMessage message, CancellationToken cancellationToken)
    {
        try
        {
            return await transport.SendAsync(
                new PushTarget(subscription.Endpoint, subscription.P256dh, subscription.Auth), message, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Falló el envío push a la suscripción {PushSubscriptionId} ({PushHost})",
                subscription.Id, PushLog.HostOf(subscription.Endpoint));
            return PushDeliveryOutcome.Failed;
        }
    }
}

/// <summary>Vacía la <see cref="PushQueue"/> en segundo plano, un mensaje a la vez, cada uno en su propio scope.</summary>
internal sealed class PushDispatcher(
    PushQueue queue,
    IServiceScopeFactory scopes,
    ILogger<PushDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var job in queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<PushDelivery>().DeliverAsync(job, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // Nunca tumba el despachador: el siguiente mensaje sigue saliendo.
                    logger.LogError(ex, "No se pudo despachar el aviso push {Tag}", job.Message.Tag);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // El sitio se está deteniendo.
        }
    }
}
