using Local133.Application.Auth;

namespace Local133.Web.Identity;

/// <summary>
/// Políticas del área del vendedor (8.2). Las dos exigen el claim del negocio
/// (<see cref="AppClaimTypes.MerchantId"/>): un vendedor adicional desactivado no lo recibe y queda fuera.
/// <list type="bullet">
/// <item><see cref="MerchantArea"/>: dueño o vendedor adicional (Cobrar, Ventas, Inicio, Más, la API de ventas y el hub).</item>
/// <item><see cref="MerchantOwner"/>: solo el dueño (cuenta bancaria, plan, Mi información, productos, catálogo en
/// línea, Invita y gana, Excel y los cargos de la suscripción).</item>
/// <item><see cref="PushSubscriber"/>: dueño, vendedor adicional o admin (la API de notificaciones push, 9.1).</item>
/// </list>
/// La política va en el controlador o en la acción; esconder el botón nunca basta.
/// </summary>
public static class AuthorizationPolicies
{
    public const string MerchantArea = nameof(MerchantArea);

    public const string MerchantOwner = nameof(MerchantOwner);

    public const string PushSubscriber = nameof(PushSubscriber);

    public static IServiceCollection AddAppAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(MerchantArea, policy => policy
                .RequireRole(Roles.Merchant, Roles.Seller)
                .RequireClaim(AppClaimTypes.MerchantId))
            .AddPolicy(MerchantOwner, policy => policy
                .RequireRole(Roles.Merchant)
                .RequireClaim(AppClaimTypes.MerchantId))
            // El dispositivo es de la persona, no del negocio: el admin también se suscribe (su pantalla llega en la 9.3).
            .AddPolicy(PushSubscriber, policy => policy
                .RequireRole(Roles.Merchant, Roles.Seller, Roles.Admin)
                .RequireClaim(AppClaimTypes.SessionId));
        return services;
    }
}
