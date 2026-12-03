namespace Local133.Application.Admin.Alerts;

/// <summary>
/// Señales en memoria de la salud de la operación (9.3, A1, A3 y firmas inválidas de A2). Las reporta el código que se
/// entera (el cliente de Pey, el endpoint del webhook) <b>sin tocar la base</b>; un monitor en segundo plano las revisa y
/// levanta las alertas. Son por proceso: con varias instancias, cada una cuenta lo suyo.
/// </summary>
public interface IOperationSignals
{
    /// <summary>Pey respondió 401/403 (la API key no sirve).</summary>
    void PeyAuthenticationFailed();

    /// <summary>Pey no respondió: red, tiempo agotado, 5xx o 429 después de los reintentos.</summary>
    void PeyUnavailable();

    /// <summary>El webhook de Pey rechazó una petición por firma inválida (401).</summary>
    void WebhookSignatureRejected();

    /// <summary>Cuántas hubo de cada una en su ventana, hasta <paramref name="now"/>.</summary>
    OperationSignalCounts CountsSince(
        DateTimeOffset now, TimeSpan peyAuthenticationWindow, TimeSpan peyUnavailableWindow, TimeSpan signatureWindow);
}

public sealed record OperationSignalCounts(int PeyAuthenticationFailures, int PeyUnavailable, int InvalidSignatures);
