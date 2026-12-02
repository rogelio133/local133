using System.Globalization;
using System.Security.Claims;
using Local133.Application.Auth;
using Local133.Application.Sales;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Local133.Web.Hubs;

/// <summary>
/// Tiempo real del vendedor (<c>/hubs/ventas</c>). El dueño entra al grupo de su negocio (claim
/// <see cref="AppClaimTypes.MerchantId"/>) y recibe <see cref="ISaleNotifier.PaymentReceivedEvent"/> de todas sus ventas;
/// el vendedor adicional (8.5) entra solo al suyo (claim <see cref="AppClaimTypes.MemberId"/>) y recibe solo los pagos
/// de lo que él cobró. Los dos entran también al grupo de su sesión (8.1, sesión única) para recibir
/// <see cref="SessionEndedEvent"/> cuando el mismo usuario inicia sesión en otro dispositivo. La sesión ya se validó con
/// la cookie en la petición del hub (negociación, conexión y cada long poll), así que aquí no se vuelve a consultar. El
/// cliente no invoca nada: solo escucha.
/// </summary>
[Authorize(Policy = AuthorizationPolicies.MerchantArea)]
public sealed class SalesHub : Hub
{
    public const string Path = "/hubs/ventas";

    /// <summary>Evento a la sesión anterior cuando el usuario inicia sesión en otro dispositivo (sin datos).</summary>
    public const string SessionEndedEvent = "SessionEnded";

    public static string GroupFor(int merchantId) => $"merchant-{merchantId.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Grupo de un vendedor adicional (<c>MerchantMember.Id</c>, 8.5).</summary>
    public static string MemberGroupFor(int memberId) => $"member-{memberId.ToString(CultureInfo.InvariantCulture)}";

    public static string SessionGroupFor(Guid sessionId) => $"session-{sessionId:N}";

    public override async Task OnConnectedAsync()
    {
        var group = GroupOf(Context.User);
        if (group is null)
        {
            // Falla cerrada, como HttpTenantContext: sin negocio (o sin miembro) no hay grupo.
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        if (Guid.TryParse(Context.User?.FindFirst(AppClaimTypes.SessionId)?.Value, out var sessionId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, SessionGroupFor(sessionId));
        }
        await base.OnConnectedAsync();
    }

    /// <summary>
    /// Vendedor adicional ⇒ su grupo de miembro (nunca el del negocio: no ve los cobros de los demás); dueño ⇒ el del
    /// negocio. Sin el claim que toca, <c>null</c>.
    /// </summary>
    private static string? GroupOf(ClaimsPrincipal? user)
    {
        if (user is null || !TryParseClaim(user, AppClaimTypes.MerchantId, out var merchantId))
        {
            return null;
        }

        if (user.IsInRole(Roles.Seller))
        {
            return TryParseClaim(user, AppClaimTypes.MemberId, out var memberId) ? MemberGroupFor(memberId) : null;
        }

        return GroupFor(merchantId);
    }

    private static bool TryParseClaim(ClaimsPrincipal user, string type, out int value) =>
        int.TryParse(user.FindFirst(type)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}

/// <summary>
/// Avisa que una venta recibió un pago (la vista confirma con <c>GET /api/sales/{id}</c>): al grupo del negocio (el
/// dueño) y, si la cobró un vendedor adicional, también al suyo.
/// </summary>
public sealed class SignalRSaleNotifier(IHubContext<SalesHub> hub) : ISaleNotifier
{
    public Task PaymentReceivedAsync(int merchantId, int saleId, int? sellerMemberId, CancellationToken cancellationToken = default)
    {
        var groups = sellerMemberId is { } memberId
            ? new[] { SalesHub.GroupFor(merchantId), SalesHub.MemberGroupFor(memberId) }
            : [SalesHub.GroupFor(merchantId)];
        return hub.Clients.Groups(groups).SendAsync(ISaleNotifier.PaymentReceivedEvent, new { saleId }, cancellationToken);
    }
}
