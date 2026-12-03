using Local133.Application.Admin.Alerts;
using Local133.Application.Payments;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace Local133.IntegrationTests.Pey;

/// <summary>
/// Señales de las alertas del admin (9.3) que reporta <c>PeyClient</c>: 401/403 ⇒ A1, «no responde» ⇒ A3. Sin SQL
/// Server: corre en CI.
/// </summary>
public sealed class PeyHealthSignalsTests : IDisposable
{
    private const string Account = "01JBAV";

    private readonly PeyFixture _pey = new();

    public void Dispose() => _pey.Dispose();

    private void Respond(string method, string path, int status, string body) =>
        _pey.Server
            .Given(Request.Create().WithPath(path).UsingMethod(method))
            .RespondWith(Response.Create().WithStatusCode(status).WithHeader("Content-Type", "application/json").WithBody(body));

    [Theory]
    [InlineData(401, "AUTH_ERROR")]
    [InlineData(403, "FORBIDDEN")]
    public async Task Rechazo_de_la_api_key_cuenta_como_falla_de_autenticacion(int status, string type)
    {
        Respond("POST", "/codi/qr", status, $$$"""{"error":{"message":"no","type":"{{{type}}}"}}""");

        await Assert.ThrowsAsync<PaymentGatewayAuthenticationException>(
            () => _pey.Gateway.CreateCodiQrAsync(new CreateCodiQrRequest(10, 600, Account)));

        var counts = _pey.SignalCounts();
        Assert.Equal(1, counts.PeyAuthenticationFailures);
        Assert.Equal(0, counts.PeyUnavailable);
    }

    [Fact]
    public async Task Un_503_despues_de_los_reintentos_cuenta_una_vez_como_no_disponible()
    {
        Respond("POST", "/codi/qr", 503, """{"error":{"type":"SERVICE_UNAVAILABLE"}}""");

        await Assert.ThrowsAsync<PaymentGatewayUnavailableException>(
            () => _pey.Gateway.CreateCodiQrAsync(new CreateCodiQrRequest(10, 600, Account)));

        Assert.True(_pey.Requests.Count > 1); // se reintentó
        var counts = _pey.SignalCounts();
        Assert.Equal(1, counts.PeyUnavailable);
        Assert.Equal(0, counts.PeyAuthenticationFailures);
    }

    [Fact]
    public async Task Un_tiempo_agotado_cuenta_como_no_disponible()
    {
        using var pey = new PeyFixture(attemptTimeout: TimeSpan.FromMilliseconds(300));
        pey.Server.Given(Request.Create().WithPath("/codi/qr").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(201).WithBody("""{"id":"IDC","qrString":"x"}""").WithDelay(TimeSpan.FromSeconds(1)));

        await Assert.ThrowsAsync<PaymentGatewayUnavailableException>(
            () => pey.Gateway.CreateCodiQrAsync(new CreateCodiQrRequest(10, 600, Account)));

        Assert.Equal(1, pey.SignalCounts().PeyUnavailable);
    }

    [Theory]
    [InlineData(400, """{"error":{"message":"mal","type":"REQUEST_PARSING_ERROR"}}""")]
    [InlineData(404, """{"error":{"message":"no","type":"NOT_FOUND"}}""")]
    public async Task Otros_errores_no_cuentan(int status, string body)
    {
        Respond("GET", "/bank-account/X", status, body);

        await Assert.ThrowsAnyAsync<PaymentGatewayException>(() => _pey.Gateway.GetBankAccountAsync("X"));

        Assert.Equal(new OperationSignalCounts(0, 0, 0), _pey.SignalCounts());
    }

    [Fact]
    public async Task Sin_api_key_no_cuenta_como_rechazo_de_pey()
    {
        using var pey = new PeyFixture(apiKey: null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => pey.Gateway.GetBankAccountAsync("X"));

        Assert.Equal(new OperationSignalCounts(0, 0, 0), pey.SignalCounts());
    }
}
