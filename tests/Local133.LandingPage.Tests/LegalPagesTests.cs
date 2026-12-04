extern alias DomainAssembly;

using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using DomainAssembly::Local133.Domain.Settings;
using Local133.Domain.Legal;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Local133.LandingPage.Tests;

/// <summary>
/// 5.11: Términos y Aviso de privacidad, en la portada desde el 2026-11-25 (LegalController). Los números van escritos
/// en el texto (documento versionado); estas pruebas fallan si dejan de coincidir con los valores por defecto de
/// <see cref="SystemSettings"/> o con <see cref="ReferralCookie"/>. Al corregirlos, subir la versión en
/// <see cref="LegalDocuments"/> (enlazado desde Local133.Domain).
/// </summary>
public partial class LegalPagesTests
{
    private const string AppUrl = "https://app.example.test";

    private static readonly CultureInfo Mx = CultureInfo.GetCultureInfo("es-MX");

    private static async Task<string> HtmlAsync(string url, string? signUpMode = null)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Sass:Watch", "false");
            builder.UseSetting("Landing:AppUrl", AppUrl);
            if (signUpMode is not null)
            {
                builder.UseSetting("Landing:SignUpMode", signUpMode);
            }
        });
        return await factory.CreateClient().GetStringAsync(url);
    }

    [Theory]
    [InlineData("/terminos", "Términos y condiciones", LegalDocuments.CurrentTermsVersion)]
    [InlineData("/aviso-de-privacidad", "Aviso de privacidad", LegalDocuments.CurrentPrivacyNoticeVersion)]
    public async Task Paginas_legales_son_publicas_y_muestran_su_version(string url, string title, string version)
    {
        // La portada codifica los acentos de lo que sale de @ (Términos ⇒ T&#xE9;rminos): se compara decodificado.
        var html = WebUtility.HtmlDecode(await HtmlAsync(url));

        Assert.Contains($"<h1 class=\"legal-title\">{title}</h1>", html);
        Assert.Contains($"<title>{title} · Local133</title>", html);
        Assert.Contains($"Versión {version}", html);
    }

    [Fact]
    public async Task Ningun_documento_legal_muestra_el_aviso_de_borrador()
    {
        // 2026-12-02: ni los Términos ni el Aviso de privacidad muestran el cuadro de borrador.
        var terms = WebUtility.HtmlDecode(await HtmlAsync("/terminos"));
        var privacy = WebUtility.HtmlDecode(await HtmlAsync("/aviso-de-privacidad"));

        Assert.DoesNotContain("Borrador pendiente de revisión legal.", terms);
        Assert.DoesNotContain("Borrador pendiente de revisión legal.", privacy);
    }

    [Fact]
    public async Task Los_terminos_no_muestran_el_renglon_del_comprobante_del_pedido()
    {
        var terms = WebUtility.HtmlDecode(await HtmlAsync("/terminos"));

        Assert.DoesNotContain("Cada pedido pagado tiene un comprobante", terms);
    }

    [Theory]
    [InlineData("/terminos")]
    [InlineData("/aviso-de-privacidad")]
    public async Task Llevan_el_encabezado_el_pie_y_la_tipografia_de_la_portada(string url)
    {
        var html = await HtmlAsync(url);

        Assert.Contains("<header class=\"site-header\">", html);
        Assert.Contains("<footer class=\"site-footer\">", html);
        Assert.Contains("family=Baloo+2", html);
        Assert.Contains("src=\"/js/landing.js", html);

        // Las secciones del menú y del pie regresan a la portada; el logo, a su inicio.
        Assert.Contains("href=\"/#como-funciona\"", html);
        Assert.Contains("href=\"/#precios\"", html);
        Assert.Contains("<a class=\"brand\" href=\"/\">", html);
        Assert.DoesNotContain("href=\"#inicio\"", html);
    }

    [Fact]
    public async Task Registro_e_inicio_de_sesion_van_al_portal_y_las_ligas_legales_se_quedan_en_la_portada()
    {
        var html = await HtmlAsync("/terminos", "Waitlist");
        var open = WebUtility.HtmlDecode(await HtmlAsync("/terminos", "Open"));

        // Lista de espera (7.1) y registro abierto, cada uno fijado aquí: no dependen del appsettings.json.
        Assert.Equal(2, Regex.Matches(html, $"href=\"{Regex.Escape(AppUrl)}/lista-de-espera\"[^>]*>Unirme a la lista( de espera)?</a>").Count);
        Assert.Equal(2, Regex.Matches(open, $"href=\"{Regex.Escape(AppUrl)}\"[^>]*>Prueba {SystemSettings.DefaultTrialDays} días gratis</a>").Count);
        Assert.Equal(2, Regex.Matches(html, $"href=\"{Regex.Escape(AppUrl)}/Identity/Account/Login\"").Count);
        Assert.Contains("href=\"/terminos\" target=\"_blank\" rel=\"noopener\">Términos y condiciones</a>", html);
        Assert.Contains("href=\"/aviso-de-privacidad\" target=\"_blank\" rel=\"noopener\">Aviso de privacidad</a>", html);
        Assert.DoesNotContain("codigo", html);
    }

    [Fact]
    public async Task Los_terminos_traen_los_numeros_vigentes_de_la_suscripcion()
    {
        var text = await TextAsync("/terminos");

        string[] expected =
        [
            $"{Money(SystemSettings.DefaultBasicMonthlyPrice)} al mes",
            $"{Money(SystemSettings.DefaultBasicAnnualPrice)} al año",
            $"{Money(SystemSettings.DefaultBasicFounderMonthlyPrice)} al mes",
            $"{Money(SystemSettings.DefaultBasicFounderAnnualPrice)} al año",
            $"{Money(SystemSettings.DefaultProMonthlyPrice)} al mes",
            $"{Money(SystemSettings.DefaultProAnnualPrice)} al año",
            $"{Money(SystemSettings.DefaultProFounderMonthlyPrice)} al mes",
            $"{Money(SystemSettings.DefaultProFounderAnnualPrice)} al año",
            $"primeros {Count(SystemSettings.DefaultFounderSlots)} vendedores",
            $"{Count(SystemSettings.DefaultTrialDays)} días de prueba",
            "empieza con tu primer cobro",
            $"{Count(SystemSettings.DefaultGraceDays)} días de gracia",
            $"{Count(SystemSettings.DefaultFairUseMonthlyPaid)} cobros concretados al mes",
            $"{Count(SystemSettings.DefaultReferralRewardDays)} días del plan que tenga",
            $"{Count(SystemSettings.DefaultReferralRewardsPerYear)} premios en 12 meses",
            $"{Count((int)(SystemSettings.DefaultReferralWelcomeDiscountRate * 100))} % de descuento",
            $"por {Count((int)ReferralCookie.Lifetime.TotalDays)} días",
            $"hasta {Count(SystemSettings.DefaultMaxAdditionalSellers)} vendedores adicionales",
            $"invitar hasta {Count(SystemSettings.DefaultMaxAdditionalSellers)} personas",
        ];

        Assert.All(expected, phrase => Assert.Contains(phrase, text));
    }

    [Fact]
    public async Task Los_terminos_ya_no_hablan_del_gratuito_ni_de_los_paquetes_retirados()
    {
        // 5.18: Básico y Pro sin gratuito; solo se venden 1 mes y Anual.
        var text = await TextAsync("/terminos");

        Assert.DoesNotContain("gratuito", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("3 meses", text);
        Assert.DoesNotContain("6 meses", text);
        Assert.Contains("Cambio de plan", text);
        Assert.Contains("tu plan vence", text);
        Assert.Contains("no puedes generar cobros nuevos", text);
    }

    [Fact]
    public async Task Los_terminos_explican_cuando_se_puede_comprar_y_la_conversion_1_a_1()
    {
        // 2026-11-28: la ventana de compra (PurchaseWindow usa las mismas constantes que los avisos) y Básico → Pro 1 a 1.
        var text = await TextAsync("/terminos");

        Assert.Contains($"{Count(DomainAssembly::Local133.Domain.Subscriptions.SubscriptionReminders.UpcomingDays)} días antes", text);
        Assert.Contains($"{Count(DomainAssembly::Local133.Domain.Subscriptions.SubscriptionReminders.AnnualNoticeDays)} días antes", text);
        Assert.Contains("cada día de Básico que te quedaba se vuelve un día de Pro", text);
        Assert.Contains("Conservas los días de Pro", text);
        Assert.DoesNotContain("proporción", text);
        Assert.DoesNotContain("99 ÷ 199", text);
    }

    [Fact]
    public async Task El_aviso_de_privacidad_ya_no_habla_del_gratuito()
    {
        var text = await TextAsync("/aviso-de-privacidad");

        Assert.DoesNotContain("gratuito", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("límite de cobros", text);
        Assert.Contains("la versión de los Términos que aceptaste en cada pedido", text);
    }

    [Fact]
    public async Task El_aviso_de_privacidad_explica_la_cookie_de_invitacion_y_la_conservacion()
    {
        var text = await TextAsync("/aviso-de-privacidad");

        Assert.Contains($"{ReferralCookie.Name}, que guarda por {Count((int)ReferralCookie.Lifetime.TotalDays)} días", text);
        Assert.Contains("2 años sin actividad", text);
        Assert.Contains("solo tu primer nombre", text);
        Assert.Contains("resumen mensual", text);
    }

    [Theory]
    [InlineData("/terminos")]
    [InlineData("/aviso-de-privacidad")]
    public async Task El_correo_de_contacto_y_la_razon_social_ya_no_son_marcadores(string url)
    {
        var html = WebUtility.HtmlDecode(await HtmlAsync(url));

        // 2026-12-02: el correo ya recibe (ImprovMX) y el Aviso trae al responsable y su domicilio.
        Assert.DoesNotContain("[correo de contacto]", html);
        Assert.Contains($"<a href=\"mailto:{LegalDocuments.ContactEmail}\">{LegalDocuments.ContactEmail}</a>", html);
        Assert.DoesNotContain("[razón social y domicilio]", html);
        Assert.DoesNotContain("<mark>", html);
    }

    [Fact]
    public async Task El_aviso_de_privacidad_explica_las_notificaciones_en_el_dispositivo()
    {
        var text = await TextAsync("/aviso-de-privacidad");

        // 9.1 (versión 2026-12-03): qué se guarda, para qué, quién lo entrega, cómo limitarlo y cuándo se borra.
        Assert.Contains("el identificador que el servicio de notificaciones de tu navegador le asigna a tu dispositivo", text);
        Assert.Contains("Enviarte notificaciones a tu dispositivo, solo si las activas", text);
        Assert.Contains("el servicio de notificaciones de tu navegador (Google, Mozilla, Apple o Microsoft", text);
        Assert.Contains("Desactiva las notificaciones en la pantalla «Notificaciones»", text);
        Assert.Contains("cuando cierras sesión, cuando entras a tu cuenta en otro dispositivo", text);
    }

    [Fact]
    public async Task El_aviso_de_privacidad_nombra_al_responsable_y_su_domicilio()
    {
        var text = await TextAsync("/aviso-de-privacidad");

        Assert.Contains("Rogelio Pacheco Elorza, que opera Local133, con domicilio ubicado en G. Marconi 39D, El Oasis, "
            + "55728 San Francisco Coacalco, Estado de México, México, es responsable", text);
    }

    [Fact]
    public async Task Los_terminos_explican_la_lista_de_espera_y_la_mayoria_de_edad()
    {
        var text = await TextAsync("/terminos");
        var days = Count((int)DomainAssembly::Local133.Domain.Waitlist.Invitation.Lifetime.TotalDays);

        Assert.Contains("Anotarte no garantiza que te invitemos ni una fecha", text);
        Assert.Contains($"vence a los {days} días", text);
        Assert.Contains("no aparta el precio de fundador", text);
        Assert.Contains("El código no te adelanta en la lista", text);
        Assert.Contains("debes ser mayor de edad", text);
    }

    [Fact]
    public async Task El_aviso_de_privacidad_cumple_el_contenido_minimo_de_la_ley()
    {
        var text = await TextAsync("/aviso-de-privacidad");

        // LFPDPPP 2025, artículos 15 (contenido), 28 y 31 (solicitud y plazos ARCO) y 40 (autoridad).
        Assert.Contains("No recabamos datos personales sensibles", text);
        Assert.Contains("Finalidades adicionales, que requieren tu consentimiento", text);
        Assert.Contains("novedades, promociones y ofertas", text);
        Assert.Contains("no está marcada de antemano", text);
        Assert.Contains("Cómo limitar el uso de tus datos", text);
        Assert.Contains("un máximo de 20 días", text);
        Assert.Contains("dentro de los 15 días siguientes", text);
        Assert.Contains("Secretaría Anticorrupción y Buen Gobierno", text);
        Assert.Contains("también te avisaremos por correo", text);
    }

    /// <summary>Texto visible de la página, sin etiquetas y con los espacios juntos.</summary>
    private static async Task<string> TextAsync(string url)
    {
        var html = await HtmlAsync(url);
        return Spaces().Replace(Tags().Replace(html, ""), " ");
    }

    private static string Money(decimal amount) => amount.ToString("$#,0", Mx);

    private static string Count(int n) => n.ToString("#,0", Mx);

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
