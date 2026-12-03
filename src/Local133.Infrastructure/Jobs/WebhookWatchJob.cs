using Local133.Application.Admin.Alerts;
using Local133.Domain.Webhooks;
using Local133.Infrastructure.Admin.Alerts;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Local133.Infrastructure.Jobs;

/// <summary>
/// Vigila los webhooks de Pey (Hangfire, cada 15 min; A2 de la 9.3): muchos <see cref="WebhookEventStatus.Failed"/> en
/// poco tiempo, o ningún webhook en horas mientras la conciliación sí registra pagos. Las firmas inválidas no pasan por
/// la base: las cuenta <see cref="IOperationSignals"/> y las revisa <see cref="OperationSignalsCheck"/>.
/// </summary>
public sealed class WebhookWatchJob(
    AppDbContext db,
    IAdminAlerts alerts,
    IOptionsMonitor<AdminAlertOptions> options,
    TimeProvider clock)
{
    public const string RecurringJobId = "vigilar-webhooks";

    public const string Cron = "*/15 * * * *";

    /// <returns>Alertas nuevas.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var settings = options.CurrentValue;
        var now = clock.GetUtcNow();
        var raised = 0;

        var failedWindow = Math.Max(1, settings.FailedWebhookWindowMinutes);
        var failedSince = now.AddMinutes(-failedWindow);
        var failed = await db.WebhookEvents
            .CountAsync(e => e.Status == WebhookEventStatus.Failed && e.ReceivedAt > failedSince, cancellationToken);
        if (failed >= Math.Max(1, settings.FailedWebhookThreshold))
        {
            raised += await RaiseAsync(AdminAlertMessages.WebhooksFailing(failed, failedWindow, now), cancellationToken);
        }

        // Los pagos solo los crean el webhook y la conciliación: sin ningún webhook en la ventana, todo pago creado en
        // ella llegó por la conciliación (salvo un reproceso manual de un webhook viejo, que el admin ya sabe).
        var missingHours = Math.Max(1, settings.MissingWebhooksHours);
        var missingSince = now.AddHours(-missingHours);
        if (!await db.WebhookEvents.AnyAsync(e => e.ReceivedAt > missingSince, cancellationToken))
        {
            var reconciled = await db.Payments.IgnoreQueryFilters()
                .CountAsync(p => p.CreatedAt > missingSince, cancellationToken);
            if (reconciled > 0)
            {
                raised += await RaiseAsync(AdminAlertMessages.WebhooksMissing(missingHours, reconciled, now), cancellationToken);
            }
        }

        return raised;
    }

    private async Task<int> RaiseAsync(AdminAlertRequest request, CancellationToken cancellationToken) =>
        await alerts.RaiseAsync(request, cancellationToken) is AdminAlertResult.Created ? 1 : 0;
}
