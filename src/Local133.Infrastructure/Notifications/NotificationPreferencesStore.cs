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
        string userId, NotificationPreferenceChoices choices, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(choices);
        var now = clock.GetUtcNow();
        var existing = await db.NotificationPreferences.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        if (existing is null)
        {
            var created = NotificationPreferences.Defaults(userId);
            Apply(created, choices, now);
            db.NotificationPreferences.Add(created);
        }
        else
        {
            Apply(existing, choices, now);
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
            Apply(winner, choices, now);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static void Apply(NotificationPreferences preferences, NotificationPreferenceChoices choices, DateTimeOffset now) =>
        preferences.Update(
            choices.Payments, choices.PaymentsBySellers, choices.HideAmounts, choices.SummariesAndRewards, choices.AdminOperations, now);
}
