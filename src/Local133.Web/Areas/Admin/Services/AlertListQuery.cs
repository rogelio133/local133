using Local133.Domain.Alerts;
using Local133.Domain.Common;
using Local133.Infrastructure.Persistence;
using Local133.Web.Areas.Admin.Models;
using Local133.Web.Areas.Merchant.Models;
using Local133.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Areas.Admin.Services;

/// <summary>
/// Listado de <c>/admin/alertas</c> (9.3): por estado, la más reciente primero, páginas de 20. Las informativas (9.6)
/// nacen cerradas sin quién las resolvió: no cuentan en «Sin resolver» ni en «Resueltas», solo en «Informativas» y «Todas».
/// </summary>
public static class AlertListQuery
{
    public static async Task<AlertListViewModel> ListAsync(
        AppDbContext db, AlertStateFilter state, int? page, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var informationalTypes = AdminAlertTypes.Informational.ToList();
        var pendingAlerts = db.AdminAlerts.Where(a => a.ResolvedAt == null);
        var resolvedAlerts = db.AdminAlerts.Where(a => a.ResolvedAt != null && !informationalTypes.Contains(a.Type));
        var informationalAlerts = db.AdminAlerts.Where(a => informationalTypes.Contains(a.Type));
        var counts = new Dictionary<AlertStateFilter, int>
        {
            [AlertStateFilter.Pending] = await pendingAlerts.CountAsync(cancellationToken),
            [AlertStateFilter.Resolved] = await resolvedAlerts.CountAsync(cancellationToken),
            [AlertStateFilter.Informational] = await informationalAlerts.CountAsync(cancellationToken),
            [AlertStateFilter.All] = await db.AdminAlerts.CountAsync(cancellationToken),
        };

        IQueryable<AdminAlert> alerts = state switch
        {
            AlertStateFilter.Resolved => resolvedAlerts,
            AlertStateFilter.Informational => informationalAlerts,
            AlertStateFilter.All => db.AdminAlerts,
            _ => pendingAlerts,
        };

        var pageInfo = PageInfo.For(page, AlertListViewModel.PageSize, counts[state]);
        var rows = await alerts.AsNoTracking()
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Skip(pageInfo.Skip).Take(pageInfo.PageSize)
            .Select(a => new
            {
                Alert = a,
                ResolvedBy = db.Users.Where(u => u.Id == a.ResolvedByUserId).Select(u => u.Email).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var today = MexicoTime.Today(now);
        return new AlertListViewModel(
            state,
            rows.Select(r => new AlertRow(
                r.Alert.Id,
                r.Alert.Type,
                r.Alert.Severity,
                r.Alert.Title,
                r.Alert.Body,
                r.Alert.Url,
                SaleFormats.DateTime(r.Alert.CreatedAt, today),
                r.Alert.EmailSentAt is not null,
                r.Alert.IsResolved,
                // Las informativas no se resuelven: la insignia ya lo dice.
                r.Alert.ResolvedAt is { } resolvedAt && !r.Alert.IsInformational
                    ? $"Resuelta{(r.ResolvedBy is null ? null : $" por {r.ResolvedBy}")} · {SaleFormats.DateTime(resolvedAt, today)}"
                    : null,
                r.Alert.IsInformational)).ToList(),
            pageInfo,
            counts);
    }
}
