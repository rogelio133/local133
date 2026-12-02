using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Local133.Domain.Common;
using Local133.Domain.Sales;
using Local133.IntegrationTests.Infrastructure;
using Local133.Web.Areas.Merchant.Services;

namespace Local133.IntegrationTests.Sales;

/// <summary>
/// 8.5, ventas por vendedor: el vendedor adicional solo ve lo que él cobró (historial, resumen, corte, detalle, QR,
/// WhatsApp y <c>/api/sales/{id}</c>); el dueño ve todo, con el filtro y la etiqueta «Vendedor», el desglose «Por
/// vendedor» del corte y la columna del Excel.
/// </summary>
public class SellerSalesTests(Local133WebFactory factory) : SaleFlowTestBase(factory)
{
    private const string JuanEmail = "cajero@prueba.mx";
    private const string AnaEmail = "cajera@prueba.mx";
    private const string Juan = SellerDisplayName;
    private const string Ana = "Ana Ruiz";

    /// <summary>Negocio con dueña y dos vendedores adicionales, y ventas de cada quien (más una de otro negocio).</summary>
    private sealed record Seeded(
        HttpClient Owner, int JuanId, int AnaId, Sale OwnerSale, Sale JuanSale, Sale JuanPending, Sale AnaSale, Sale Foreign);

    private async Task<Seeded> SeedAsync()
    {
        var owner = await ActiveMerchantAsync(Email);
        await ActiveMerchantAsync(OtherEmail);
        var juanId = await CreateSellerAsync(JuanEmail, Email);
        var anaId = await CreateSellerAsync(AnaEmail, Email, Ana);

        var now = DateTimeOffset.UtcNow;
        var dayStart = MexicoTime.DayRange(MexicoTime.Today(now)).StartUtc;
        // Horas del día de hoy en México, siempre antes de ahora.
        DateTimeOffset At(int minutes) => dayStart.AddMinutes(minutes) < now ? dayStart.AddMinutes(minutes) : now.AddSeconds(-minutes);

        var ownerSale = await InsertSaleAsync(Email, 100m, At(1), concept: "Tacos de la dueña");
        await AddPaymentAsync(ownerSale, 100m, At(2));
        var juanSale = await InsertSaleAsync(Email, 30m, At(3), concept: "Refresco de Juan", phone: "5512345678", sellerMemberId: juanId);
        await AddPaymentAsync(juanSale, 30m, At(4));
        var juanPending = await InsertSaleAsync(Email, 7m, At(5), expiresAt: now.AddMinutes(5), concept: "Agua de Juan", sellerMemberId: juanId);
        var anaSale = await InsertSaleAsync(Email, 50m, At(6), concept: "Gorditas de Ana", sellerMemberId: anaId);
        await AddPaymentAsync(anaSale, 50m, At(7));
        var foreign = await InsertSaleAsync(OtherEmail, 999m, At(8));
        await AddPaymentAsync(foreign, 999m, At(9));

        return new Seeded(owner, juanId, anaId, ownerSale, await LoadSaleAsync(juanSale.Id), juanPending, anaSale, foreign);
    }

    [Fact]
    public async Task El_vendedor_adicional_solo_ve_sus_ventas_y_su_resumen()
    {
        var data = await SeedAsync();
        var juan = await SellerClientAsync(JuanEmail);

        var html = await GetHtmlAsync(juan, "/app/ventas");

        Assert.Contains($"data-sale-row=\"{data.JuanSale.Id}\"", html);
        Assert.Contains($"data-sale-row=\"{data.JuanPending.Id}\"", html);
        Assert.DoesNotContain($"data-sale-row=\"{data.OwnerSale.Id}\"", html);
        Assert.DoesNotContain($"data-sale-row=\"{data.AnaSale.Id}\"", html);
        Assert.DoesNotContain($"data-sale-row=\"{data.Foreign.Id}\"", html);
        Assert.Contains("data-day-collected>$30.00<", html);
        Assert.Contains("data-day-paid>1<", html);
        Assert.Contains("data-day-pending>1<", html);
        // Sin filtro ni etiqueta de vendedor: todo es suyo.
        Assert.DoesNotContain("data-seller-filters", html);
        Assert.DoesNotContain("data-sale-seller", html);
        Assert.DoesNotContain("data-sales-export", html); // el Excel es solo del dueño (D3)

        // ?vendedor= no le abre las de otros (ni la búsqueda).
        var asAna = await GetHtmlAsync(juan, $"/app/ventas?vendedor={data.AnaId}");
        Assert.DoesNotContain($"data-sale-row=\"{data.AnaSale.Id}\"", asAna);
        Assert.Contains($"data-sale-row=\"{data.JuanSale.Id}\"", asAna);
        Assert.DoesNotContain("vendedor=", asAna);
        var search = await GetHtmlAsync(juan, "/app/ventas?q=gorditas");
        Assert.Contains("data-sales-no-results", search);
        var mine = await GetHtmlAsync(juan, "/app/ventas?vendedor=yo");
        Assert.DoesNotContain($"data-sale-row=\"{data.OwnerSale.Id}\"", mine);

        // Inicio: su resumen del día.
        Assert.Contains("data-day-collected>$30.00<", await GetHtmlAsync(juan, "/app"));
    }

    [Fact]
    public async Task El_vendedor_adicional_recibe_404_en_las_ventas_de_otros()
    {
        var data = await SeedAsync();
        var juan = await SellerClientAsync(JuanEmail);

        foreach (var other in new[] { data.OwnerSale, data.AnaSale, data.Foreign })
        {
            foreach (var url in new[]
                     {
                         $"/app/ventas/{other.Id}", $"/app/cobrar/venta/{other.Id}", $"/app/ventas/{other.Id}/whatsapp",
                         $"/api/sales/{other.Id}",
                     })
            {
                Assert.Equal(HttpStatusCode.NotFound, (await juan.GetAsync(url)).StatusCode);
            }
        }

        // Las suyas sí.
        var detail = await GetHtmlAsync(juan, $"/app/ventas/{data.JuanSale.Id}");
        Assert.DoesNotContain("data-sale-seller", detail); // «Cobró» es solo para el dueño
        Assert.Equal(HttpStatusCode.OK, (await juan.GetAsync($"/app/cobrar/venta/{data.JuanPending.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await juan.GetAsync($"/api/sales/{data.JuanSale.Id}")).StatusCode);
        var whatsApp = await juan.GetAsync($"/app/ventas/{data.JuanSale.Id}/whatsapp");
        Assert.Equal(HttpStatusCode.Redirect, whatsApp.StatusCode);
    }

    [Fact]
    public async Task El_corte_del_vendedor_adicional_es_solo_suyo()
    {
        var data = await SeedAsync();
        var juan = await SellerClientAsync(JuanEmail);

        var html = await GetHtmlAsync(juan, $"/app/ventas/corte?vendedor={data.AnaId}");

        Assert.Contains("data-cash-cut-collected>$30.00<", html);
        Assert.Contains("data-cash-cut-paid>1<", html);
        Assert.Contains("data-cash-cut-open-row=\"pending\" data-count=\"1\"", html);
        Assert.Matches(new Regex($@"data-cash-cut-seller>[\s\S]*?{Regex.Escape(Juan)}"), html);
        Assert.DoesNotContain("data-cash-cut-by-seller", html);
        Assert.DoesNotContain("data-seller-filters", html);
        // Las ligas «Ver» y las flechas no llevan ?vendedor=.
        Assert.DoesNotContain("vendedor=", html);

        var message = WhatsAppMessage(html);
        Assert.Contains($"Vendedor: {Juan}\n", message);
        Assert.Contains("Cobrado: $30.00 (1 venta pagada)", message);
        Assert.DoesNotContain("Por vendedor", message);
    }

    [Fact]
    public async Task El_dueno_ve_todo_con_el_filtro_y_la_etiqueta_de_vendedor()
    {
        var data = await SeedAsync();
        await SetSellerActiveAsync(data.AnaId, active: false);

        var html = await GetHtmlAsync(data.Owner, "/app/ventas");

        foreach (var sale in new[] { data.OwnerSale, data.JuanSale, data.JuanPending, data.AnaSale })
        {
            Assert.Contains($"data-sale-row=\"{sale.Id}\"", html);
        }

        Assert.DoesNotContain($"data-sale-row=\"{data.Foreign.Id}\"", html);
        Assert.Contains("data-day-collected>$180.00<", html); // el resumen es del negocio
        Assert.Contains("data-seller-filters", html);
        Assert.Contains(SellerChip("todos", "Todos"), html);
        Assert.Contains(SellerChip("yo", "Tú"), html);
        Assert.Contains(SellerChip(data.JuanId, Juan), html);
        Assert.Contains(SellerChip(data.AnaId, $"{Ana} (desactivado)"), html);
        Assert.Contains(SaleSeller(Juan), html);
        Assert.Contains(SaleSeller(Ana), html);
        Assert.Contains(SaleSeller("Tú"), html);

        var onlyMine = await GetHtmlAsync(data.Owner, "/app/ventas?vendedor=yo");
        Assert.Contains($"data-sale-row=\"{data.OwnerSale.Id}\"", onlyMine);
        Assert.DoesNotContain($"data-sale-row=\"{data.JuanSale.Id}\"", onlyMine);
        Assert.Contains("data-clear-filters", onlyMine);

        var onlyJuan = await GetHtmlAsync(data.Owner, $"/app/ventas?vendedor={data.JuanId}&estado=pagadas");
        Assert.Contains($"data-sale-row=\"{data.JuanSale.Id}\"", onlyJuan);
        Assert.DoesNotContain($"data-sale-row=\"{data.JuanPending.Id}\"", onlyJuan);
        Assert.DoesNotContain($"data-sale-row=\"{data.AnaSale.Id}\"", onlyJuan);
        // Los chips de estatus y la búsqueda conservan el vendedor.
        Assert.Contains($"href=\"/app/ventas?estado=pendientes&amp;vendedor={data.JuanId}\"", onlyJuan);
        Assert.Contains($"name=\"vendedor\" value=\"{data.JuanId}\"", onlyJuan);

        // Un id que no es de su negocio cuenta como «Todos».
        var unknown = await GetHtmlAsync(data.Owner, "/app/ventas?vendedor=999999");
        Assert.Contains($"data-sale-row=\"{data.AnaSale.Id}\"", unknown);
        Assert.Contains(SellerChip("todos", "Todos"), unknown);
        Assert.Matches(new Regex("class=\"filter-chip is-active\"[^>]*data-seller-filter=\"todos\""), unknown);

        // Detalle: «Cobró» en la venta de un vendedor adicional, no en la suya.
        Assert.Contains(Juan, Regex.Match(await GetHtmlAsync(data.Owner, $"/app/ventas/{data.JuanSale.Id}"),
            @"data-sale-seller>[\s\S]*?</dd>").Value);
        Assert.DoesNotContain("data-sale-seller", await GetHtmlAsync(data.Owner, $"/app/ventas/{data.OwnerSale.Id}"));
    }

    [Fact]
    public async Task El_dueno_sin_vendedores_adicionales_ve_Ventas_como_antes()
    {
        var owner = await ActiveMerchantAsync(Email);
        var sale = await InsertSaleAsync(Email, 10m, DateTimeOffset.UtcNow.AddMinutes(-5));
        await AddPaymentAsync(sale, 10m, DateTimeOffset.UtcNow.AddMinutes(-4));

        var html = await GetHtmlAsync(owner, "/app/ventas");
        Assert.Contains($"data-sale-row=\"{sale.Id}\"", html);
        Assert.DoesNotContain("data-seller-filters", html);
        Assert.DoesNotContain("data-sale-seller", html);

        var cut = await GetHtmlAsync(owner, "/app/ventas/corte");
        Assert.DoesNotContain("data-cash-cut-by-seller", cut);
        Assert.DoesNotContain("data-seller-filters", cut);
        Assert.DoesNotContain("data-cash-cut-seller", cut);
    }

    [Fact]
    public async Task El_corte_del_dueno_desglosa_por_vendedor_y_filtra_por_persona()
    {
        var data = await SeedAsync();
        var today = Iso(MexicoTime.Today(DateTimeOffset.UtcNow));

        var html = await GetHtmlAsync(data.Owner, "/app/ventas/corte");

        Assert.Contains("data-cash-cut-collected>$180.00<", html);
        Assert.Contains("data-cash-cut-by-seller", html);
        Assert.Contains("data-cash-cut-row=\"Tú\" data-count=\"1\"", html);
        Assert.Contains($"data-cash-cut-row=\"{Juan}\" data-count=\"1\"", html);
        Assert.Contains($"data-cash-cut-row=\"{Ana}\" data-count=\"1\"", html);
        Assert.Contains("data-seller-filters", html);
        Assert.DoesNotContain("data-cash-cut-seller", html);
        var message = WhatsAppMessage(html);
        Assert.Contains($"Por vendedor:\n- {OwnerName}: $100.00 (1)\n- {Ana}: $50.00 (1)\n- {Juan}: $30.00 (1)", message);

        var anaCut = await GetHtmlAsync(data.Owner, $"/app/ventas/corte?vendedor={data.AnaId}");
        Assert.Contains("data-cash-cut-collected>$50.00<", anaCut);
        Assert.Matches(new Regex($@"data-cash-cut-seller>[\s\S]*?{Regex.Escape(Ana)}"), anaCut);
        Assert.DoesNotContain("data-cash-cut-by-seller", anaCut);
        Assert.Contains($"href=\"/app/ventas/corte?fecha={Iso(MexicoTime.Today(DateTimeOffset.UtcNow).AddDays(-1))}&amp;vendedor={data.AnaId}\"", anaCut);
        Assert.Contains($"name=\"vendedor\" value=\"{data.AnaId}\"", anaCut);
        Assert.Contains($"Vendedor: {Ana}\n", WhatsAppMessage(anaCut));

        var juanCut = await GetHtmlAsync(data.Owner, $"/app/ventas/corte?vendedor={data.JuanId}");
        Assert.Contains("data-cash-cut-collected>$30.00<", juanCut);
        Assert.Contains("data-cash-cut-open-row=\"pending\" data-count=\"1\"", juanCut);
        Assert.Contains($"href=\"/app/ventas?estado=pendientes&amp;desde={today}&amp;hasta={today}&amp;vendedor={data.JuanId}\"", juanCut);

        var ownerCut = await GetHtmlAsync(data.Owner, "/app/ventas/corte?vendedor=yo");
        Assert.Contains("data-cash-cut-collected>$100.00<", ownerCut);
        Assert.Contains("data-cash-cut-open-row=\"pending\" data-count=\"0\"", ownerCut);
        Assert.Matches(new Regex($@"data-cash-cut-seller>[\s\S]*?{Regex.Escape(OwnerName)}"), ownerCut);
    }

    [Fact]
    public async Task El_Excel_del_dueno_lleva_la_columna_Vendedor_y_respeta_el_filtro()
    {
        var data = await SeedAsync();
        var seller = Array.IndexOf(Local133.Web.Areas.Merchant.Services.SalesWorkbook.Headers.ToArray(), "Vendedor");
        Assert.Equal(5, seller);

        var rows = SalesExportTests.ReadSheet(await (await data.Owner.GetAsync("/app/ventas/exportar")).Content.ReadAsByteArrayAsync());
        var byFolio = rows.Skip(1).ToDictionary(r => r[0], r => r[seller]);
        Assert.Equal(4, byFolio.Count);
        Assert.Equal(OwnerName, byFolio[Folio(data.OwnerSale)]);
        Assert.Equal(Juan, byFolio[Folio(data.JuanSale)]);
        Assert.Equal(Ana, byFolio[Folio(data.AnaSale)]);

        var onlyAna = SalesExportTests.ReadSheet(
            await (await data.Owner.GetAsync($"/app/ventas/exportar?vendedor={data.AnaId}")).Content.ReadAsByteArrayAsync());
        Assert.Equal(Folio(data.AnaSale), Assert.Single(onlyAna.Skip(1))[0]);

        // El vendedor adicional no exporta.
        var juan = await SellerClientAsync(JuanEmail);
        Assert.NotEqual(HttpStatusCode.OK, (await juan.GetAsync("/app/ventas/exportar")).StatusCode);
    }

    /// <summary>Chip «Vendedor» (con su ícono de persona).</summary>
    private static string SellerChip(object slug, string label) =>
        $"data-seller-filter=\"{slug}\"><i class=\"bi bi-person me-1\" aria-hidden=\"true\"></i>{label}<";

    /// <summary>Renglón «quién la cobró» de una fila del historial.</summary>
    private static string SaleSeller(string name) =>
        $"data-sale-seller><i class=\"bi bi-person me-1\" aria-hidden=\"true\"></i>{name}<";

    private static string Folio(Sale sale) => sale.Folio.ToString(CultureInfo.InvariantCulture);

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string WhatsAppMessage(string html)
    {
        var href = Regex.Match(html, "href=\"(https://wa.me/\\?text=[^\"]+)\"[^>]*data-cash-cut-whatsapp").Groups[1].Value;
        return Uri.UnescapeDataString(WebUtility.HtmlDecode(href)["https://wa.me/?text=".Length..]);
    }
}

/// <summary>8.5: el filtro «Vendedor» de la URL. Sin base de datos: corre en CI.</summary>
public class SellerFiltersTests
{
    [Fact]
    public void El_filtro_de_vendedor_se_lee_de_la_url()
    {
        int[] members = [7, 9];

        Assert.Equal(SellerFilter.All, SellerFilters.Parse(null, members));
        Assert.Equal(SellerFilter.All, SellerFilters.Parse("todos", members));
        Assert.Equal(SellerFilter.Owner, SellerFilters.Parse(" YO ", members));
        Assert.Equal(SellerFilter.Member(9), SellerFilters.Parse("9", members));
        Assert.Equal(SellerFilter.All, SellerFilters.Parse("8", members)); // no es del negocio
        Assert.Equal(SellerFilter.All, SellerFilters.Parse("-7", members));
        Assert.Null(SellerFilters.Slug(SellerFilter.All));
        Assert.Equal("yo", SellerFilters.Slug(SellerFilter.Owner));
        Assert.Equal("9", SellerFilters.Slug(SellerFilter.Member(9)));
    }
}
