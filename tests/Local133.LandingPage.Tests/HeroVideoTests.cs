using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Local133.LandingPage.Tests;

/// <summary>
/// 2026-12-02: el hero muestra media/hero-cobro-qr.mp4. Safari del iPhone pide el video por rangos y no lo reproduce
/// si el 206 trae el archivo completo, que es lo que hacía MapStaticAssets al correr desde bin (desarrollo).
/// </summary>
public sealed class HeroVideoTests : IDisposable
{
    private const string VideoPath = "/media/hero-cobro-qr.mp4";

    private readonly WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Sass:Watch", "false");
    });

    public void Dispose() => factory.Dispose();

    [Fact]
    public async Task El_video_responde_solo_el_rango_pedido()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, VideoPath);
        request.Headers.Range = new RangeHeaderValue(1000, 1999);

        var response = await factory.CreateClient().SendAsync(request);
        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal("video/mp4", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(1000, response.Content.Headers.ContentLength);
        Assert.Equal(1000, body.Length);
        Assert.Equal(1000, response.Content.Headers.ContentRange?.From);
        Assert.Equal(1999, response.Content.Headers.ContentRange?.To);
    }

    [Fact]
    public async Task El_hero_lleva_el_video_sin_autoplay_con_poster_y_boton()
    {
        var html = await factory.CreateClient().GetStringAsync("/");
        var video = Regex.Match(html, "<video[^>]*>", RegexOptions.Singleline).Value;

        Assert.Contains($"src=\"{VideoPath}\"", video);
        Assert.Contains("poster=\"/img/hero-cobro-qr.png\"", video);
        Assert.Contains("data-hero-video", video);
        Assert.Contains("muted", video);
        Assert.Contains("playsinline", video);
        // Lo arranca landing.js (pantalla visible, sin «reducir movimiento»), no el navegador.
        Assert.DoesNotContain("autoplay", video);
        Assert.Contains("data-hero-video-toggle", html);
    }
}
