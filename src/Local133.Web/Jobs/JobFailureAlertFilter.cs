using Hangfire.Common;
using Hangfire.States;
using Hangfire.Storage;
using Local133.Application.Admin.Alerts;

namespace Local133.Web.Jobs;

/// <summary>
/// Filtro global de Hangfire (A5 de la 9.3): cuando un job entra a <see cref="FailedState"/>, levanta «Falló el job
/// {nombre}» para los admins (push y correo, una por job cada hora). Nunca lanza: una alerta que no sale no puede
/// estorbar a Hangfire.
/// </summary>
public sealed class JobFailureAlertFilter(IServiceScopeFactory scopes, TimeProvider clock, ILogger<JobFailureAlertFilter> logger)
    : IApplyStateFilter
{
    /// <summary>Parámetro que Hangfire pone a las corridas de un job recurrente (su id, serializado como JSON).</summary>
    public const string RecurringJobIdParameter = "RecurringJobId";

    public void OnStateApplied(ApplyStateContext context, IWriteOnlyTransaction transaction)
    {
        if (context.NewState is not FailedState failed)
        {
            return;
        }

        try
        {
            var name = JobNameOf(context.BackgroundJob?.ParametersSnapshot, context.BackgroundJob?.Job)
                ?? JobNameFromConnection(context);
            // Hangfire llama a los filtros de forma síncrona y dentro de su transacción de estado.
            NotifyFailedAsync(name, failed.Exception).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo levantar la alerta del job fallido {JobId}", context.BackgroundJob?.Id);
        }
    }

    public void OnStateUnapplied(ApplyStateContext context, IWriteOnlyTransaction transaction)
    {
    }

    /// <summary>Guarda la alerta A5 (push y correo a los admins). Público para las pruebas.</summary>
    public async Task<AdminAlertResult> NotifyFailedAsync(string jobName, Exception? exception)
    {
        await using var scope = scopes.CreateAsyncScope();
        var alerts = scope.ServiceProvider.GetRequiredService<IAdminAlerts>();
        return await alerts.RaiseAsync(AdminAlertMessages.JobFailed(
            jobName, exception?.GetType().Name, exception?.Message, clock.GetUtcNow()));
    }

    /// <summary>
    /// El id del job recurrente (<c>conciliar-pagos</c>) si la corrida lo trae; si no, el tipo de la clase del job;
    /// <c>null</c> si no hay ninguno.
    /// </summary>
    public static string? JobNameOf(IReadOnlyDictionary<string, string>? parameters, Job? job)
    {
        if (parameters is not null
            && parameters.TryGetValue(RecurringJobIdParameter, out var raw)
            && RecurringJobIdFrom(raw) is { } recurringJobId)
        {
            return recurringJobId;
        }

        return job?.Type?.Name;
    }

    /// <summary>El valor viene como JSON (<c>"conciliar-pagos"</c>); uno sin comillas se toma tal cual.</summary>
    public static string? RecurringJobIdFrom(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string? value;
        try
        {
            value = SerializationHelper.Deserialize<string>(raw);
        }
        catch (Exception)
        {
            value = raw.Trim().Trim('"');
        }

        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private string JobNameFromConnection(ApplyStateContext context)
    {
        try
        {
            var raw = context.BackgroundJob is { Id: { } id } ? context.Connection?.GetJobParameter(id, RecurringJobIdParameter) : null;
            return RecurringJobIdFrom(raw) ?? "desconocido";
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo leer el nombre del job fallido {JobId}", context.BackgroundJob?.Id);
            return "desconocido";
        }
    }
}
