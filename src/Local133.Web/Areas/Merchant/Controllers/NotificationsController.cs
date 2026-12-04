using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Application.Notifications;
using Local133.Application.Notifications.Push;
using Local133.Application.Tenancy;
using Local133.Infrastructure.Notifications.Push;
using Local133.Infrastructure.Persistence;
using Local133.Web.Areas.Merchant.Models;
using Local133.Web.Identity;
using Local133.Web.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Local133.Web.Areas.Merchant.Controllers;

/// <summary>
/// «Notificaciones» (/app/notificaciones), para el dueño y el vendedor adicional: activar o desactivar las
/// notificaciones push en este dispositivo y mandar un aviso de prueba (9.1; el estado del permiso lo pinta
/// <c>wwwroot/js/push.js</c>), y qué avisos quiere recibir (9.2: «Cobros», «Cobros de tus vendedores adicionales» y
/// «Ocultar montos»; 9.4: «Resúmenes y premios», solo para el dueño).
/// </summary>
[Area("Merchant")]
[Authorize(Policy = AuthorizationPolicies.MerchantArea)]
[Route("app/notificaciones")]
[ApiExplorerSettings(IgnoreApi = true)]
public class NotificationsController(
    IPushSubscriptions subscriptions,
    INotificationPreferencesStore preferences,
    AppDbContext db,
    ITenantContext tenant,
    IOptionsMonitor<WebPushOptions> options) : Controller
{
    public const string SavedMessage = "Guardamos tus preferencias de notificaciones.";

    private bool IsOwner => tenant.MemberId is null;

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        string? deviceLabel = null;
        if (Guid.TryParse(User.FindFirstValue(AppClaimTypes.SessionId), out var sessionId))
        {
            deviceLabel = await subscriptions.CurrentDeviceLabelAsync(userId, sessionId, cancellationToken);
        }

        var current = await preferences.GetAsync(userId, cancellationToken);
        var input = new NotificationPreferencesInput
        {
            Payments = current.Payments,
            PaymentsBySellers = current.PaymentsBySellers,
            HideAmounts = current.HideAmounts,
            SummariesAndRewards = current.SummariesAndRewards,
        };

        return View(new NotificationsViewModel(
            options.CurrentValue.IsConfigured, deviceLabel, input, await ShowSellersToggleAsync(cancellationToken), IsOwner));
    }

    [HttpPost("preferencias")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePreferences(
        [Bind(Prefix = nameof(NotificationsViewModel.Preferences))] NotificationPreferencesInput input,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        // Los interruptores que la persona no ve conservan lo guardado: el de los vendedores adicionales (solo el dueño
        // que tiene alguno) y «Resúmenes y premios» (solo el dueño).
        var saved = await preferences.GetAsync(userId, cancellationToken);
        var paymentsBySellers = await ShowSellersToggleAsync(cancellationToken) ? input.PaymentsBySellers : saved.PaymentsBySellers;
        var summariesAndRewards = IsOwner ? input.SummariesAndRewards : saved.SummariesAndRewards;

        await preferences.SaveAsync(
            userId,
            // «Avisos de operación» es del admin (9.6): se conserva.
            new NotificationPreferenceChoices(
                input.Payments, paymentsBySellers, input.HideAmounts, summariesAndRewards, saved.AdminOperations),
            cancellationToken);
        TempData.NotifySuccess(SavedMessage);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Dueño con vendedores adicionales (filtro de tenant: solo los de su negocio).</summary>
    private async Task<bool> ShowSellersToggleAsync(CancellationToken cancellationToken) =>
        IsOwner && await db.MerchantMembers.AsNoTracking().AnyAsync(cancellationToken);
}
