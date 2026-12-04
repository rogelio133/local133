using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Application.Notifications;
using Local133.Application.Notifications.Push;
using Local133.Infrastructure.Notifications.Push;
using Local133.Web.Areas.Admin.Models;
using Local133.Web.Identity;
using Local133.Web.Models;
using Local133.Web.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Local133.Web.Areas.Admin.Controllers;

/// <summary>
/// «Notificaciones» del admin (/admin/notificaciones, 9.3): activar el push en este dispositivo y mandar un aviso de
/// prueba (la misma tarjeta que el vendedor, <c>_PushDeviceCard</c>). Las alertas críticas no se pueden apagar; las de
/// operación se apagan con «Avisos de operación» (9.6, <c>NotificationPreferences.AdminOperations</c>): siguen quedando en
/// <c>/admin/alertas</c>, solo deja de llegar el push.
/// </summary>
[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
[Route("admin/notificaciones")]
[ApiExplorerSettings(IgnoreApi = true)]
public class NotificationsController(
    IPushSubscriptions subscriptions,
    INotificationPreferencesStore preferences,
    IOptionsMonitor<WebPushOptions> options) : Controller
{
    public const string SavedMessage = "Guardamos tus preferencias de notificaciones.";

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
        return View(new AdminNotificationsViewModel(
            new PushDeviceCardViewModel(options.CurrentValue.IsConfigured, deviceLabel),
            new AdminNotificationPreferencesInput { AdminOperations = current.AdminOperations }));
    }

    /// <summary>Guarda «Avisos de operación»; los interruptores del vendedor (si los tuviera) se conservan.</summary>
    [HttpPost("preferencias")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePreferences(
        [Bind(Prefix = nameof(AdminNotificationsViewModel.Preferences))] AdminNotificationPreferencesInput input,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var saved = await preferences.GetAsync(userId, cancellationToken);
        await preferences.SaveAsync(
            userId,
            NotificationPreferenceChoices.From(saved) with { AdminOperations = input.AdminOperations },
            cancellationToken);
        TempData.NotifySuccess(SavedMessage);
        return RedirectToAction(nameof(Index));
    }
}
