using System.Security.Claims;
using Local133.Application.Admin;
using Local133.Application.Auth;
using Local133.Application.Waitlist;
using Local133.Infrastructure.Persistence;
using Local133.Web.Areas.Admin.Models;
using Local133.Web.Areas.Admin.Services;
using Local133.Web.Hosting;
using Local133.Web.Models;
using Local133.Web.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Local133.Web.Areas.Admin.Controllers;

/// <summary>
/// Lista de espera del admin (/admin/lista-de-espera, 7.1): invitar, reenviar, revocar, descartar e invitar a alguien
/// nuevo. Cada acción queda en <c>AuditLogs</c> (ver <c>AdminWaitlistActions</c>).
/// </summary>
[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
[Route("admin/lista-de-espera")]
[ApiExplorerSettings(IgnoreApi = true)]
public class WaitlistController(
    AppDbContext db, IAdminWaitlistActions actions, IOptions<PublicSiteOptions> site, TimeProvider clock) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(
        [FromQuery(Name = "q")] string? q,
        [FromQuery(Name = WaitlistStatusFilters.QueryKey)] string? status,
        [FromQuery(Name = PageInfo.QueryKey)] int? page,
        CancellationToken cancellationToken)
    {
        var filters = new WaitlistFilters(AdminDates.Query(q, WaitlistFilters.QueryMaxLength), WaitlistStatusFilters.Parse(status));
        return View(await WaitlistListQuery.ListAsync(db, filters, page, clock.GetUtcNow(), cancellationToken));
    }

    /// <summary>Invita, o reenvía si ya tenía invitación (revoca la anterior).</summary>
    [HttpPost("{id:int}/invitar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Invite(int id, string? volver, CancellationToken cancellationToken) =>
        After(await actions.InviteAsync(id, PortalBaseUrl, Actor, cancellationToken), volver);

    [HttpPost("{id:int}/revocar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(int id, string? volver, CancellationToken cancellationToken) =>
        After(await actions.RevokeAsync(id, Actor, cancellationToken), volver);

    [HttpPost("{id:int}/descartar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Discard(int id, string? volver, CancellationToken cancellationToken) =>
        After(await actions.DiscardAsync(id, Actor, cancellationToken), volver);

    /// <summary>Invita a alguien que no se anotó (D7).</summary>
    [HttpPost("nueva")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> InviteNew([Bind(Prefix = "New")] WaitlistInviteNewInput input, CancellationToken cancellationToken)
    {
        var result = ModelState.IsValid
            ? await actions.InviteNewAsync(input.Email!, input.Name!, PortalBaseUrl, Actor, cancellationToken)
            : new AdminPlanResult.Rejected(
                ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault() ?? "Revisa el correo y el nombre.");
        return After(result, WaitlistUrls.List(null, Local133.Domain.Waitlist.WaitlistStatus.Invited));
    }

    private IActionResult After(AdminPlanResult result, string? returnUrl)
    {
        switch (result)
        {
            case AdminPlanResult.NotFound:
                return NotFound();
            case AdminPlanResult.Done done:
                TempData.NotifySuccess(done.Message);
                break;
            case AdminPlanResult.Rejected rejected:
                TempData.NotifyError(rejected.Message);
                break;
        }

        // Vuelve a la misma lista (filtros y página); solo rutas de esta pantalla.
        var back = returnUrl is not null && returnUrl.StartsWith(WaitlistUrls.Base, StringComparison.Ordinal) && !returnUrl.StartsWith("//")
            ? returnUrl
            : WaitlistUrls.Base;
        return Redirect(Url.Content("~" + back));
    }

    /// <summary>Base absoluta del portal para la liga del correo: <c>App:PublicBaseUrl</c> o el host de la petición.</summary>
    private string PortalBaseUrl => site.Value.BaseUrlFor(Request);

    private AdminActor Actor => new(
        User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? string.Empty);
}
