using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Infrastructure.Persistence;
using Local133.Web.Areas.Admin.Models;
using Local133.Web.Areas.Admin.Services;
using Local133.Web.Models;
using Local133.Web.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Areas.Admin.Controllers;

/// <summary>
/// Historial de alertas del admin (/admin/alertas, 9.3): las críticas (A1–A5) que también salieron por push y correo,
/// con «Marcar como resuelta».
/// </summary>
[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
[Route("admin/alertas")]
[ApiExplorerSettings(IgnoreApi = true)]
public class AlertsController(AppDbContext db, TimeProvider clock) : Controller
{
    public const string ResolvedMessage = "Marcamos la alerta como resuelta.";
    public const string AlreadyResolvedMessage = "La alerta ya estaba resuelta.";

    [HttpGet("")]
    public async Task<IActionResult> Index(
        [FromQuery(Name = AlertUrls.StateQueryKey)] string? state,
        [FromQuery(Name = PageInfo.QueryKey)] int? page,
        CancellationToken cancellationToken) =>
        View(await AlertListQuery.ListAsync(db, AlertStates.Parse(state), page, clock.GetUtcNow(), cancellationToken));

    [HttpPost("{id:int}/resolver")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resolve(int id, string? volver, CancellationToken cancellationToken)
    {
        var alert = await db.AdminAlerts.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (alert is null)
        {
            return NotFound();
        }

        if (alert.Resolve(User.FindFirstValue(ClaimTypes.NameIdentifier)!, clock.GetUtcNow()))
        {
            await db.SaveChangesAsync(cancellationToken);
            TempData.NotifySuccess(ResolvedMessage);
        }
        else
        {
            TempData.NotifyInfo(AlreadyResolvedMessage);
        }

        // Vuelve a la misma lista (estado y página); solo rutas de esta pantalla.
        var back = volver is not null && volver.StartsWith(AlertUrls.Base, StringComparison.Ordinal) && !volver.StartsWith("//")
            ? volver
            : AlertUrls.Base;
        return Redirect(Url.Content("~" + back));
    }
}
