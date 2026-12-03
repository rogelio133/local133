using Local133.Application.Notifications.Push;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Local133.Infrastructure.Notifications.Push;

public static class WebPushServiceCollectionExtensions
{
    /// <summary>
    /// Notificaciones push (9.1): llaves VAPID de <c>WebPush</c>, cola en memoria con su despachador en segundo plano,
    /// envío con <c>Lib.Net.Http.WebPush</c> y altas/bajas de dispositivos. Sin llaves, todo se registra igual y
    /// <see cref="IPushSender"/> no manda nada.
    /// </summary>
    public static IServiceCollection AddWebPush(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<WebPushOptions>(configuration.GetSection(WebPushOptions.SectionName));

        services.AddSingleton<PushQueue>();
        services.AddSingleton<IPushSender, QueuedPushSender>();
        services.AddHostedService<PushDispatcher>();
        services.AddScoped<PushDelivery>();
        services.AddScoped<IPushSubscriptions, PushSubscriptions>();

        // Sin AddStandardResilienceHandler: un POST repetido duplicaría la notificación y el aviso viejo ya no sirve.
        services.AddHttpClient<IWebPushTransport, LibWebPushTransport>((sp, http) =>
            http.Timeout = sp.GetRequiredService<IOptions<WebPushOptions>>().Value.Timeout);

        return services;
    }
}
