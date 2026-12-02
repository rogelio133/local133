using System.Globalization;
using Local133.Application.Tenancy;
using Local133.Domain.Payments;
using Local133.Domain.Sales;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Areas.Merchant.Services;

/// <summary>Qué ventas pide el dueño por quién las cobró (8.5): todas, las suyas o las de un vendedor adicional.</summary>
public enum SellerFilterKind
{
    All,
    Owner,
    Member,
}

/// <summary>Filtro «Vendedor» del historial, el corte y el Excel (8.5; <c>?vendedor=</c>).</summary>
public readonly record struct SellerFilter(SellerFilterKind Kind, int MemberId = 0)
{
    public static SellerFilter All => default;

    /// <summary>Las que cobró el dueño (<c>Sale.SellerMemberId == null</c>).</summary>
    public static SellerFilter Owner => new(SellerFilterKind.Owner);

    public static SellerFilter Member(int memberId) => new(SellerFilterKind.Member, memberId);

    public bool IsAll => Kind == SellerFilterKind.All;
}

/// <summary>Vendedor adicional del negocio, para los chips y el desglose del dueño. <see cref="Name"/> es el actual.</summary>
public sealed record SellerOption(int Id, string Name, bool IsActive);

public static class SellerFilters
{
    /// <summary>Parámetro de la URL: <c>?vendedor=todos|yo|{id}</c>.</summary>
    public const string QueryKey = "vendedor";

    public const string OwnerSlug = "yo";

    public const string AllSlug = "todos";

    /// <summary>Cómo se llama al dueño en su propia pantalla.</summary>
    public const string OwnerLabel = "Tú";

    /// <summary>El dueño en el mensaje del corte y en el Excel cuando no tiene nombre guardado.</summary>
    public const string OwnerFallbackName = "Dueño";

    /// <summary>Valor de la URL; <c>null</c> = todos (no va en la URL).</summary>
    public static string? Slug(SellerFilter filter) => filter.Kind switch
    {
        SellerFilterKind.Owner => OwnerSlug,
        SellerFilterKind.Member => filter.MemberId.ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>
    /// Valor de la URL ⇒ filtro. Un id que no es de un vendedor adicional del negocio (<paramref name="memberIds"/>),
    /// o cualquier otra cosa, cuenta como «Todos».
    /// </summary>
    public static SellerFilter Parse(string? text, IEnumerable<int> memberIds)
    {
        var value = text?.Trim();
        if (string.Equals(value, OwnerSlug, StringComparison.OrdinalIgnoreCase))
        {
            return SellerFilter.Owner;
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && memberIds.Contains(id)
            ? SellerFilter.Member(id)
            : SellerFilter.All;
    }

    /// <summary>«Todos», «Tú» o el nombre del vendedor adicional.</summary>
    public static string Label(SellerFilter filter, IReadOnlyList<SellerOption> sellers) => filter.Kind switch
    {
        SellerFilterKind.Owner => OwnerLabel,
        SellerFilterKind.Member => sellers.FirstOrDefault(s => s.Id == filter.MemberId)?.Name ?? "Vendedor",
        _ => "Todos",
    };

    /// <summary>Etiqueta del chip: como <see cref="Label"/>, con «(desactivado)» si ese vendedor adicional ya no está activo.</summary>
    public static string ChipLabel(SellerFilter filter, IReadOnlyList<SellerOption> sellers) =>
        filter.Kind == SellerFilterKind.Member && sellers.FirstOrDefault(s => s.Id == filter.MemberId) is { IsActive: false } inactive
            ? $"{inactive.Name} (desactivado)"
            : Label(filter, sellers);

    /// <summary>Opciones de los chips: «Todos», «Tú» y cada vendedor adicional.</summary>
    public static IReadOnlyList<SellerFilter> Options(IReadOnlyList<SellerOption> sellers) =>
        [SellerFilter.All, SellerFilter.Owner, .. sellers.Select(s => SellerFilter.Member(s.Id))];

    /// <summary>
    /// Vendedores adicionales del negocio (activos primero, luego por nombre), también los desactivados: sus ventas
    /// siguen en el historial. Vacío ⇒ el dueño ve Ventas como antes de la 8.5 (sin chips ni etiquetas).
    /// </summary>
    public static Task<List<SellerOption>> ListAsync(AppDbContext db, int merchantId, CancellationToken cancellationToken) =>
        db.MerchantMembers.AsNoTracking()
            .Where(m => m.MerchantId == merchantId)
            .OrderByDescending(m => m.IsActive).ThenBy(m => m.DisplayName).ThenBy(m => m.Id)
            .Select(m => new SellerOption(m.Id, m.DisplayName, m.IsActive))
            .ToListAsync(cancellationToken);
}

/// <summary>
/// Quién mira las ventas (8.5): el dueño (<see cref="OwnMemberId"/> nulo) ve las del negocio y puede filtrar por
/// vendedor; el vendedor adicional solo ve las que él cobró, sin importar el <c>?vendedor=</c> de la URL.
/// </summary>
public sealed record SalesViewer(int MerchantId, int? OwnMemberId)
{
    public bool IsSeller => OwnMemberId is not null;

    /// <summary>El vendedor adicional siempre ve lo suyo; el dueño, lo que pidió.</summary>
    public SellerFilter Effective(SellerFilter requested) =>
        OwnMemberId is { } memberId ? SellerFilter.Member(memberId) : requested;

    /// <summary>
    /// Por el tenant de la petición: <see cref="ITenantContext.MemberId"/> ya falla cerrado (un vendedor adicional sin
    /// claim de miembro queda con un id que no existe y no ve nada).
    /// </summary>
    public static SalesViewer For(int merchantId, ITenantContext tenant) => new(merchantId, tenant.MemberId);
}

public static class SaleSellerScope
{
    /// <summary>
    /// Ventas que puede abrir la petición: el vendedor adicional solo las suyas (las demás dan 404); el dueño, todas
    /// las de su negocio (eso ya lo pone el filtro multi-tenant). Lo usan el detalle, la pantalla del QR, WhatsApp y
    /// <c>/api/sales/{id}</c>.
    /// </summary>
    public static IQueryable<Sale> VisibleTo(this IQueryable<Sale> sales, ITenantContext tenant) =>
        tenant.MemberId is { } memberId ? sales.Where(s => s.SellerMemberId == memberId) : sales;

    public static IQueryable<Sale> BySeller(this IQueryable<Sale> sales, SellerFilter filter) => filter.Kind switch
    {
        SellerFilterKind.Owner => sales.Where(s => s.SellerMemberId == null),
        SellerFilterKind.Member => sales.Where(s => s.SellerMemberId == filter.MemberId),
        _ => sales,
    };

    /// <summary>Pagos de las ventas de ese vendedor (el pago no guarda quién cobró: sale de su venta).</summary>
    public static IQueryable<Payment> BySeller(this IQueryable<Payment> payments, AppDbContext db, SellerFilter filter)
    {
        if (filter.IsAll)
        {
            return payments;
        }

        var sales = db.Sales.BySeller(filter);
        return payments.Where(p => sales.Any(s => s.Id == p.SaleId));
    }
}
