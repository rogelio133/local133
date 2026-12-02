using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Local133.LandingPage.Tests;

/// <summary>
/// 2026-12-02: www.local133.com.mx sirve la misma portada (App Service, certificado propio), pero la dirección
/// principal es la raíz: todo lo que llegue con www se redirige con 301 conservando ruta y parámetros.
/// </summary>
public sealed class CanonicalHostTests : IDisposable
{
    private readonly WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("Sass:Watch", "false");
        builder.UseSetting("Landing:AppUrl", "https://app.example.test");
    });

    public void Dispose() => factory.Dispose();

    private HttpClient Client(string baseUrl) => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri(baseUrl),
    });

    [Theory]
    [InlineData("/", "https://local133.com.mx/")]
    [InlineData("/?codigo=ABC123", "https://local133.com.mx/?codigo=ABC123")]
    [InlineData("/terminos", "https://local133.com.mx/terminos")]
    [InlineData("/tienda/mi-tienda?pagina=2", "https://local133.com.mx/tienda/mi-tienda?pagina=2")]
    [InlineData("/css/landing.css", "https://local133.com.mx/css/landing.css")]
    public async Task Www_redirige_permanentemente_a_la_raiz_con_la_misma_ruta(string path, string expected)
    {
        var response = await Client("https://www.local133.com.mx").GetAsync(path);

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal(expected, response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task La_raiz_no_redirige()
    {
        var response = await Client("https://local133.com.mx").GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
