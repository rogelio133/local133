using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Local133.Domain.Notifications.Push;
using Local133.Infrastructure.Persistence;
using Local133.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Local133.IntegrationTests.Push;

/// <summary>Ayudas de las notificaciones push (9.1): suscripciones de navegador simuladas y la API con su token.</summary>
public abstract class PushTestBase(Local133WebFactory factory) : WebTestBase(factory)
{
    protected const string OwnerEmail = "dueno@prueba.mx";
    protected const string OtherEmail = "otro@prueba.mx";
    protected const string SubscriptionsUrl = "/api/push/suscripciones";
    protected const string TestUrl = "/api/push/prueba";
    protected const string PageUrl = "/app/notificaciones";

    /// <summary>Lo que manda un navegador al suscribirse: endpoint de FCM y llaves válidas en base64url.</summary>
    protected sealed record BrowserSubscription(string Endpoint, string P256dh, string Auth)
    {
        public object Json => new { endpoint = Endpoint, keys = new { p256dh = P256dh, auth = Auth } };
    }

    protected static BrowserSubscription NewBrowser() => new(
        $"https://fcm.googleapis.com/fcm/send/{Guid.NewGuid():N}",
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(65)),
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)));

    protected async Task<HttpClient> OwnerClientAsync(string email = OwnerEmail)
    {
        await CreateMerchantAsync(email);
        var client = CreateClient();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, email)).StatusCode);
        return client;
    }

    /// <summary>Petición JSON a la API de push con el token antiforgery de la pantalla en el encabezado (como push.js).</summary>
    protected static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, object? body, bool withToken = true, string tokenPage = PageUrl)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (withToken)
        {
            request.Headers.Add("RequestVerificationToken", await GetAntiforgeryTokenAsync(client, tokenPage));
        }

        request.Headers.UserAgent.ParseAdd(
            "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36");
        return await client.SendAsync(request);
    }

    protected static Task<HttpResponseMessage> SubscribeAsync(HttpClient client, BrowserSubscription browser, string tokenPage = PageUrl) =>
        SendAsync(client, HttpMethod.Post, SubscriptionsUrl, browser.Json, tokenPage: tokenPage);

    protected async Task<List<PushSubscription>> SubscriptionsAsync()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().PushSubscriptions.AsNoTracking()
            .OrderBy(p => p.Id).ToListAsync();
    }

    protected async Task<string> UserIdOfAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
    }

    protected async Task<Guid?> SessionIdOfAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .Where(u => u.Email == email).Select(u => u.CurrentSessionId).SingleAsync();
    }

    protected async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        using var scope = Factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
