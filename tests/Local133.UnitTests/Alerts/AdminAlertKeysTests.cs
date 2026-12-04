using Local133.Domain.Alerts;

namespace Local133.UnitTests.Alerts;

/// <summary>Agrupación de las alertas del admin (P6, 9.3): una por tipo cada hora; el pago sin venta, una por pago.</summary>
public class AdminAlertKeysTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 18, 5, 0, TimeSpan.Zero);

    [Fact]
    public void El_bloque_es_la_hora_utc()
    {
        Assert.Equal("2026120318", AdminAlertKeys.HourBlock(Now));
        // 12:05 en México (UTC-6) es la misma hora UTC.
        Assert.Equal("2026120318", AdminAlertKeys.HourBlock(new DateTimeOffset(2026, 12, 3, 12, 5, 0, TimeSpan.FromHours(-6))));
    }

    [Fact]
    public void En_la_misma_hora_la_llave_se_repite_y_en_la_siguiente_cambia()
    {
        Assert.Equal(AdminAlertKeys.PeyUnavailable(Now), AdminAlertKeys.PeyUnavailable(Now.AddMinutes(54)));
        Assert.NotEqual(AdminAlertKeys.PeyUnavailable(Now), AdminAlertKeys.PeyUnavailable(Now.AddMinutes(55)));
    }

    [Fact]
    public void Cada_tipo_tiene_su_propia_llave()
    {
        var keys = new[]
        {
            AdminAlertKeys.PeyAuthentication(Now),
            AdminAlertKeys.PeyUnavailable(Now),
            AdminAlertKeys.WebhooksFailing(Now),
            AdminAlertKeys.WebhooksMissing(Now),
            AdminAlertKeys.WebhookSignatures(Now),
            AdminAlertKeys.JobFailed("conciliar-pagos", Now),
            AdminAlertKeys.JobFailed("expirar-ventas", Now),
        };

        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.Equal("job:conciliar-pagos:2026120318", keys[5]);
    }

    [Fact]
    public void El_pago_sin_venta_no_lleva_hora()
    {
        Assert.Equal("unmatched:01JABC", AdminAlertKeys.UnmatchedPayment(" 01JABC "));
    }

    [Fact]
    public void Un_nombre_de_job_largo_cabe_en_la_llave()
    {
        var key = AdminAlertKeys.JobFailed(new string('j', 400), Now);

        Assert.True(key.Length <= AdminAlert.DedupKeyMaxLength);
        Assert.EndsWith(":2026120318", key);
    }

    [Fact]
    public void La_cuenta_con_error_es_una_por_cuenta_y_dia()
    {
        var day = new DateOnly(2026, 12, 3);

        Assert.Equal("bank-error:7:20261203", AdminAlertKeys.BankAccountError(7, day));
        Assert.NotEqual(AdminAlertKeys.BankAccountError(7, day), AdminAlertKeys.BankAccountError(8, day));
        Assert.NotEqual(AdminAlertKeys.BankAccountError(7, day), AdminAlertKeys.BankAccountError(7, day.AddDays(1)));
    }

    [Fact]
    public void La_cuenta_con_error_es_de_operacion()
    {
        Assert.Equal(AdminAlertSeverity.Operation, AdminAlertTypes.SeverityOf(AdminAlertType.BankAccountError));
    }

    [Fact]
    public void Las_llaves_de_operacion_de_la_9_6()
    {
        var day = new DateOnly(2026, 12, 4);

        Assert.Equal("sub-paid:12", AdminAlertKeys.SubscriptionPaid(12));
        Assert.Equal("waitlist:3", AdminAlertKeys.WaitlistJoined(3));
        Assert.Equal("signup:45", AdminAlertKeys.MerchantSignedUp(45));
        Assert.Equal("admin-summary:2026-12-04", AdminAlertKeys.DailySummary(day));
        Assert.Equal("expired-today:2026-12-04", AdminAlertKeys.PlansExpired(day));
        Assert.NotEqual(AdminAlertKeys.DailySummary(day), AdminAlertKeys.DailySummary(day.AddDays(1)));
    }
}
