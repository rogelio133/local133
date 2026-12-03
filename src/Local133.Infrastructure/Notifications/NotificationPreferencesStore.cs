using Local133.Application.Notifications;
using Local133.Domain.Notifications;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Infrastructure.Notifications;

/// <inheritdoc cref="INotificationPreferencesStore"/>
internal sealed class NotificationPreferencesStore(AppDbContext db, TimeProvider clock) : INotificationPreferencesStore
{
    public async Task<NotificationPreferences> GetAsync(string userId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return await db.NotificationPreferences.AsNoTracking()
                   .SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken)
               ?? NotificationPreferences.Defaults(userId);
    }

    public async Task SaveAsync(
        string userId, bool payments, bool paymentsBySellers, bool hideAmounts, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var now = clock.GetUtcNow();
        var existing = await db.NotificationPreferences.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        if (existing is null)
        {
            var created = NotificationPreferences.Defaults(userId);
            created.Update(payments, paymentsBySellers, hideAmounts, now);
            db.NotificationPreferences.Add(created);
        }
        else
        {
            existing.Update(payments, paymentsBySellers, hideAmounts, now);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (existing is null)
        {
            // Dos guardados a la vez (dos pestañas): la otra creó la fila; se actualiza esa.
            db.ChangeTracker.Clear();
            var winner = await db.NotificationPreferences.SingleAsync(p => p.UserId == userId, cancellationToken);
            winner.Update(payments, paymentsBySellers, hideAmounts, now);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
