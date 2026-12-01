using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Identity;

/// <summary>
/// Vendedor adicional desactivado por el dueño (8.4): no inicia sesión (<see cref="AppSignInManager.CanSignInAsync"/>)
/// y el login le explica por qué.
/// </summary>
public static class SellerAccess
{
    public const string DeactivatedMessage =
        "Tu acceso a este negocio está desactivado. Pídele a quien te invitó que te reactive.";

    /// <summary>
    /// <c>true</c> si el usuario no es dueño de un negocio y su <c>MerchantMember</c> está desactivado. Sin filtro de
    /// tenant: el login es anónimo.
    /// </summary>
    public static async Task<bool> IsDeactivatedAsync(AppDbContext db, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (await db.Merchants.IgnoreQueryFilters().AnyAsync(m => m.UserId == userId, cancellationToken))
        {
            return false;
        }

        return await db.MerchantMembers.IgnoreQueryFilters()
            .AnyAsync(m => m.UserId == userId && !m.IsActive, cancellationToken);
    }
}
