using Local133.Application.Subscriptions;
using Local133.Application.Tenancy;
using Local133.Domain.Common;
using Local133.Domain.Merchants;
using Local133.Domain.Pey;
using Local133.Domain.Settings;
using Local133.Domain.Subscriptions;
using Local133.Infrastructure.Persistence;
using Local133.Web.Areas.Merchant.Models;
using Local133.Web.Areas.Merchant.Services;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Areas.Merchant.Controllers;

/// <summary>Portal del vendedor (/app): el dueño y, con su propio Inicio, el vendedor adicional (8.6).</summary>
[Area("Merchant")]
[Authorize(Policy = AuthorizationPolicies.MerchantArea)]
[Route("app")]
[ApiExplorerSettings(IgnoreApi = true)]
public class HomeController(AppDbContext db, IPlanAccess plans, ITenantContext tenant, TimeProvider clock) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        var now = clock.GetUtcNow();
        var plan = await plans.GetForMerchantAsync(merchant.Id, cancellationToken);
        if (tenant.MemberId is { } memberId)
        {
            return View("SellerIndex", await SellerHomeAsync(merchant, memberId, plan, now, cancellationToken));
        }

        // Si Pey rechazó la cuenta, el Inicio muestra el motivo junto al paso de la CLABE.
        var rejection = await db.BankAccounts
            .Where(b => b.MerchantId == merchant.Id && b.CodiStatus == PeyCodiStatus.Error)
            .Select(b => new { b.ErrorMessage })
            .SingleOrDefaultAsync(cancellationToken);

        // Resumen del día: solo cuando ya pudo cobrar (en el onboarding aún no hay ventas). El vendedor adicional ve
        // solo lo suyo (8.5).
        var summary = merchant.Status is MerchantStatus.Active or MerchantStatus.Suspended or MerchantStatus.Disabled
            ? await DaySummaryQuery.BuildAsync(db, SalesViewer.For(merchant.Id, tenant), now, cancellationToken)
            : null;

        // Ventana de bienvenida (ajustes 2026-12-02): una sola vez, al mostrarla. Se marca aquí y no al cerrarla, así no
        // vuelve a salir si toca una liga de la ventana o recarga. Condicional: con dos pestañas a la vez, sale en una.
        var showWelcome = merchant.WelcomeShownAt is null && merchant.CanEditProfile
            && await db.Merchants
                .Where(m => m.Id == merchant.Id && m.WelcomeShownAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.WelcomeShownAt, now), cancellationToken) == 1;

        // Paso opcional «Completa tu información» (4.1): el teléfono es el celular de la cuenta.
        var phone = await db.Users.Where(u => u.Id == merchant.UserId).Select(u => u.PhoneNumber).SingleOrDefaultAsync(cancellationToken);

        return View(MerchantHomeViewModel.From(merchant, User.Identity?.Name,
            rejection is null ? null : rejection.ErrorMessage ?? MerchantHomeViewModel.DefaultRejection, summary,
            PlanSummaryViewModel.From(plan.Status, now), plan.TrialDays) with
        {
            // Activo con el plan vencido (5.14): la tarjeta «Tu plan venció» va en lugar de «Ya puedes cobrar».
            PlanExpired = merchant.Status == MerchantStatus.Active && plan.Tier == PlanTier.Expired
                ? PlanExpiredViewModel.For(plan, now)
                : null,
            ProfileIncomplete = merchant.CanEditProfile && !merchant.HasCompleteProfile(phone),
            // Activo sin suscripción: su prueba empieza con su primer cobro pagado (5.13).
            TrialStartsOnFirstCharge = plan.Tier == PlanTier.Onboarding,
            ShowWelcome = showWelcome,
        });
    }

    /// <summary>Inicio del vendedor adicional (8.6).</summary>
    private async Task<SellerHomeViewModel> SellerHomeAsync(
        Domain.Merchants.Merchant merchant, int memberId, MerchantPlan plan, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // El filtro multi-tenant ya limita al negocio de la sesión; el Id es la consulta en sí.
        var displayName = await db.MerchantMembers.AsNoTracking()
            .Where(m => m.Id == memberId)
            .Select(m => m.DisplayName)
            .SingleOrDefaultAsync(cancellationToken);
        var account = await db.BankAccounts.AsNoTracking()
            .SingleOrDefaultAsync(b => b.MerchantId == merchant.Id, cancellationToken);
        var blocked = ChargeFormViewModel.BlockedNoticeFor(merchant, account, forSeller: true);
        var summary = merchant.Status is MerchantStatus.Active or MerchantStatus.Suspended or MerchantStatus.Disabled
            ? await DaySummaryQuery.BuildAsync(db, SalesViewer.For(merchant.Id, tenant), now, cancellationToken)
            : null;

        return new SellerHomeViewModel(
            PersonName.FirstName(displayName) ?? User.Identity?.Name ?? "vendedor",
            string.IsNullOrWhiteSpace(merchant.BusinessName) ? null : merchant.BusinessName.Trim(),
            blocked,
            blocked is null && plan.Entitlements.AllowsAdditionalSellers,
            summary);
    }

    /// <summary>
    /// «Más» (ajustes 2026-12-02): al dueño, la etiqueta de su plan y los días de premio de «Invita y gana». El vendedor
    /// adicional no ve ninguna de las dos: no se consultan.
    /// </summary>
    [HttpGet("mas")]
    public async Task<IActionResult> More(CancellationToken cancellationToken)
    {
        if (tenant.MemberId is not null)
        {
            return View(MoreViewModel.Seller);
        }

        var plan = await plans.GetCurrentAsync(cancellationToken);
        var rewardDays = await db.SystemSettings.AsNoTracking()
            .Where(s => s.Id == SystemSettings.SingletonId)
            .Select(s => s.ReferralRewardDays)
            .SingleAsync(cancellationToken);
        return View(MoreViewModel.For(plan, rewardDays));
    }
}
