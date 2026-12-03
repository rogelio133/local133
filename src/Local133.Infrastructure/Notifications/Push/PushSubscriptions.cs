using FluentValidation;
using Local133.Application.Notifications.Push;
using Local133.Domain.Notifications.Push;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.Notifications.Push;

/// <inheritdoc cref="IPushSubscriptions"/>
internal sealed class PushSubscriptions(
    AppDbContext db,
    IValidator<SavePushSubscriptionCommand> validator,
    TimeProvider clock,
    ILogger<PushSubscriptions> logger) : IPushSubscriptions
{
    public async Task<string> SaveAsync(
        string userId, Guid sessionId, SavePushSubscriptionCommand command, string? userAgent,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        await validator.ValidateAndThrowAsync(command, cancellationToken);

        var endpoint = command.Endpoint!;
        var p256dh = SavePushSubscriptionCommandValidator.NormalizeKey(command.P256dh);
        var auth = SavePushSubscriptionCommandValidator.NormalizeKey(command.Auth);
        var label = PushDeviceLabel.FromUserAgent(userAgent);
        var now = clock.GetUtcNow();

        var existing = await db.PushSubscriptions.SingleOrDefaultAsync(p => p.Endpoint == endpoint, cancellationToken);
        if (existing is null)
        {
            db.PushSubscriptions.Add(PushSubscription.Create(userId, sessionId, endpoint, p256dh, auth, label, now));
        }
        else
        {
            existing.Reassign(userId, sessionId, p256dh, auth, label, now);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (existing is null)
        {
            // Dos altas del mismo navegador a la vez (dos pestañas): la otra ganó el índice único; se reasigna.
            db.ChangeTracker.Clear();
            var winner = await db.PushSubscriptions.SingleAsync(p => p.Endpoint == endpoint, cancellationToken);
            winner.Reassign(userId, sessionId, p256dh, auth, label, now);
            await db.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Usuario {UserId} suscribió un dispositivo a push ({PushHost})", userId, PushLog.HostOf(endpoint));
        return PushDeviceLabel.Truncate(label);
    }

    public async Task DeleteAsync(string userId, string? endpoint, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(endpoint))
        {
            return;
        }

        var deleted = await db.PushSubscriptions
            .Where(p => p.UserId == userId && p.Endpoint == endpoint)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted > 0)
        {
            logger.LogInformation("Usuario {UserId} quitó un dispositivo de push ({PushHost})", userId, PushLog.HostOf(endpoint));
        }
    }

    public Task<bool> IsCurrentAsync(string userId, Guid sessionId, string? endpoint, CancellationToken cancellationToken = default) =>
        string.IsNullOrEmpty(endpoint)
            ? Task.FromResult(false)
            : db.PushSubscriptions.AnyAsync(
                p => p.UserId == userId && p.SessionId == sessionId && p.Endpoint == endpoint, cancellationToken);

    public Task<string?> CurrentDeviceLabelAsync(string userId, Guid sessionId, CancellationToken cancellationToken = default) =>
        db.PushSubscriptions.AsNoTracking()
            .Where(p => p.UserId == userId && p.SessionId == sessionId)
            .OrderByDescending(p => p.Id)
            .Select(p => (string?)p.DeviceLabel)
            .FirstOrDefaultAsync(cancellationToken);
}

/// <summary>Del endpoint solo va al log el host del servicio (fcm.googleapis.com…): la URL completa identifica al dispositivo.</summary>
internal static class PushLog
{
    public static string HostOf(string? endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ? uri.Host : "desconocido";
}
