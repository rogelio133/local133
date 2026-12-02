using Local133.Domain.Merchants;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Infrastructure.Merchants;

/// <summary>Datos del negocio que se leen con su renglón bloqueado.</summary>
public sealed record LockedMerchant(int Id, string UserId, string? BusinessName, string? OwnerName, MerchantStatus Status)
{
    /// <summary>Dado de baja: sus vendedores adicionales quedan de solo lectura (no invita, reenvía, reactiva ni renombra).</summary>
    public bool IsDisabled => Status == MerchantStatus.Disabled;
}

/// <summary>
/// Candado del renglón de <c>Merchants</c> (8.3) hasta el fin de la transacción en curso. Lo toman las invitaciones de
/// vendedores adicionales, las acciones sobre ellos (8.4) y el alta (<c>AccountRegistration.CreateSellerAsync</c>)
/// antes de contar contra el límite, para que dos operaciones a la vez no lo rebasen.
/// </summary>
public static class MerchantRowLock
{
    /// <summary>Bloquea el renglón y regresa sus datos; <c>null</c> si el negocio no existe. Requiere una transacción.</summary>
    public static async Task<LockedMerchant?> LockAsync(AppDbContext db, int merchantId, CancellationToken cancellationToken = default)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM [Merchants] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {merchantId}", cancellationToken);
        return await db.Merchants.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.Id == merchantId)
            .Select(m => new LockedMerchant(m.Id, m.UserId, m.BusinessName, m.OwnerName, m.Status))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
