namespace Local133.Infrastructure.Admin.Alerts;

/// <summary>
/// Umbrales de las alertas críticas del admin (9.3, sección <c>AdminAlerts</c>). Los valores por defecto son los del
/// diseño; se cambian por configuración (App Settings: <c>AdminAlerts__FailedWebhookThreshold</c>…), sin pantalla.
/// </summary>
public sealed class AdminAlertOptions
{
    public const string SectionName = "AdminAlerts";

    /// <summary>Corre el monitor de señales en memoria (A1, A3, firmas). Las pruebas lo apagan y lo llaman directo.</summary>
    public bool MonitorEnabled { get; set; } = true;

    /// <summary>Cada cuánto revisa el monitor las señales.</summary>
    public int MonitorIntervalSeconds { get; set; } = 60;

    /// <summary>A1: un solo 401/403 de Pey en esta ventana basta.</summary>
    public int PeyAuthWindowMinutes { get; set; } = 10;

    /// <summary>A3: fallas de «Pey no responde» en <see cref="PeyUnavailableWindowMinutes"/>.</summary>
    public int PeyUnavailableThreshold { get; set; } = 5;

    public int PeyUnavailableWindowMinutes { get; set; } = 10;

    /// <summary>A2: webhooks rechazados por firma en <see cref="InvalidSignatureWindowMinutes"/>.</summary>
    public int InvalidSignatureThreshold { get; set; } = 10;

    public int InvalidSignatureWindowMinutes { get; set; } = 15;

    /// <summary>A2: webhooks <c>Failed</c> recibidos en <see cref="FailedWebhookWindowMinutes"/>.</summary>
    public int FailedWebhookThreshold { get; set; } = 5;

    public int FailedWebhookWindowMinutes { get; set; } = 15;

    /// <summary>A2: horas sin ningún webhook mientras la conciliación sí registra pagos.</summary>
    public int MissingWebhooksHours { get; set; } = 3;
}
