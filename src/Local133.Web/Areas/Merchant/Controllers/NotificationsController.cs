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
/// «Ocultar montos»).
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
        };

        return View(new NotificationsViewModel(
            options.CurrentValue.IsConfigured, deviceLabel, input, await ShowSellersToggleAsync(cancellationToken)));
    }

    [HttpPost("preferencias")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePreferences(
        [Bind(Prefix = nameof(NotificationsViewModel.Preferences))] NotificationPreferencesInput input,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        // El interruptor de los vendedores adicionales solo lo ve el dueño que tiene alguno; si no, se conserva lo guardado.
        var paymentsBySellers = input.PaymentsBySellers;
        if (!await ShowSellersToggleAsync(cancellationToken))
        {
            paymentsBySellers = (await preferences.GetAsync(userId, cancellationToken)).PaymentsBySellers;
        }

        await preferences.SaveAsync(userId, input.Payments, paymentsBySellers, input.HideAmounts, cancellationToken);
        TempData.NotifySuccess(SavedMessage);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Dueño con vendedores adicionales (filtro de tenant: solo los de su negocio).</summary>
    private async Task<bool> ShowSellersToggleAsync(CancellationToken cancellationToken) =>
        IsOwner && await db.MerchantMembers.AsNoTracking().AnyAsync(cancellationToken);
}
