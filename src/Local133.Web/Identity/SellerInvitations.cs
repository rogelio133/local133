using Local133.Domain.Common;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Identity;

/// <summary>Invitación de vendedor adicional vigente (sin usar, sin revocar y sin vencer) con el nombre de su negocio.</summary>
public sealed record UsableSellerInvitation(
    int Id, int MerchantId, string Email, string DisplayName, string BusinessLabel, string CreatedByUserId,
    DateTimeOffset ExpiresAt);

/// <summary>
/// Busca invitaciones de vendedor adicional por su token (8.3). Comparten la cookie <see cref="InvitationCookie"/> con
/// las de la lista de espera: el token se busca en las dos tablas. La búsqueda es anónima, sin filtro de tenant.
/// </summary>
public class SellerInvitations(AppDbContext db, TimeProvider clock)
{
    public async Task<UsableSellerInvitation?> FindUsableAsync(string? token, CancellationToken cancellationToken = default)
    {
        if (!InvitationToken.HasShape(token))
        {
            return null;
        }

        var hash = InvitationToken.Hash(token!);
        var now = clock.GetUtcNow();
        var found = await db.MerchantInvitations.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.TokenHash == hash && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
            .Join(db.Merchants.IgnoreQueryFilters(), i => i.MerchantId, m => m.Id, (i, m) => new
            {
                i.Id, i.MerchantId, i.Email, i.DisplayName, m.BusinessName, m.OwnerName, i.CreatedByUserId, i.ExpiresAt,
            })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null
            ? null
            : new UsableSellerInvitation(found.Id, found.MerchantId, found.Email, found.DisplayName,
                SellerInvitationEmails.BusinessLabel(found.BusinessName, found.OwnerName), found.CreatedByUserId, found.ExpiresAt);
    }

    /// <summary>La invitación de vendedor adicional de la cookie, si sigue vigente.</summary>
    public Task<UsableSellerInvitation?> FromCookieAsync(HttpRequest request, CancellationToken cancellationToken = default) =>
        FindUsableAsync(InvitationCookie.Read(request), cancellationToken);

    /// <summary>
    /// Si el token de la cookie es de una invitación de vendedor adicional, en cualquier estado. Decide a qué página de
    /// «invitación no disponible» se manda a quien la trae vencida o usada.
    /// </summary>
    public async Task<bool> CookieHasSellerTokenAsync(HttpRequest request, CancellationToken cancellationToken = default)
    {
        var token = InvitationCookie.Read(request);
        if (token is null)
        {
            return false;
        }

        var hash = InvitationToken.Hash(token);
        return await db.MerchantInvitations.IgnoreQueryFilters().AnyAsync(i => i.TokenHash == hash, cancellationToken);
    }
}
