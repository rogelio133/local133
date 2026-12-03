using System.Globalization;
using System.Security.Claims;
using Local133.Application.Sales;
using Local133.Application.Subscriptions;
using Local133.Application.Tenancy;
using Local133.Domain.BankAccounts;
using Local133.Domain.Sales;
using Local133.Infrastructure.Persistence;
using Local133.Web.Areas.Merchant.Models;
using Local133.Web.Areas.Merchant.Services;
using Local133.Web.Hosting;
using Local133.Web.Identity;
using Local133.Web.Models;
using Local133.Web.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Local133.Web.Areas.Merchant.Controllers;

/// <summary>
/// Cobrar (/app/cobrar): venta por monto directo o con productos del catálogo (/app/cobrar/productos), con QR CoDi
/// dinámico o con notificación push al celular.
/// </summary>
[Area("Merchant")]
[Authorize(Policy = AuthorizationPolicies.MerchantArea)]
[Route("app/cobrar")]
[ApiExplorerSettings(IgnoreApi = true)]
public class ChargeController(
    AppDbContext db,
    ISaleCharging charging,
    IPlanAccess plans,
    ReceiptLinks receiptLinks,
    ITenantContext tenant,
    IOptions<DemoOptions> demo,
    TimeProvider clock) : Controller
{
    private const string PhoneKey = $"Input.{nameof(ChargeOptionsInput.PhoneNumber)}";

    /// <summary>Mensaje (TempData) que la vista de la venta muestra una vez.</summary>
    public const string SaleNoticeKey = "SaleNotice";

    /// <summary>Formulario vacío, con el concepto por defecto de «Mi información» si lo hay (ajustes 2026-11-26).</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await FormAsync(new ChargeInput(), cancellationToken, prefillConcept: true));

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "Input")] ChargeInput input, CancellationToken cancellationToken)
    {
        ApplyMethod(input);
        if (ModelState.IsValid)
        {
            if (!input.TryGetAmount(out var amount))
            {
                ModelState.AddModelError($"Input.{nameof(ChargeInput.Amount)}", SaleAmountMessages.Invalid);
            }
            else
            {
                var command = new CreateDirectSaleCommand(UserId, amount, input.Concept, input.Method, input.PhoneNumber);
                var result = await charging.CreateDirectSaleAsync(command, cancellationToken);
                if (Handle(result, nameof(Index), field => field switch
                    {
                        nameof(CreateDirectSaleCommand.Amount) => $"Input.{nameof(ChargeInput.Amount)}",
                        nameof(CreateDirectSaleCommand.Concept) => $"Input.{nameof(ChargeInput.Concept)}",
                        nameof(CreateDirectSaleCommand.PhoneNumber) => PhoneKey,
                        _ => string.Empty,
                    }) is { } done)
                {
                    return done;
                }
            }
        }

        var form = await FormAsync(input, cancellationToken);
        return form.ShowsForm ? View(nameof(Index), form) : RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Venta con productos: catálogo con búsqueda y filtro por categoría (mismos <c>q</c>/<c>categoria</c>/<c>pagina</c>
    /// que la lista) y carrito.
    /// </summary>
    [HttpGet("productos")]
    public async Task<IActionResult> Cart(
        [FromQuery(Name = "q")] string? q, [FromQuery(Name = CategoryFilters.QueryKey)] string? category,
        [FromQuery(Name = PageInfo.QueryKey)] int? page, CancellationToken cancellationToken) =>
        View(await CartFormAsync(new CartChargeInput(), q, category, page, [], hasErrors: false, cancellationToken));

    /// <summary>Fragmento del catálogo para la búsqueda asíncrona del carrito (<c>product-search.js</c>).</summary>
    [HttpGet("productos/catalogo")]
    public async Task<IActionResult> CartCatalog(
        [FromQuery(Name = "q")] string? q, [FromQuery(Name = CategoryFilters.QueryKey)] string? category,
        [FromQuery(Name = PageInfo.QueryKey)] int? page, CancellationToken cancellationToken)
    {
        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        var plan = await plans.GetForMerchantAsync(merchant.Id, cancellationToken);
        if (!plan.Entitlements.CanChargeWithCart)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        var model = await ProductListQuery.BuildAsync(
            db, merchant, q, category, page, Url, ChargeUrls.Cart, ProductListQuery.ReadOnlyReasonFor(merchant, plan), cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return PartialView("_CartCatalogResults", model);
    }

    [HttpPost("productos")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCart([Bind(Prefix = "Input")] CartChargeInput input, CancellationToken cancellationToken)
    {
        ApplyMethod(input);

        // Los productos son campos ocultos que llena cart.js: un valor ilegible es un carrito inválido (sin campo visible).
        var lineKeys = ModelState.Keys.Where(k => k.StartsWith($"Input.{nameof(CartChargeInput.Lines)}", StringComparison.Ordinal)).ToList();
        var linesUnreadable = lineKeys.Any(k => ModelState[k]!.Errors.Count > 0);
        lineKeys.ForEach(k => ModelState.Remove(k));
        decimal expectedTotal = 0;
        if (input.Lines.Count == 0)
        {
            ModelState.AddModelError(string.Empty, SaleCartMessages.Empty);
        }
        else if (linesUnreadable)
        {
            ModelState.AddModelError(string.Empty, SaleCartMessages.QuantityInvalid);
        }
        else if (!input.TryGetExpectedTotal(out expectedTotal))
        {
            ModelState.AddModelError(string.Empty, SaleCartMessages.TotalInvalid);
        }

        if (ModelState.IsValid)
        {
            var command = new CreateCartSaleCommand(
                UserId,
                input.Lines.Select(l => new CartLine(l.ProductId, l.Quantity)).ToList(),
                expectedTotal,
                input.Concept,
                input.Method,
                input.PhoneNumber);
            var result = await charging.CreateCartSaleAsync(command, cancellationToken);
            if (Handle(result, nameof(Cart), field => field switch
                {
                    nameof(CreateCartSaleCommand.Concept) => $"Input.{nameof(CartChargeInput.Concept)}",
                    nameof(CreateCartSaleCommand.PhoneNumber) => PhoneKey,
                    _ => string.Empty, // Lines, ExpectedTotal…: al resumen general
                }) is { } done)
            {
                return done;
            }
        }

        var form = await CartFormAsync(input, null, null, null, await InitialLinesAsync(input.Lines, cancellationToken), hasErrors: true, cancellationToken);
        return form.Blocked is null && form.Expired is null ? View(nameof(Cart), form) : RedirectToAction(nameof(Cart));
    }

    /// <summary>
    /// QR de una venta. El filtro multi-tenant de EF Core hace que la venta de otro negocio dé 404, y
    /// <see cref="SaleSellerScope.VisibleTo"/> que el vendedor adicional no abra la de otro (8.5).
    /// </summary>
    [HttpGet("venta/{id:int}")]
    public async Task<IActionResult> Sale(int id, CancellationToken cancellationToken)
    {
        var sale = await db.Sales.AsNoTracking().VisibleTo(tenant).Include(s => s.Items)
            .SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (sale is null)
        {
            return NotFound();
        }

        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        var receipt = receiptLinks.ShareFor(
            sale.ReceiptToken, merchant.BusinessName, sale.Folio, SaleQrViewModel.FormatAmount(sale.Amount),
            sale.PhoneNumber, SalesUrls.CustomerWhatsApp(sale.Id));
        return View(SaleQrViewModel.From(sale, clock.GetUtcNow(), receipt));
    }

    /// <summary>
    /// Cobro simulado para grabar videos (<see cref="DemoOptions"/>; 404 si está apagado): la pantalla real del QR
    /// con un QR que lleva a <see cref="DemoOptions.QrUrl"/>, que <c>sale-qr.js</c> pasa a «Pago recibido» a los
    /// <paramref name="segundos"/> segundos. No llama a Pey, no escucha webhooks ni guarda nada en la base.
    /// </summary>
    /// <param name="monto">Monto a mostrar (como en Cobrar); por defecto $85.00.</param>
    /// <param name="concepto">Concepto a mostrar; por defecto el de «Mi información» o «Tacos al pastor».</param>
    /// <param name="segundos">Espera antes de «Pago recibido» (1 a 120); por defecto 3.</param>
    [HttpGet("demo")]
    public async Task<IActionResult> Demo(string? monto, string? concepto, int? segundos, CancellationToken cancellationToken)
    {
        if (!demo.Value.SimulatedSale)
        {
            return NotFound();
        }

        var amount = monto is not null
            && System.Text.RegularExpressions.Regex.IsMatch(monto, ChargeInput.AmountPattern)
            && ChargeInput.TryParseAmount(monto, out var parsed)
            && parsed > 0
                ? parsed
                : 85m;
        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        var concept = new[] { concepto?.Trim(), merchant.DefaultConcept, "Tacos al pastor" }
            .First(c => !string.IsNullOrEmpty(c) && c.Length <= Domain.Sales.Sale.ConceptTextMaxLength
                && System.Text.RegularExpressions.Regex.IsMatch(c, Domain.Sales.Sale.ConceptTextPattern))!;
        var delay = Math.Clamp(segundos ?? 3, 1, 120);
        var amountText = SaleQrViewModel.FormatAmount(amount);
        var receipt = receiptLinks.ShareFor("demo", merchant.BusinessName, 1, amountText);

        var model = new SaleQrViewModel(
            Id: 0,
            Folio: 1,
            AmountText: amountText,
            Concept: concept,
            Status: SaleStatus.Pending,
            Method: ChargeMethod.DynamicQr,
            QrString: demo.Value.QrUrl,
            MaskedPhone: null,
            HasPaymentRequest: true,
            RemainingSeconds: Domain.Settings.SystemSettings.DefaultSaleQrExpirationSeconds,
            PaidAtText: SaleQrViewModel.FormatPaidAt(clock.GetUtcNow().AddSeconds(delay)),
            Items: [],
            Receipt: receipt);
        ViewData[DemoPaidAfterMsKey] = delay * 1000;
        return View(nameof(Sale), model);
    }

    /// <summary>Milisegundos tras los que la vista de la venta simula el pago (solo <see cref="Demo"/>).</summary>
    public const string DemoPaidAfterMsKey = "DemoPaidAfterMs";

    /// <summary>Cancela un cobro pendiente (solo local: el QR sigue vigente en CoDi hasta que expire).</summary>
    [HttpPost("venta/{id:int}/cancelar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, CancellationToken cancellationToken)
    {
        var command = new CancelSaleCommand(UserId, id);
        switch (await charging.CancelSaleAsync(command, cancellationToken))
        {
            case CancelSaleResult.NotFound:
                return NotFound();
            case CancelSaleResult.NotCancellable notCancellable:
                TempData[SaleNoticeKey] = notCancellable.Message;
                break;
            // Cancelada: la vista ya lo explica con su bloque de «cancelado».
        }

        return RedirectToAction(nameof(Sale), new { id });
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>Vendedor adicional (8.6): avisos sin ligas a pantallas del dueño y P6 fijo en la pantalla.</summary>
    private bool IsSeller => tenant.MemberId is not null;

    /// <summary>El celular solo aplica al cobro al celular (sin JS el campo se envía aunque no aplique).</summary>
    private void ApplyMethod(ChargeOptionsInput input)
    {
        if (input.IsPushNotification)
        {
            if (string.IsNullOrWhiteSpace(input.PhoneNumber))
            {
                ModelState.AddModelError(PhoneKey, SalePhoneMessages.Required);
            }
        }
        else
        {
            ModelState.Remove(PhoneKey);
            input.PhoneNumber = null;
        }
    }

    /// <summary>
    /// Resultado del caso de uso: redirige (creada, bloqueada, push sin confirmar) o deja los errores en
    /// <see cref="ModelState"/> y devuelve <c>null</c> para volver a mostrar el formulario.
    /// </summary>
    private IActionResult? Handle(CreateSaleResult result, string formAction, Func<string, string> fieldKey)
    {
        switch (result)
        {
            case CreateSaleResult.Created created:
                return RedirectToAction(nameof(Sale), new { id = created.SaleId });

            case CreateSaleResult.NotAllowed:
            case CreateSaleResult.PlanRequired:
            case CreateSaleResult.PlanExpired:
                // El formulario vuelve a calcular el estatus y el plan, y muestra el aviso correspondiente.
                return RedirectToAction(formAction);

            case CreateSaleResult.SellersNotIncluded:
                // Vendedor adicional con el negocio en Básico o vencido (8.2, P6). El formulario ya no se muestra (aviso
                // fijo, 8.6); el toast queda para un POST que llegue de todos modos (pestaña abierta antes del cambio).
                TempData.NotifyError(CreateSaleResult.SellersNotIncluded.Message);
                return RedirectToAction(formAction);

            case CreateSaleResult.Invalid invalid:
                foreach (var (field, messages) in invalid.Errors)
                {
                    foreach (var message in messages)
                    {
                        ModelState.AddModelError(fieldKey(field), message);
                    }
                }
                return null;

            case CreateSaleResult.GatewayFailed { SaleId: { } keptSaleId }:
                // Push sin confirmar: la venta se conservó (cancelada) por si el cliente paga; la vista lo explica.
                return RedirectToAction(nameof(Sale), new { id = keptSaleId });

            case CreateSaleResult.GatewayFailed failed:
                ModelState.AddModelError(string.Empty, failed.Message);
                return null;

            default:
                throw new InvalidOperationException($"Resultado no esperado: {result}");
        }
    }

    /// <param name="prefillConcept">
    /// Solo en el <c>GET</c>: propone <c>Merchant.DefaultConcept</c>. Al volver a pintar tras un error se respeta lo enviado.
    /// </param>
    private async Task<ChargeFormViewModel> FormAsync(
        ChargeInput input, CancellationToken cancellationToken, bool prefillConcept = false)
    {
        var (merchant, account) = await MerchantAndAccountAsync(cancellationToken);
        if (prefillConcept)
        {
            input.Concept ??= merchant.DefaultConcept;
        }

        var blocked = ChargeFormViewModel.BlockedNoticeFor(merchant, account, IsSeller);
        PlanExpiredViewModel? expired = null;
        string? missingCatalog = null;
        var sellersNotIncluded = false;
        if (blocked is null)
        {
            var plan = await plans.GetForMerchantAsync(merchant.Id, cancellationToken);
            // Mismo orden que SaleCharging: P6 antes que el plan vencido (8.6).
            if (IsSeller && !plan.Entitlements.AllowsAdditionalSellers)
            {
                sellersNotIncluded = true;
            }
            else if (!plan.Entitlements.CanCharge)
            {
                expired = PlanExpiredViewModel.For(plan, clock.GetUtcNow());
            }
            else if (!plan.Entitlements.CanChargeWithCart)
            {
                missingCatalog = ProductListViewModel.WaitingCatalogText(await ActiveProductCountAsync(merchant.Id, cancellationToken));
            }
        }

        return new ChargeFormViewModel
        {
            Input = input, Blocked = blocked, SellersNotIncluded = sellersNotIncluded, Expired = expired,
            MissingCatalogText = missingCatalog,
        };
    }

    private async Task<CartChargeViewModel> CartFormAsync(
        CartChargeInput input, string? q, string? category, int? page, IReadOnlyList<CartLineView> initialLines, bool hasErrors,
        CancellationToken cancellationToken)
    {
        var (merchant, account) = await MerchantAndAccountAsync(cancellationToken);
        var blocked = ChargeFormViewModel.BlockedNoticeFor(merchant, account, IsSeller);
        ProRequiredViewModel? proRequired = null;
        PlanExpiredViewModel? expired = null;
        var sellersNotIncluded = false;
        if (blocked is null)
        {
            var plan = await plans.GetForMerchantAsync(merchant.Id, cancellationToken);
            if (IsSeller && !plan.Entitlements.AllowsAdditionalSellers)
            {
                sellersNotIncluded = true;
            }
            else if (!plan.Entitlements.CanCharge)
            {
                expired = PlanExpiredViewModel.For(plan, clock.GetUtcNow());
            }
            else if (!plan.Entitlements.CanChargeWithCart)
            {
                proRequired = await CartProRequiredAsync(merchant.Id, cancellationToken);
            }
        }

        return new CartChargeViewModel
        {
            Input = input,
            Blocked = blocked,
            SellersNotIncluded = sellersNotIncluded,
            IsSeller = IsSeller,
            Expired = expired,
            ProRequired = proRequired,
            Catalog = blocked is null && !sellersNotIncluded && expired is null && proRequired is null
                ? await ProductListQuery.BuildAsync(db, merchant, q, category, page, Url, ChargeUrls.Cart,
                    merchant.CanManageProducts ? null : CatalogReadOnlyReason.Disabled, cancellationToken)
                : null,
            InitialLines = initialLines,
            HasErrors = hasErrors,
            StorageKey = $"local133:cart:{merchant.Id.ToString(CultureInfo.InvariantCulture)}",
        };
    }

    /// <summary>Productos vigentes del vendedor (para «Tu catálogo de N productos te espera en Pro»).</summary>
    private Task<int> ActiveProductCountAsync(int merchantId, CancellationToken cancellationToken) =>
        // El filtro multi-tenant ya limita al vendedor de la sesión; el MerchantId explícito es la consulta en sí.
        db.Products.AsNoTracking().CountAsync(p => p.MerchantId == merchantId && !p.IsDeleted, cancellationToken);

    /// <summary>Aviso del carrito en Básico, con el catálogo que ya tiene esperando.</summary>
    private async Task<ProRequiredViewModel> CartProRequiredAsync(int merchantId, CancellationToken cancellationToken)
    {
        var count = await ActiveProductCountAsync(merchantId, cancellationToken);
        return new ProRequiredViewModel(
            "Cobra con tus productos",
            "Con Pro armas la venta con tu catálogo en unos toques. Con Básico puedes cobrar por monto.",
            ProductListViewModel.WaitingCatalogText(count),
            "bi-cart3");
    }

    /// <summary>
    /// Productos enviados que siguen vigentes, con su nombre y precio actuales (en el orden en que llegaron), para que
    /// el carrito se rearme al volver con errores. Los que ya no existen se quitan.
    /// </summary>
    private async Task<IReadOnlyList<CartLineView>> InitialLinesAsync(List<CartLineInput> lines, CancellationToken cancellationToken)
    {
        var wanted = lines.Where(l => l.ProductId > 0).DistinctBy(l => l.ProductId).Take(SaleCart.MaxLines).ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var ids = wanted.Select(l => l.ProductId).ToList();
        // El filtro multi-tenant ya limita al vendedor de la sesión.
        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && !p.IsDeleted)
            .Select(p => new { p.Id, p.Name, p.Price, p.PhotoKey })
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        return wanted
            .Where(l => products.ContainsKey(l.ProductId))
            .Select(l =>
            {
                var p = products[l.ProductId];
                return new CartLineView(
                    p.Id,
                    p.Name,
                    p.Price.ToString("0.00", CultureInfo.InvariantCulture),
                    SaleQrViewModel.FormatAmount(p.Price),
                    ProductListQuery.ThumbnailUrl(Url, p.Id, p.PhotoKey),
                    Math.Clamp(l.Quantity, 1, SaleItem.MaxQuantity));
            })
            .ToList();
    }

    private async Task<(Domain.Merchants.Merchant Merchant, BankAccount? Account)> MerchantAndAccountAsync(
        CancellationToken cancellationToken)
    {
        var merchant = await db.GetCurrentMerchantAsync(User, cancellationToken);
        // El filtro multi-tenant ya limita al vendedor de la sesión; el MerchantId explícito es la consulta en sí.
        var account = await db.BankAccounts.AsNoTracking()
            .SingleOrDefaultAsync(b => b.MerchantId == merchant.Id, cancellationToken);
        return (merchant, account);
    }
}
