using Local133.Application.Admin.Alerts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Local133.Infrastructure.Admin.Alerts;

/// <summary>
/// Revisa las señales en memoria contra los umbrales y levanta A1 (Pey rechazó la API key), A3 (Pey no responde) y A2
/// (firmas inválidas). La llave por hora (P6) evita repetirlas en cada vuelta. Público para que las pruebas lo llamen.
/// </summary>
public sealed class OperationSignalsCheck(
    IOperationSignals signals,
    IAdminAlerts alerts,
    IOptionsMonitor<AdminAlertOptions> options,
    TimeProvider clock)
{
    /// <summary>Regresa cuántas alertas nuevas se guardaron.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.CurrentValue;
        var now = clock.GetUtcNow();
        var unavailableWindow = Math.Max(1, settings.PeyUnavailableWindowMinutes);
        var signatureWindow = Math.Max(1, settings.InvalidSignatureWindowMinutes);
        var counts = signals.CountsSince(
            now,
            TimeSpan.FromMinutes(Math.Max(1, settings.PeyAuthWindowMinutes)),
            TimeSpan.FromMinutes(unavailableWindow),
            TimeSpan.FromMinutes(signatureWindow));

        var raised = 0;
        if (counts.PeyAuthenticationFailures > 0)
        {
            raised += await RaiseAsync(AdminAlertMessages.PeyAuthentication(counts.PeyAuthenticationFailures, now), cancellationToken);
        }

        if (counts.PeyUnavailable >= Math.Max(1, settings.PeyUnavailableThreshold))
        {
            raised += await RaiseAsync(AdminAlertMessages.PeyUnavailable(counts.PeyUnavailable, unavailableWindow, now), cancellationToken);
        }

        if (counts.InvalidSignatures >= Math.Max(1, settings.InvalidSignatureThreshold))
        {
            raised += await RaiseAsync(AdminAlertMessages.WebhookSignatures(counts.InvalidSignatures, signatureWindow, now), cancellationToken);
        }

        return raised;
    }

    private async Task<int> RaiseAsync(AdminAlertRequest request, CancellationToken cancellationToken) =>
        await alerts.RaiseAsync(request, cancellationToken) is AdminAlertResult.Created ? 1 : 0;
}

/// <summary>Corre <see cref="OperationSignalsCheck"/> cada <c>AdminAlerts:MonitorIntervalSeconds</c>. Nunca se cae.</summary>
internal sealed class OperationSignalsMonitor(
    IServiceScopeFactory scopes,
    IOptionsMonitor<AdminAlertOptions> options,
    ILogger<OperationSignalsMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.CurrentValue.MonitorEnabled)
        {
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Clamp(options.CurrentValue.MonitorIntervalSeconds, 5, 3600));
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<OperationSignalsCheck>().RunAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Falló la revisión de las señales de operación");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // El sitio se está deteniendo.
        }
    }
}
