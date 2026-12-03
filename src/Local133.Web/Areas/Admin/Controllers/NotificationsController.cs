using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Application.Notifications.Push;
using Local133.Infrastructure.Notifications.Push;
using Local133.Web.Identity;
using Local133.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Local133.Web.Areas.Admin.Controllers;

/// <summary>
/// «Notificaciones» del admin (/admin/notificaciones, 9.3): activar el push en este dispositivo y mandar un aviso de
/// prueba (la misma tarjeta que el vendedor, <c>_PushDeviceCard</c>). Las alertas críticas no se pueden apagar; las de
/// operación (9.6) traerán sus interruptores.
/// </summary>
[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
[Route("admin/notificaciones")]
[ApiExplorerSettings(IgnoreApi = true)]
public class NotificationsController(IPushSubscriptions subscriptions, IOptionsMonitor<WebPushOptions> options) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        string? deviceLabel = null;
        if (Guid.TryParse(User.FindFirstValue(AppClaimTypes.SessionId), out var sessionId))
        {
            deviceLabel = await subscriptions.CurrentDeviceLabelAsync(userId, sessionId, cancellationToken);
        }

        return View(new PushDeviceCardViewModel(options.CurrentValue.IsConfigured, deviceLabel));
    }
}
