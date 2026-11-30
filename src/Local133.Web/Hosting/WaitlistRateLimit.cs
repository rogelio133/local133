using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Local133.Web.Hosting;

/// <summary>Límite por IP del <c>POST /lista-de-espera</c> (7.1). Sección <c>RateLimiting</c>.</summary>
public sealed class WaitlistRateLimitOptions
{
    public const string SectionName = "RateLimiting";

    public int WaitlistPermitLimit { get; set; } = 5;

    public int WaitlistWindowSeconds { get; set; } = 600;
}

/// <summary>
/// Límite por IP del portal (como <c>PublicPagesRateLimit</c> de la portada): ventana deslizante sin cola, en memoria de
/// cada instancia. La IP es <c>RemoteIpAddress</c>, ya corregida por <c>ForwardedHeadersSetup</c>. Al pasarse responde
/// 429 con <c>Retry-After</c> y sin cuerpo: <c>UseStatusCodePagesWithReExecute</c> pinta la vista amable
/// (<c>/error/429</c>).
/// </summary>
public static class WaitlistRateLimit
{
    public const string PolicyName = "lista-de-espera";
    private const int SegmentsPerWindow = 6;

    public static IServiceCollection AddWaitlistRateLimit(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<WaitlistRateLimitOptions>(configuration.GetSection(WaitlistRateLimitOptions.SectionName));
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(PolicyName, context =>
            {
                var options = context.RequestServices.GetRequiredService<IOptions<WaitlistRateLimitOptions>>().Value;
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
                return RateLimitPartition.GetSlidingWindowLimiter($"{PolicyName}:{ip}", _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, options.WaitlistPermitLimit),
                    Window = TimeSpan.FromSeconds(Math.Max(1, options.WaitlistWindowSeconds)),
                    SegmentsPerWindow = SegmentsPerWindow,
                    QueueLimit = 0,
                });
            });
            limiter.OnRejected = (rejected, _) =>
            {
                var response = rejected.HttpContext.Response;
                if (!rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    var options = rejected.HttpContext.RequestServices.GetRequiredService<IOptions<WaitlistRateLimitOptions>>().Value;
                    retryAfter = TimeSpan.FromSeconds(Math.Max(1, options.WaitlistWindowSeconds) / (double)SegmentsPerWindow);
                }

                response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                response.Headers.CacheControl = "no-store";
                return ValueTask.CompletedTask;
            };
        });
        return services;
    }
}
