using System.Security.Claims;
using Local133.Application.Merchants;
using Local133.Application.Subscriptions;
using Local133.Domain.Common;
using Local133.Domain.Merchants;
using Local133.Domain.Subscriptions;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Merchants;
using Local133.Infrastructure.Persistence;
using Local133.Web.Areas.Merchant.Models;
using Local133.Web.Hosting;
using Local133.Web.Identity;
using Local133.Web.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Local133.Web.Areas.Merchant.Controllers;

/// <summary>
/// «Vendedores adicionales» (/app/vendedores, 8.4): el dueño invita (nombre y correo; la liga se ve una sola vez, P3),
/// reenvía y revoca invitaciones, y desactiva, reactiva o renombra a quien ya tiene cuenta. El límite (P5 y P7), el plan
/// y la baja los revisan los servicios con el negocio bloqueado; aquí solo se esconden los botones.
/// </summary>
[Area("Merchant")]
[Authorize(Policy = AuthorizationPolicies.MerchantOwner)]
[Route("app/vendedores")]
[ApiExplorerSettings(IgnoreApi = true)]
public class SellersController(
    AppDbContext db,
    ISellerInvitationActions invitations,
    ISellerMemberActions members,
    IPlanAccess plans,
    IOptions<PublicSiteOptions> site,
    TimeProvider clock) : Controller
{
    /// <summary>TempData con la liga recién creada (P3) y el nombre de la persona.</summary>
    public const string SharedLinkUrlKey = "SellerSharedLinkUrl";

    public const string SharedLinkNameKey = "SellerSharedLinkName";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await BuildAsync(null, cancellationToken));

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Invite([Bind(Prefix = "Input")] SellerInviteInput input, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
            var result = await invitations.InviteAsync(
                merchant.Id, input.Email!, input.Name!, PortalBaseUrl, Actor, cancellationToken);
            switch (result)
            {
                case SellerActionResult.NotFound:
                    return NotFound();
                case SellerActionResult.Rejected { Link: null } rejected:
                    ModelState.AddModelError(string.Empty, rejected.Message);
                    break;
                default:
                    return AfterLink(result, PersonName.Normalize(input.Name!));
            }
        }

        Response.StatusCode = StatusCodes.Status400BadRequest;
        return View(nameof(Index), await BuildAsync(input, cancellationToken));
    }

    [HttpPost("invitaciones/{id:int}/reenviar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resend(int id, CancellationToken cancellationToken)
    {
        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        var name = await db.MerchantInvitations.AsNoTracking()
            .Where(i => i.Id == id && i.MerchantId == merchant.Id)
            .Select(i => i.DisplayName)
            .SingleOrDefaultAsync(cancellationToken);
        if (name is null)
        {
            return NotFound();
        }

        return AfterLink(await invitations.ResendAsync(merchant.Id, id, PortalBaseUrl, Actor, cancellationToken), name);
    }

    [HttpPost("invitaciones/{id:int}/revocar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(int id, CancellationToken cancellationToken)
    {
        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        return After(await invitations.RevokeAsync(merchant.Id, id, Actor, cancellationToken));
    }

    [HttpPost("{id:int}/desactivar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate(int id, CancellationToken cancellationToken)
    {
        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        return After(await members.DeactivateAsync(merchant.Id, id, Actor, cancellationToken));
    }

    [HttpPost("{id:int}/reactivar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reactivate(int id, CancellationToken cancellationToken)
    {
        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        return After(await members.ReactivateAsync(merchant.Id, id, Actor, cancellationToken));
    }

    [HttpPost("{id:int}/renombrar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Rename(
        int id, [Bind(Prefix = "Rename")] SellerRenameInput input, CancellationToken cancellationToken)
    {
        // El modal valida en el cliente; si llega inválido, el mensaje sale como aviso.
        if (!ModelState.IsValid)
        {
            TempData.NotifyError(ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault()
                ?? SellerMessages.InvalidName);
            return RedirectToAction(nameof(Index));
        }

        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        return After(await members.RenameAsync(merchant.Id, id, input.Name!, Actor, cancellationToken));
    }

    /// <summary>Invitar o reenviar: el aviso y, si hay liga, la tarjeta para copiarla o mandarla por WhatsApp.</summary>
    private IActionResult AfterLink(SellerActionResult result, string name)
    {
        var link = result switch
        {
            SellerActionResult.Done done => done.Link,
            SellerActionResult.Rejected rejected => rejected.Link,
            _ => null,
        };
        if (link is not null)
        {
            TempData[SharedLinkUrlKey] = link;
            TempData[SharedLinkNameKey] = name;
        }

        return After(result);
    }

    private IActionResult After(SellerActionResult result)
    {
        switch (result)
        {
            case SellerActionResult.NotFound:
                return NotFound();
            case SellerActionResult.Done done:
                TempData.NotifySuccess(done.Message);
                break;
            case SellerActionResult.Rejected rejected:
                TempData.NotifyError(rejected.Message);
                break;
        }

        return Redirect(Url.Content("~" + SellerUrls.List));
    }

    private async Task<SellersViewModel> BuildAsync(SellerInviteInput? input, CancellationToken cancellationToken)
    {
        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        var plan = await plans.GetForMerchantAsync(merchant.Id, cancellationToken);
        var now = clock.GetUtcNow();
        var today = MexicoTime.Today(now);
        var planAllows = plan.Entitlements.AllowsAdditionalSellers;

        // El filtro multi-tenant ya limita al negocio de la sesión; el MerchantId explícito es la consulta en sí.
        var memberRows = await db.MerchantMembers.AsNoTracking()
            .Where(m => m.MerchantId == merchant.Id)
            .Join(db.Users, m => m.UserId, u => u.Id,
                (m, u) => new { m.Id, m.DisplayName, u.Email, m.IsActive, m.CreatedAt, m.DeactivatedAt })
            .ToListAsync(cancellationToken);
        var invitationRows = await db.MerchantInvitations.AsNoTracking()
            .Where(i => i.MerchantId == merchant.Id && i.UsedAt == null && i.RevokedAt == null)
            .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .Select(i => new { i.Id, i.DisplayName, i.Email, i.ExpiresAt })
            .ToListAsync(cancellationToken);

        var used = memberRows.Count(m => m.IsActive) + invitationRows.Count(i => i.ExpiresAt > now);
        var max = planAllows ? await SellerLimit.MaxAsync(db, cancellationToken) : 0;

        var sharedUrl = TempData[SharedLinkUrlKey] as string;
        var sharedName = TempData[SharedLinkNameKey] as string;
        var businessLabel = SellerInvitationEmails.BusinessLabel(merchant.BusinessName, merchant.OwnerName);

        return new SellersViewModel
        {
            Members = memberRows
                .OrderByDescending(m => m.IsActive).ThenBy(m => m.DisplayName, StringComparer.CurrentCulture).ThenBy(m => m.Id)
                .Select(m => new SellerMemberRow(
                    m.Id, m.DisplayName, m.Email ?? string.Empty, m.IsActive,
                    m.IsActive
                        ? $"Desde el {SaleFormats.Date(MexicoTime.DateOf(m.CreatedAt), today)}"
                        : $"Desactivado el {SaleFormats.Date(MexicoTime.DateOf(m.DeactivatedAt ?? m.CreatedAt), today)}"))
                .ToList(),
            Invitations = invitationRows
                .Select(i => new SellerInvitationRow(
                    i.Id, i.DisplayName, i.Email, i.ExpiresAt <= now,
                    i.ExpiresAt <= now
                        ? "La invitación venció. Reenvíala si todavía quieres que entre."
                        : $"Invitación enviada; vence el {SaleFormats.DateTime(i.ExpiresAt, today)}"))
                .ToList(),
            Used = used,
            Max = max,
            PlanAllows = planAllows,
            IsDisabled = merchant.Status == MerchantStatus.Disabled,
            ProRequired = planAllows ? null : ProRequiredFor(plan, memberRows.Count),
            Input = input ?? new SellerInviteInput(),
            SharedLink = sharedUrl is not null && sharedName is not null
                ? SellerSharedLink.Create(sharedName, businessLabel, sharedUrl)
                : null,
        };
    }

    private static ProRequiredViewModel ProRequiredFor(MerchantPlan plan, int memberCount) => new(
        "Invita a quien te ayuda a cobrar",
        plan.Tier == PlanTier.Expired
            ? "Tu plan venció: tus vendedores adicionales no pueden cobrar. Con Pro vuelven a cobrar sin que los invites otra vez."
            : "Con Pro cada persona que te ayuda cobra con su propio celular y su cuenta. El dinero cae en tu CLABE y cada quien solo ve sus ventas.",
        memberCount switch
        {
            0 => null,
            1 => "Tu vendedor adicional conserva su cuenta, pero no cobra mientras tu plan no incluya Pro.",
            var n => $"Tus {n} vendedores adicionales conservan su cuenta, pero no cobran mientras tu plan no incluya Pro.",
        },
        "bi-people");

    /// <summary>Base absoluta del portal para la liga del correo: <c>App:PublicBaseUrl</c> o el host de la petición.</summary>
    private string PortalBaseUrl => site.Value.BaseUrlFor(Request);

    private OwnerActor Actor => new(
        User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? string.Empty);
}
