using System.Globalization;
using Local133.Application.Auth;
using Local133.Application.Sales;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Local133.Web.Hubs;

/// <summary>
/// Tiempo real del vendedor (<c>/hubs/ventas</c>): cada conexión entra al grupo de su vendedor (claim
/// <see cref="AppClaimTypes.MerchantId"/>) y recibe <see cref="ISaleNotifier.PaymentReceivedEvent"/>. También entra al
/// grupo de su sesión (8.1, sesión única) para recibir <see cref="SessionEndedEvent"/> cuando el mismo usuario inicia
/// sesión en otro dispositivo. La sesión ya se validó con la cookie en la petición del hub (negociación, conexión y
/// cada long poll), así que aquí no se vuelve a consultar. El cliente no invoca nada: solo escucha.
/// </summary>
[Authorize(Policy = AuthorizationPolicies.MerchantArea)]
public sealed class SalesHub : Hub
{
    public const string Path = "/hubs/ventas";

    /// <summary>Evento a la sesión anterior cuando el usuario inicia sesión en otro dispositivo (sin datos).</summary>
    public const string SessionEndedEvent = "SessionEnded";

    public static string GroupFor(int merchantId) => $"merchant-{merchantId.ToString(CultureInfo.InvariantCulture)}";

    public static string SessionGroupFor(Guid sessionId) => $"session-{sessionId:N}";

    public override async Task OnConnectedAsync()
    {
        var claim = Context.User?.FindFirst(AppClaimTypes.MerchantId)?.Value;
        if (!int.TryParse(claim, NumberStyles.None, CultureInfo.InvariantCulture, out var merchantId))
        {
            // Falla cerrada, como HttpTenantContext: sin vendedor no hay grupo.
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(merchantId));
        if (Guid.TryParse(Context.User?.FindFirst(AppClaimTypes.SessionId)?.Value, out var sessionId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, SessionGroupFor(sessionId));
        }
        await base.OnConnectedAsync();
    }
}

/// <summary>Avisa al grupo del vendedor que una venta recibió un pago (la vista confirma con <c>GET /api/sales/{id}</c>).</summary>
public sealed class SignalRSaleNotifier(IHubContext<SalesHub> hub) : ISaleNotifier
{
    public Task PaymentReceivedAsync(int merchantId, int saleId, CancellationToken cancellationToken = default) =>
        hub.Clients.Group(SalesHub.GroupFor(merchantId))
            .SendAsync(ISaleNotifier.PaymentReceivedEvent, new { saleId }, cancellationToken);
}
