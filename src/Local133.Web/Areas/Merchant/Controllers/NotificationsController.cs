using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Application.Notifications.Push;
using Local133.Infrastructure.Notifications.Push;
using Local133.Web.Areas.Merchant.Models;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Local133.Web.Areas.Merchant.Controllers;

/// <summary>
/// «Notificaciones» (/app/notificaciones, 9.1), para el dueño y el vendedor adicional: activar o desactivar las
/// notificaciones push en este dispositivo y mandar un aviso de prueba. El estado del permiso lo pinta
/// <c>wwwroot/js/push.js</c>; las preferencias por tipo de aviso llegan con la 9.2.
/// </summary>
[Area("Merchant")]
[Authorize(Policy = AuthorizationPolicies.MerchantArea)]
[Route("app/notificaciones")]
[ApiExplorerSettings(IgnoreApi = true)]
public class NotificationsController(IPushSubscriptions subscriptions, IOptionsMonitor<WebPushOptions> options) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        string? deviceLabel = null;
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is not null && Guid.TryParse(User.FindFirstValue(AppClaimTypes.SessionId), out var sessionId))
        {
            deviceLabel = await subscriptions.CurrentDeviceLabelAsync(userId, sessionId, cancellationToken);
        }

        return View(new NotificationsViewModel(options.CurrentValue.IsConfigured, deviceLabel));
    }
}
