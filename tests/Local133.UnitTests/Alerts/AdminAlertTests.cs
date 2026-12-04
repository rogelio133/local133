using Local133.Domain.Alerts;

namespace Local133.UnitTests.Alerts;

/// <summary>Alertas del admin (9.3): creación, topes, URL relativa, severidad y resolver.</summary>
public class AdminAlertTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Raise_guarda_los_datos_y_la_severidad_del_tipo()
    {
        var alert = AdminAlert.Raise(AdminAlertType.PeyAuthentication, " Pey rechazó la API key ", "Nadie puede cobrar.",
            "/admin/alertas", " pey-auth:2026120318 ", Now);

        Assert.Equal(AdminAlertType.PeyAuthentication, alert.Type);
        Assert.Equal(AdminAlertSeverity.Critical, alert.Severity);
        Assert.Equal("Pey rechazó la API key", alert.Title);
        Assert.Equal("Nadie puede cobrar.", alert.Body);
        Assert.Equal("/admin/alertas", alert.Url);
        Assert.Equal("pey-auth:2026120318", alert.DedupKey);
        Assert.Equal(Now, alert.CreatedAt);
        Assert.False(alert.IsResolved);
        Assert.Null(alert.EmailSentAt);
    }

    [Theory]
    [InlineData(AdminAlertType.PeyAuthentication)]
    [InlineData(AdminAlertType.WebhooksFailing)]
    [InlineData(AdminAlertType.WebhooksMissing)]
    [InlineData(AdminAlertType.WebhookSignatures)]
    [InlineData(AdminAlertType.PeyUnavailable)]
    [InlineData(AdminAlertType.UnmatchedPayment)]
    [InlineData(AdminAlertType.JobFailed)]
    public void Las_alertas_de_la_9_3_son_criticas(AdminAlertType type)
    {
        Assert.Equal(AdminAlertSeverity.Critical, AdminAlertTypes.SeverityOf(type));
    }

    [Fact]
    public void Recorta_titulo_y_cuerpo_largos_con_puntos_suspensivos()
    {
        var alert = AdminAlert.Raise(AdminAlertType.JobFailed, new string('t', 80), new string('b', 400),
            "/admin/alertas", "job:x:2026120318", Now);

        Assert.Equal(AdminAlert.TitleMaxLength, alert.Title.Length);
        Assert.EndsWith("…", alert.Title);
        Assert.Equal(AdminAlert.BodyMaxLength, alert.Body.Length);
        Assert.EndsWith("…", alert.Body);
    }

    [Fact]
    public void Sin_cuerpo_usa_el_titulo()
    {
        var alert = AdminAlert.Raise(AdminAlertType.JobFailed, "Falló el job", " ", "/admin/alertas", "job:x:1", Now);

        Assert.Equal("Falló el job", alert.Body);
    }

    [Theory]
    [InlineData("https://otro.mx/admin")]
    [InlineData("//otro.mx/admin")]
    [InlineData("admin/alertas")]
    [InlineData("/\\otro.mx")]
    public void La_url_debe_ser_relativa_al_sitio(string url)
    {
        Assert.Throws<ArgumentException>(() =>
            AdminAlert.Raise(AdminAlertType.JobFailed, "Falló", "x", url, "job:x:1", Now));
    }

    [Fact]
    public void Sin_llave_o_con_llave_demasiado_larga_no_se_crea()
    {
        Assert.Throws<ArgumentException>(() => AdminAlert.Raise(AdminAlertType.JobFailed, "Falló", "x", "/admin", " ", Now));
        Assert.Throws<ArgumentException>(() =>
            AdminAlert.Raise(AdminAlertType.JobFailed, "Falló", "x", "/admin", new string('k', AdminAlert.DedupKeyMaxLength + 1), Now));
    }

    [Fact]
    public void Resolve_es_idempotente()
    {
        var alert = AdminAlert.Raise(AdminAlertType.PeyUnavailable, "Pey no responde", "x", "/admin/alertas", "pey-down:1", Now);

        Assert.True(alert.Resolve("admin-1", Now.AddMinutes(5)));
        Assert.False(alert.Resolve("admin-2", Now.AddMinutes(9)));

        Assert.True(alert.IsResolved);
        Assert.Equal(Now.AddMinutes(5), alert.ResolvedAt);
        Assert.Equal("admin-1", alert.ResolvedByUserId);
    }

    [Fact]
    public void MarkEmailSent_conserva_el_primer_envio()
    {
        var alert = AdminAlert.Raise(AdminAlertType.PeyUnavailable, "Pey no responde", "x", "/admin/alertas", "pey-down:1", Now);

        alert.MarkEmailSent(Now);
        alert.MarkEmailSent(Now.AddMinutes(1));

        Assert.Equal(Now, alert.EmailSentAt);
    }

    [Theory]
    [InlineData(AdminAlertType.SubscriptionPaid)]
    [InlineData(AdminAlertType.WaitlistJoined)]
    [InlineData(AdminAlertType.MerchantSignedUp)]
    [InlineData(AdminAlertType.DailySummary)]
    [InlineData(AdminAlertType.PlansExpired)]
    public void Las_informativas_de_la_9_6_son_de_operacion_y_nacen_cerradas(AdminAlertType type)
    {
        var alert = AdminAlert.Raise(type, "Aviso", "Cuerpo", "/admin/tablero", $"k:{type}", Now);

        Assert.Equal(AdminAlertSeverity.Operation, alert.Severity);
        Assert.True(alert.IsInformational);
        Assert.True(alert.IsResolved);
        Assert.Equal(Now, alert.ResolvedAt);
        Assert.Null(alert.ResolvedByUserId);
        // Ya cerrada: «resolver» no cambia nada.
        Assert.False(alert.Resolve("admin-1", Now.AddHours(1)));
    }

    [Theory]
    [InlineData(AdminAlertType.BankAccountError)]
    [InlineData(AdminAlertType.UnmatchedPayment)]
    public void Las_que_piden_algo_al_admin_nacen_abiertas(AdminAlertType type)
    {
        var alert = AdminAlert.Raise(type, "Aviso", "Cuerpo", "/admin/alertas", $"k:{type}", Now);

        Assert.False(alert.IsInformational);
        Assert.False(alert.IsResolved);
    }
}
