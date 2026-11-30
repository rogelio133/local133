using System.Net;
using Local133.Domain.Legal;
using Local133.IntegrationTests.Identity;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Local133.IntegrationTests.Waitlist;

/// <summary>
/// Formulario público <c>/lista-de-espera</c> (7.1): la respuesta es la misma para un alta nueva, un correo repetido, uno
/// con cuenta y el campo trampa (D6), y el POST tiene límite por IP.
/// </summary>
public class WaitlistSignupTests(Local133WebFactory factory) : WebTestBase(factory)
{
    private const string Email = "Ana.Lopez@Prueba.mx";
    private const string DoneUrl = "/lista-de-espera/listo";

    [Fact]
    public async Task El_formulario_trae_el_codigo_oculto_y_la_liga_al_aviso()
    {
        var html = await ExternalLoginTests.HtmlAsync(CreateInviteOnlyClient(), WaitlistUrl + "?codigo=abc-234");

        Assert.Contains("Únete a la lista de espera", html);
        Assert.Contains("value=\"ABC234\"", html);
        Assert.Contains("/aviso-de-privacidad\" target=\"_blank\"", html);
        Assert.Contains("data-letters-only", html);
        Assert.Contains("class=\"waitlist-trap\"", html);
    }

    [Fact]
    public async Task Alta_valida_guarda_la_entrada_y_va_a_listo()
    {
        var response = await JoinAsync(CreateInviteOnlyClient(), Fields(Email, referralCode: "ABC234", business: "Tacos"));

        Assert.Equal(DoneUrl, Location(response));
        var entry = await EntryAsync(Email);
        Assert.NotNull(entry);
        Assert.Equal("ana.lopez@prueba.mx", entry.Email);
        Assert.Equal(OwnerName, entry.Name);
        Assert.Equal("Tacos", entry.BusinessType);
        Assert.Equal("ABC234", entry.ReferralCode);
        Assert.Equal(LegalDocuments.CurrentPrivacyNoticeVersion, entry.PrivacyNoticeVersion);
        Assert.Empty(Factory.Emails.Sent); // D5: sin correo de «te anotaste».

        var done = await ExternalLoginTests.HtmlAsync(CreateInviteOnlyClient(), DoneUrl);
        Assert.Contains("Te avisamos por correo cuando tengas tu lugar", done);
    }

    [Fact]
    public async Task Correo_repetido_responde_igual_y_no_duplica()
    {
        var client = CreateInviteOnlyClient();
        await JoinAsync(client, Fields(Email));

        var again = await JoinAsync(client, Fields("  ana.lopez@prueba.MX "));

        Assert.Equal(DoneUrl, Location(again));
        Assert.Equal(1, await WithWaitlistDbAsync(db => db.WaitlistEntries.CountAsync()));
    }

    [Fact]
    public async Task Correo_con_cuenta_responde_igual_y_no_guarda()
    {
        await CreateMerchantAsync("vendedor@prueba.mx");

        var response = await JoinAsync(CreateInviteOnlyClient(), Fields("Vendedor@prueba.mx"));

        Assert.Equal(DoneUrl, Location(response));
        Assert.Equal(0, await WithWaitlistDbAsync(db => db.WaitlistEntries.CountAsync()));
    }

    [Fact]
    public async Task Campo_trampa_con_valor_responde_igual_y_no_guarda()
    {
        var fields = Fields(Email);
        fields["Website"] = "https://spam.example";

        var response = await JoinAsync(CreateInviteOnlyClient(), fields);

        Assert.Equal(DoneUrl, Location(response));
        Assert.Equal(0, await WithWaitlistDbAsync(db => db.WaitlistEntries.CountAsync()));
    }

    [Fact]
    public async Task Datos_invalidos_muestran_los_errores_sin_guardar()
    {
        var fields = Fields(Email);
        fields["Name"] = "Ana 2";
        fields["AcceptPrivacy"] = "false";

        var response = await JoinAsync(CreateInviteOnlyClient(), fields);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Escribe solo letras y espacios.", html);
        Assert.Contains("Debes aceptar el Aviso de privacidad.", html);
        Assert.Equal(0, await WithWaitlistDbAsync(db => db.WaitlistEntries.CountAsync()));
    }

    [Fact]
    public async Task Sin_antiforgery_responde_400()
    {
        var response = await CreateInviteOnlyClient().PostAsync(WaitlistUrl, new FormUrlEncodedContent(Fields(Email)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await WithWaitlistDbAsync(db => db.WaitlistEntries.CountAsync()));
    }

    [Fact]
    public async Task Con_sesion_lleva_a_su_inicio()
    {
        await CreateMerchantAsync("vendedor@prueba.mx");
        var client = CreateInviteOnlyClient();
        await LoginAsync(client, "vendedor@prueba.mx");

        Assert.Equal("/app", Location(await client.GetAsync(WaitlistUrl)));
    }

    [Fact]
    public async Task Pasarse_del_limite_por_IP_responde_429_con_Retry_After()
    {
        await using var site = Factory.WithSettings(new Dictionary<string, string?>
        {
            [RegistrationOptions.SectionName + ":Mode"] = nameof(RegistrationMode.InviteOnly),
            [WaitlistRateLimitOptions.SectionName + ":" + nameof(WaitlistRateLimitOptions.WaitlistPermitLimit)] = "2",
        });
        var client = CreateClientFor(site);

        Assert.Equal(DoneUrl, Location(await JoinAsync(client, Fields("uno@prueba.mx"))));
        Assert.Equal(DoneUrl, Location(await JoinAsync(client, Fields("dos@prueba.mx"))));
        var third = await JoinAsync(client, Fields("tres@prueba.mx"));

        Assert.Equal((HttpStatusCode)429, third.StatusCode);
        Assert.True(third.Headers.RetryAfter is not null, "Falta Retry-After.");
        Assert.Contains("Espera unos minutos", await third.Content.ReadAsStringAsync());
        Assert.Null(await EntryAsync("tres@prueba.mx"));
        // El GET no tiene límite.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(WaitlistUrl)).StatusCode);
    }

    private static Task<HttpResponseMessage> JoinAsync(HttpClient client, Dictionary<string, string> fields) =>
        PostFormAsync(client, WaitlistUrl, fields);

    private static Dictionary<string, string> Fields(
        string email, string? referralCode = null, string? business = null) => new()
    {
        ["Name"] = OwnerName,
        ["Email"] = email,
        ["BusinessType"] = business ?? "",
        ["ReferralCode"] = referralCode ?? "",
        ["AcceptPrivacy"] = "true",
        ["Website"] = "",
    };
}
