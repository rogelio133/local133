using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Local133.Web.Hosting;

/// <summary>Límite por usuario de «Enviar aviso de prueba» (9.1). Sección <c>RateLimiting</c>.</summary>
public sealed class PushTestRateLimitOptions
{
    public int PushTestPermitLimit { get; set; } = 5;

    public int PushTestWindowSeconds { get; set; } = 60;
}

/// <summary>
/// <c>POST /api/push/prueba</c>: ventana deslizante por usuario, en memoria de cada instancia. El 429, su
/// <c>Retry-After</c> y el <c>no-store</c> los pone la configuración común de <see cref="WaitlistRateLimit"/>.
/// </summary>
public static class PushTestRateLimit
{
    public const string PolicyName = "aviso-de-prueba";

    public static IServiceCollection AddPushTestRateLimit(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PushTestRateLimitOptions>(configuration.GetSection(WaitlistRateLimitOptions.SectionName));
        services.AddRateLimiter(limiter => limiter.AddPolicy(PolicyName, context =>
        {
            var options = context.RequestServices.GetRequiredService<IOptions<PushTestRateLimitOptions>>().Value;
            var user = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonimo";
            return RateLimitPartition.GetSlidingWindowLimiter($"{PolicyName}:{user}", _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, options.PushTestPermitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, options.PushTestWindowSeconds)),
                SegmentsPerWindow = 6,
                QueueLimit = 0,
            });
        }));
        return services;
    }
}
