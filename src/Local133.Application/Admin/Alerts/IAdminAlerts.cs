using Local133.Domain.Alerts;

namespace Local133.Application.Admin.Alerts;

/// <summary>
/// Una alerta para los admins (9.3). <paramref name="Url"/> es relativa (<c>/admin/…</c>) y
/// <paramref name="DedupKey"/> sale de <see cref="AdminAlertKeys"/> (P6: una por tipo cada hora).
/// </summary>
public sealed record AdminAlertRequest(AdminAlertType Type, string Title, string Body, string Url, string DedupKey);

public abstract record AdminAlertResult
{
    private AdminAlertResult()
    {
    }

    /// <summary>Se guardó; <paramref name="EmailsSent"/> = correos que salieron (solo las críticas mandan correo).</summary>
    public sealed record Created(int AlertId, int EmailsSent) : AdminAlertResult;

    /// <summary>Ya había una con la misma llave: no se repite ni el push ni el correo.</summary>
    public sealed record AlreadyExists : AdminAlertResult;

    /// <summary>No se pudo guardar (p. ej. la base no responde): solo queda en el log.</summary>
    public sealed record Failed(string Reason) : AdminAlertResult;
}

/// <summary>
/// Alertas del admin (9.3): guarda la <c>AdminAlert</c> (idempotente por la llave), encola el push a todos los admins y,
/// si es crítica, manda el correo a todos los admins. <b>Nunca lanza</b>: la llaman el webhook, los jobs y el cliente de
/// Pey, y una alerta que no sale no puede tumbarlos.
/// </summary>
public interface IAdminAlerts
{
    Task<AdminAlertResult> RaiseAsync(AdminAlertRequest request, CancellationToken cancellationToken = default);
}
