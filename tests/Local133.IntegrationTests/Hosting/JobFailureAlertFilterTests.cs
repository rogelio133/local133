using Hangfire.Common;
using Local133.Infrastructure.Jobs;
using Local133.Web.Jobs;

namespace Local133.IntegrationTests.Hosting;

/// <summary>
/// Nombre del job en la alerta A5 (9.3): el id del job recurrente que Hangfire guarda como parámetro de cada corrida.
/// Sin SQL Server: corre en CI. El envío de la alerta está en <c>Admin/AdminAlertsTests</c>.
/// </summary>
public class JobFailureAlertFilterTests
{
    private static readonly Job SampleJob = Job.FromExpression<SaleExpirationJob>(j => j.RunAsync(CancellationToken.None));

    [Fact]
    public void Toma_el_id_del_job_recurrente_serializado()
    {
        var parameters = new Dictionary<string, string> { [JobFailureAlertFilter.RecurringJobIdParameter] = "\"conciliar-pagos\"" };

        Assert.Equal("conciliar-pagos", JobFailureAlertFilter.JobNameOf(parameters, SampleJob));
    }

    [Fact]
    public void Acepta_el_id_sin_comillas()
    {
        Assert.Equal("expirar-ventas", JobFailureAlertFilter.RecurringJobIdFrom("expirar-ventas"));
    }

    [Fact]
    public void Sin_id_usa_el_nombre_de_la_clase_del_job()
    {
        Assert.Equal(nameof(SaleExpirationJob), JobFailureAlertFilter.JobNameOf(new Dictionary<string, string>(), SampleJob));
        Assert.Equal(nameof(SaleExpirationJob), JobFailureAlertFilter.JobNameOf(null, SampleJob));
    }

    [Fact]
    public void Sin_id_ni_job_no_hay_nombre()
    {
        Assert.Null(JobFailureAlertFilter.JobNameOf(null, null));
        Assert.Null(JobFailureAlertFilter.RecurringJobIdFrom(" "));
    }
}
