using Local133.Domain.Settings;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Infrastructure.Merchants;

/// <summary>
/// Límite de vendedores adicionales al invitar y al reactivar (P5 y P7): activos + invitaciones pendientes (sin usar,
/// sin revocar y vigentes) contra <see cref="SystemSettings.MaxAdditionalSellers"/>. Se cuenta con el renglón del
/// negocio bloqueado (<see cref="MerchantRowLock"/>). El alta (8.3) usa un tope duro solo sobre los activos.
/// </summary>
public static class SellerLimit
{
    public static Task<int> MaxAsync(AppDbContext db, CancellationToken cancellationToken = default) =>
        db.SystemSettings.AsNoTracking()
            .Where(s => s.Id == SystemSettings.SingletonId)
            .Select(s => s.MaxAdditionalSellers)
            .SingleAsync(cancellationToken);

    /// <summary>Lugares ocupados: activos + invitaciones pendientes vigentes.</summary>
    public static async Task<int> UsedAsync(
        AppDbContext db, int merchantId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var active = await db.MerchantMembers.IgnoreQueryFilters()
            .CountAsync(m => m.MerchantId == merchantId && m.IsActive, cancellationToken);
        var pending = await db.MerchantInvitations.IgnoreQueryFilters()
            .CountAsync(i => i.MerchantId == merchantId && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now,
                cancellationToken);
        return active + pending;
    }
}
