using Local133.Domain.Common;
using Local133.Domain.Waitlist;
using Local133.Infrastructure.Persistence;
using Local133.Web.Areas.Admin.Models;
using Local133.Web.Areas.Merchant.Models;
using Local133.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Areas.Admin.Services;

/// <summary>Lista de espera del admin (7.1): búsqueda por correo o nombre, filtro por estatus y paginación.</summary>
public static class WaitlistListQuery
{
    public static async Task<WaitlistListViewModel> ListAsync(
        AppDbContext db, WaitlistFilters filters, int? page, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var counts = await db.WaitlistEntries.AsNoTracking()
            .GroupBy(e => e.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

        var q = db.WaitlistEntries.AsNoTracking();
        if (filters.Query is { } text)
        {
            var lower = text.ToLowerInvariant();
            q = q.Where(e => e.Email.Contains(lower) || e.Name.Contains(text));
        }
        if (filters.Status is { } status)
        {
            q = q.Where(e => e.Status == status);
        }

        var pageInfo = PageInfo.For(page, WaitlistListViewModel.PageSize, await q.CountAsync(cancellationToken));

        // La fila: la más antigua primero en pendientes e invitadas; en lo demás, la más reciente.
        var ordered = filters.Status is WaitlistStatus.Pending or WaitlistStatus.Invited
            ? q.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
            : q.OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id);

        var items = await ordered
            .Skip(pageInfo.Skip)
            .Take(pageInfo.PageSize)
            .Select(e => new
            {
                e.Id, e.Name, e.Email, e.BusinessType, e.ReferralCode, e.AddedByAdmin, e.Status, e.CreatedAt,
                e.MerchantId, e.RegisteredAt,
                ExpiresAt = db.Invitations
                    .Where(i => i.WaitlistEntryId == e.Id && i.UsedAt == null && i.RevokedAt == null)
                    .Select(i => (DateTimeOffset?)i.ExpiresAt)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var today = MexicoTime.Today(now);
        var rows = items.Select(e =>
        {
            string? invitation = null;
            var expired = false;
            if (e.Status == WaitlistStatus.Invited && e.ExpiresAt is { } expires)
            {
                expired = expires <= now;
                invitation = (expired ? "Venció el " : "Vence el ") + SaleFormats.DateTime(expires, today);
            }
            else if (e.Status == WaitlistStatus.Registered && e.RegisteredAt is { } registered)
            {
                invitation = "Se registró el " + SaleFormats.DateTime(registered, today);
            }

            return new WaitlistRow(
                e.Id, e.Name, e.Email, e.BusinessType, e.ReferralCode, e.AddedByAdmin, e.Status,
                SaleFormats.DateTime(e.CreatedAt, today), invitation, expired, e.MerchantId);
        }).ToList();

        return new WaitlistListViewModel(filters, rows, pageInfo, counts);
    }
}
