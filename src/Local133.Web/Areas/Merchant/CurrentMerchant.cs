using System.Globalization;
using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Areas.Merchant;

public static class CurrentMerchant
{
    /// <summary>
    /// Negocio de la sesión (sin seguimiento de cambios), por el claim <see cref="AppClaimTypes.MerchantId"/>: el del
    /// dueño o el del vendedor adicional (8.2). Las políticas <c>MerchantArea</c> y <c>MerchantOwner</c> exigen el
    /// claim, así que aquí siempre está.
    /// </summary>
    public static async Task<Domain.Merchants.Merchant> GetCurrentMerchantAsync(
        this AppDbContext db, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var claim = user.FindFirstValue(AppClaimTypes.MerchantId);
        if (!int.TryParse(claim, NumberStyles.None, CultureInfo.InvariantCulture, out var merchantId))
        {
            throw new InvalidOperationException(
                $"El usuario {user.FindFirstValue(ClaimTypes.NameIdentifier)} no tiene el claim del negocio.");
        }

        return await db.Merchants.AsNoTracking().SingleOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new InvalidOperationException($"No existe el negocio {merchantId}.");
    }
}
