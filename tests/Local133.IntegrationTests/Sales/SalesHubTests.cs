using System.Net;
using System.Text.Json;
using Local133.Application.Sales;
using Local133.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;

namespace Local133.IntegrationTests.Sales;

/// <summary>
/// Paso 2.5: tiempo real por SignalR (<c>/hubs/ventas</c>). Cliente real sobre TestServer (long polling con la cookie
/// de sesión): el vendedor recibe el aviso de su pago y otro vendedor no. 8.5: el dueño recibe los pagos de sus
/// vendedores adicionales; cada vendedor adicional, solo los suyos.
/// </summary>
public class SalesHubTests(Local133WebFactory factory) : SaleFlowTestBase(factory)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private const string JuanEmail = "cajero@prueba.mx";
    private const string AnaEmail = "cajera@prueba.mx";

    [Fact]
    public async Task El_vendedor_recibe_PaymentReceived_de_su_venta_y_otro_vendedor_no()
    {
        var (ownerClient, ownerCookies) = await SignedInAsync(Email);
        var sale = await ChargeAsync(ownerClient);
        var (_, otherCookies) = await SignedInAsync(OtherEmail);

        var ownerReceived = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var otherReceived = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var owner = await ConnectAsync(ownerCookies, ownerReceived);
        await using var other = await ConnectAsync(otherCookies, otherReceived);

        Assert.Equal("Processed", await WebhookStatusAsync(await PostWebhookAsync(QrPaymentBodyFor(sale))));

        Assert.Equal(sale.Id, await ownerReceived.Task.WaitAsync(Wait));
        // Damos tiempo a que llegara un aviso equivocado.
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.False(otherReceived.Task.IsCompleted);
    }

    [Fact]
    public async Task El_pago_de_un_vendedor_adicional_llega_al_dueno_y_a_el_pero_no_a_otro_vendedor_adicional()
    {
        // 8.5: el dueño está en merchant-{id}; cada vendedor adicional solo en member-{id}.
        var (_, ownerCookies) = await SignedInAsync(Email);
        var juanId = await CreateSellerAsync(JuanEmail, Email);
        await CreateSellerAsync(AnaEmail, Email, "Ana Ruiz");
        var (juanClient, juanCookies) = await SellerSignedInAsync(JuanEmail);
        var (_, anaCookies) = await SellerSignedInAsync(AnaEmail);
        var sale = await ChargeAsync(juanClient);

        var ownerReceived = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var juanReceived = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var anaReceived = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var owner = await ConnectAsync(ownerCookies, ownerReceived);
        await using var juan = await ConnectAsync(juanCookies, juanReceived);
        await using var ana = await ConnectAsync(anaCookies, anaReceived);

        Assert.Equal("Processed", await WebhookStatusAsync(await PostWebhookAsync(QrPaymentBodyFor(sale))));

        Assert.Equal(sale.Id, await ownerReceived.Task.WaitAsync(Wait));
        Assert.Equal(sale.Id, await juanReceived.Task.WaitAsync(Wait));
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.False(anaReceived.Task.IsCompleted);
        Assert.Equal((sale.MerchantId, sale.Id, (int?)juanId), Assert.Single(Factory.Notifier.Notifications));
    }

    [Fact]
    public async Task El_vendedor_adicional_no_recibe_los_pagos_del_dueno()
    {
        var (ownerClient, ownerCookies) = await SignedInAsync(Email);
        await CreateSellerAsync(JuanEmail, Email);
        var (_, juanCookies) = await SellerSignedInAsync(JuanEmail);
        var sale = await ChargeAsync(ownerClient);

        var ownerReceived = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var juanReceived = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var owner = await ConnectAsync(ownerCookies, ownerReceived);
        await using var juan = await ConnectAsync(juanCookies, juanReceived);

        Assert.Equal("Processed", await WebhookStatusAsync(await PostWebhookAsync(QrPaymentBodyFor(sale))));

        Assert.Equal(sale.Id, await ownerReceived.Task.WaitAsync(Wait));
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.False(juanReceived.Task.IsCompleted);
    }

    [Fact]
    public async Task Entrar_en_otro_dispositivo_manda_SessionEnded_a_la_sesion_anterior()
    {
        // 8.1, sesión única: la pantalla del QR abierta en el primer dispositivo se entera y lleva al login.
        var (_, firstCookies) = await SignedInAsync(Email);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var first = Build(firstCookies);
        first.On(Local133.Web.Hubs.SalesHub.SessionEndedEvent, () => ended.TrySetResult());
        await first.StartAsync();

        var second = CreateClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(second, Email)).StatusCode);

        await ended.Task.WaitAsync(Wait);
    }

    [Fact]
    public async Task Sin_sesion_no_se_puede_conectar_al_hub()
    {
        await using var connection = Build(new CookieContainer());

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    /// <summary>Vendedor activo con sesión; las cookies quedan en un contenedor propio para pasarlas al cliente de SignalR.</summary>
    private async Task<(HttpClient Client, CookieContainer Cookies)> SignedInAsync(string email)
    {
        await ActiveMerchantAsync(email); // crea vendedor + cuenta (su cliente no se usa)
        var cookies = new CookieContainer();
        var client = new HttpClient(new CookieContainerHandler(cookies) { InnerHandler = Factory.Server.CreateHandler() })
        {
            BaseAddress = new Uri("https://localhost"),
        };
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, email)).StatusCode);
        return (client, cookies);
    }

    /// <summary>Vendedor adicional (ya creado) con sesión, con sus cookies en un contenedor propio.</summary>
    private async Task<(HttpClient Client, CookieContainer Cookies)> SellerSignedInAsync(string email)
    {
        var cookies = new CookieContainer();
        var client = new HttpClient(new CookieContainerHandler(cookies) { InnerHandler = Factory.Server.CreateHandler() })
        {
            BaseAddress = new Uri("https://localhost"),
        };
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, email)).StatusCode);
        return (client, cookies);
    }

    private async Task<HubConnection> ConnectAsync(CookieContainer cookies, TaskCompletionSource<int> received)
    {
        var connection = Build(cookies);
        connection.On<JsonElement>(ISaleNotifier.PaymentReceivedEvent, e => received.TrySetResult(e.GetProperty("saleId").GetInt32()));
        await connection.StartAsync();
        return connection;
    }

    private HubConnection Build(CookieContainer cookies) => new HubConnectionBuilder()
        .WithUrl("https://localhost/hubs/ventas", options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => new CookieContainerHandler(cookies) { InnerHandler = Factory.Server.CreateHandler() };
        })
        .Build();
}
