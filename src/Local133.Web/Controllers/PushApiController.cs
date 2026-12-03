using System.Security.Claims;
using FluentValidation;
using Local133.Application.Auth;
using Local133.Application.Notifications.Push;
using Local133.Infrastructure.Notifications.Push;
using Local133.Web.Hosting;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Local133.Web.Controllers;

/// <summary>
/// «Este dispositivo» en las notificaciones push (9.1): clave pública VAPID, alta, baja y aviso de prueba. Lo usa
/// <c>wwwroot/js/push.js</c> con la cookie de sesión y el token antiforgery en el encabezado
/// <c>RequestVerificationToken</c>. Cada usuario solo toca sus suscripciones, ligadas a su sesión vigente (P1).
/// </summary>
[ApiController]
[Authorize(Policy = AuthorizationPolicies.PushSubscriber)]
[Route("api/push")]
[ApiExplorerSettings(IgnoreApi = true)]
public class PushApiController(
    IPushSubscriptions subscriptions,
    IPushSender push,
    IOptionsMonitor<WebPushOptions> options) : ControllerBase
{
    private const int MaxBodyBytes = 4 * 1024;

    public sealed record PublicKeyResponse(string PublicKey);

    public sealed record SubscriptionKeys(string? P256dh, string? Auth);

    /// <summary>La forma de <c>PushSubscription.toJSON()</c> del navegador.</summary>
    public sealed record SubscribeRequest(string? Endpoint, SubscriptionKeys? Keys);

    public sealed record EndpointRequest(string? Endpoint);

    public sealed record SubscribeResponse(string DeviceLabel);

    /// <summary>El aviso de prueba que se manda a «este dispositivo» del vendedor.</summary>
    public static PushMessage TestMessage { get; } = new(
        "Local133", "Así te avisaremos cuando te paguen.", "/app/notificaciones", "prueba", PushUrgency.High);

    /// <summary>El del admin (9.3): su pantalla es otra (el vendedor no entra a <c>/admin</c> ni el admin a <c>/app</c>).</summary>
    public static PushMessage AdminTestMessage { get; } = new(
        "Local133", "Así te avisaremos de las alertas de Local133.", "/admin/notificaciones", "prueba", PushUrgency.High);

    [HttpGet("clave-publica")]
    public ActionResult<PublicKeyResponse> PublicKey()
    {
        var settings = options.CurrentValue;
        if (!settings.IsConfigured)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, detail: "Las notificaciones no están disponibles por ahora.");
        }

        Response.Headers.CacheControl = "no-store";
        return new PublicKeyResponse(settings.PublicKey!);
    }

    [HttpPost("suscripciones")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<ActionResult<SubscribeResponse>> Subscribe(SubscribeRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetSession(out var userId, out var sessionId))
        {
            return Unauthorized();
        }

        try
        {
            var label = await subscriptions.SaveAsync(
                userId, sessionId,
                new SavePushSubscriptionCommand(request.Endpoint, request.Keys?.P256dh, request.Keys?.Auth),
                Request.Headers.UserAgent.ToString(), cancellationToken);
            Response.Headers.CacheControl = "no-store";
            return Ok(new SubscribeResponse(label));
        }
        catch (ValidationException)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, detail: SavePushSubscriptionCommandValidator.InvalidMessage);
        }
    }

    [HttpDelete("suscripciones")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Unsubscribe(EndpointRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetSession(out var userId, out _))
        {
            return Unauthorized();
        }

        // Si el endpoint es de otro usuario no se toca, y la respuesta es la misma (no revela nada).
        await subscriptions.DeleteAsync(userId, request.Endpoint, cancellationToken);
        return NoContent();
    }

    [HttpPost("prueba")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxBodyBytes)]
    [EnableRateLimiting(PushTestRateLimit.PolicyName)]
    public async Task<IActionResult> SendTest(EndpointRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetSession(out var userId, out var sessionId))
        {
            return Unauthorized();
        }

        if (!await subscriptions.IsCurrentAsync(userId, sessionId, request.Endpoint, cancellationToken))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, detail: "Activa las notificaciones en este dispositivo.");
        }

        var message = User.IsInRole(Roles.Admin) ? AdminTestMessage : TestMessage;
        await push.EnqueueAsync(new PushAudience.Device(userId, request.Endpoint!), message, cancellationToken);
        return Accepted();
    }

    private bool TryGetSession(out string userId, out Guid sessionId)
    {
        userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        sessionId = Guid.TryParse(User.FindFirstValue(AppClaimTypes.SessionId), out var sid) ? sid : Guid.Empty;
        return userId.Length > 0 && sessionId != Guid.Empty;
    }
}
