using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Local133.Application.Notifications.Push;
using Local133.Infrastructure.Notifications.Push;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WireMock;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace Local133.IntegrationTests.Push;

/// <summary>
/// <see cref="IWebPushTransport"/> real (<c>Lib.Net.Http.WebPush</c>, 9.1) contra un servicio de push simulado con
/// WireMock: VAPID, encabezados, cifrado <c>aes128gcm</c> que el «navegador» de la prueba sabe descifrar, y la
/// traducción de cada respuesta. Sin SQL Server ni red: corre en CI.
/// </summary>
public sealed class WebPushTransportTests : IDisposable
{
    private const string PushPath = "/wpush/v2/suscripcion-de-prueba";

    private readonly WireMockServer _server = WireMockServer.Start();
    private readonly ECDiffieHellman _browserKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
    private readonly byte[] _authSecret = RandomNumberGenerator.GetBytes(16);
    private readonly string _vapidPublicKey;
    private readonly ServiceProvider _services;

    public WebPushTransportTests()
    {
        using var vapid = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = vapid.ExportParameters(includePrivateParameters: true);
        _vapidPublicKey = Base64Url.EncodeToString(Uncompressed(parameters.Q));

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WebPush:PublicKey"] = _vapidPublicKey,
            ["WebPush:PrivateKey"] = Base64Url.EncodeToString(parameters.D!),
            ["WebPush:Subject"] = "mailto:pruebas@local133.com.mx",
        }).Build();

        _services = new ServiceCollection().AddLogging().AddWebPush(configuration).BuildServiceProvider();
    }

    public void Dispose()
    {
        _services.Dispose();
        _browserKey.Dispose();
        _server.Stop();
        _server.Dispose();
    }

    private IWebPushTransport Transport => _services.GetRequiredService<IWebPushTransport>();

    private PushTarget Target => new(
        _server.Url + PushPath,
        Base64Url.EncodeToString(Uncompressed(_browserKey.ExportParameters(false).Q)),
        Base64Url.EncodeToString(_authSecret));

    private void Respond(int status) =>
        _server.Given(Request.Create().WithPath(PushPath).UsingPost()).RespondWith(Response.Create().WithStatusCode(status));

    private IRequestMessage SingleRequest() =>
        Assert.Single(_server.LogEntries).RequestMessage ?? throw new InvalidOperationException("Entrada sin petición.");

    [Fact]
    public async Task Entrega_cifrada_con_VAPID_y_los_encabezados_del_mensaje()
    {
        Respond(201);
        var message = new PushMessage("Recibiste $150.00", "Venta #123 · Cobró Juan", "/app/ventas/123", "sale-123",
            PushUrgency.High, TimeSpan.FromHours(1));

        var outcome = await Transport.SendAsync(Target, message);

        Assert.Equal(PushDeliveryOutcome.Delivered, outcome);
        var request = SingleRequest();
        Assert.Equal("aes128gcm", Header(request, "Content-Encoding"));
        Assert.Equal("3600", Header(request, "TTL"));
        Assert.Equal("high", Header(request, "Urgency"));
        var authorization = Header(request, "Authorization");
        Assert.StartsWith("vapid t=", authorization, StringComparison.Ordinal);
        Assert.Contains($"k={_vapidPublicKey}", authorization, StringComparison.Ordinal);

        // El navegador descifra exactamente el JSON que lee el service worker.
        using var json = JsonDocument.Parse(Decrypt(request.BodyAsBytes!));
        Assert.Equal("Recibiste $150.00", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("Venta #123 · Cobró Juan", json.RootElement.GetProperty("body").GetString());
        Assert.Equal("/app/ventas/123", json.RootElement.GetProperty("url").GetString());
        Assert.Equal("sale-123", json.RootElement.GetProperty("tag").GetString());
        Assert.Equal(4, json.RootElement.EnumerateObject().Count());
    }

    [Fact]
    public async Task Sin_urgencia_ni_vigencia_usa_normal_y_24_horas()
    {
        Respond(201);

        await Transport.SendAsync(Target, new PushMessage("Local133", "Aviso", "/app", "prueba"));

        var request = SingleRequest();
        Assert.Equal("86400", Header(request, "TTL"));
        // «normal» es el valor por defecto del protocolo (RFC 8030): la librería no manda el encabezado.
        Assert.False(request.Headers!.ContainsKey("Urgency"));
    }

    [Theory]
    [InlineData(404, PushDeliveryOutcome.Gone)]
    [InlineData(410, PushDeliveryOutcome.Gone)]
    [InlineData(400, PushDeliveryOutcome.Failed)]
    [InlineData(403, PushDeliveryOutcome.Failed)]
    [InlineData(429, PushDeliveryOutcome.Failed)]
    [InlineData(500, PushDeliveryOutcome.Failed)]
    [InlineData(503, PushDeliveryOutcome.Failed)]
    public async Task Traduce_la_respuesta_del_servicio(int status, PushDeliveryOutcome expected)
    {
        Respond(status);

        var outcome = await Transport.SendAsync(Target, new PushMessage("Local133", "Aviso", "/app", "prueba"));

        Assert.Equal(expected, outcome);
        // Sin reintentos: un POST repetido duplicaría la notificación.
        Assert.Single(_server.LogEntries);
    }

    private static string Header(IRequestMessage request, string name)
    {
        Assert.True(request.Headers!.TryGetValue(name, out var values), $"Falta el encabezado {name}.");
        return Assert.Single(values);
    }

    private static byte[] Uncompressed(ECPoint point) => [0x04, .. point.X!, .. point.Y!];

    /// <summary>Lo que hace el navegador (RFC 8291 + RFC 8188, un solo registro).</summary>
    private string Decrypt(byte[] body)
    {
        var salt = body[..16];
        var recordSize = BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(16, 4));
        Assert.True(recordSize >= 18);
        int keyIdLength = body[20];
        var serverPublic = body.AsSpan(21, keyIdLength).ToArray();
        var cipherText = body[(21 + keyIdLength)..];

        using var server = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = serverPublic[1..33], Y = serverPublic[33..65] },
        });
        var sharedSecret = _browserKey.DeriveRawSecretAgreement(server.PublicKey);
        var browserPublic = Uncompressed(_browserKey.ExportParameters(false).Q);

        byte[] keyInfo = [.. "WebPush: info\0"u8, .. browserPublic, .. serverPublic];
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, 32, _authSecret, keyInfo);
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
        var key = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, "Content-Encoding: nonce\0"u8.ToArray());

        var plain = new byte[cipherText.Length - 16];
        using (var aes = new AesGcm(key, 16))
        {
            aes.Decrypt(nonce, cipherText[..^16], cipherText[^16..], plain);
        }

        // Relleno: el último registro termina en 0x02 seguido de ceros.
        var end = Array.LastIndexOf(plain, (byte)0x02);
        Assert.True(end >= 0, "Falta el delimitador del último registro.");
        return Encoding.UTF8.GetString(plain, 0, end);
    }
}
