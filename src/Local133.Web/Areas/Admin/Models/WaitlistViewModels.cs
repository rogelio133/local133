using System.ComponentModel.DataAnnotations;
using Local133.Domain.Merchants;
using Local133.Domain.Waitlist;
using Local133.Web.Models;

namespace Local133.Web.Areas.Admin.Models;

/// <summary>Filtro de estatus de la lista de espera (7.1); por defecto, las pendientes.</summary>
public static class WaitlistStatusFilters
{
    public const string QueryKey = "estatus";
    public const string AllSlug = "todas";

    public static readonly WaitlistStatus[] All =
        [WaitlistStatus.Pending, WaitlistStatus.Invited, WaitlistStatus.Registered, WaitlistStatus.Discarded];

    /// <summary><c>null</c> = todas. Sin valor (o desconocido) ⇒ pendientes.</summary>
    public static WaitlistStatus? Parse(string? slug) => slug?.Trim().ToLowerInvariant() switch
    {
        AllSlug => null,
        "invitadas" => WaitlistStatus.Invited,
        "registradas" => WaitlistStatus.Registered,
        "descartadas" => WaitlistStatus.Discarded,
        _ => WaitlistStatus.Pending,
    };

    public static string Slug(WaitlistStatus? status) => status switch
    {
        null => AllSlug,
        WaitlistStatus.Invited => "invitadas",
        WaitlistStatus.Registered => "registradas",
        WaitlistStatus.Discarded => "descartadas",
        _ => "pendientes",
    };

    public static string Label(WaitlistStatus status) => status switch
    {
        WaitlistStatus.Pending => "Pendientes",
        WaitlistStatus.Invited => "Invitadas",
        WaitlistStatus.Registered => "Registradas",
        _ => "Descartadas",
    };

    public static string Badge(WaitlistStatus status) => status switch
    {
        WaitlistStatus.Pending => "text-bg-warning",
        WaitlistStatus.Invited => "text-bg-info",
        WaitlistStatus.Registered => "text-bg-success",
        _ => "text-bg-secondary",
    };

    public static string BadgeText(WaitlistStatus status) => status switch
    {
        WaitlistStatus.Pending => "Pendiente",
        WaitlistStatus.Invited => "Invitada",
        WaitlistStatus.Registered => "Registrada",
        _ => "Descartada",
    };
}

public sealed record WaitlistFilters(string? Query, WaitlistStatus? Status)
{
    public const int QueryMaxLength = 100;
}

public sealed record WaitlistRow(
    int Id,
    string Name,
    string Email,
    string? BusinessType,
    string? ReferralCode,
    bool AddedByAdmin,
    WaitlistStatus Status,
    string CreatedAtText,
    string? InvitationText,
    bool InvitationExpired,
    int? MerchantId)
{
    public bool CanInvite => Status is WaitlistStatus.Pending or WaitlistStatus.Discarded;
    public bool CanResend => Status == WaitlistStatus.Invited;
    public bool CanRevoke => Status == WaitlistStatus.Invited;
    public bool CanDiscard => Status is WaitlistStatus.Pending or WaitlistStatus.Invited;
}

public sealed record WaitlistListViewModel(
    WaitlistFilters Filters,
    IReadOnlyList<WaitlistRow> Rows,
    PageInfo Page,
    IReadOnlyDictionary<WaitlistStatus, int> Counts)
{
    public const int PageSize = 20;

    public string UrlFor(int page) => WaitlistUrls.List(Filters.Query, Filters.Status, page);
}

public static class WaitlistUrls
{
    public const string Base = "/admin/lista-de-espera";

    public static string List(string? query, WaitlistStatus? status, int? page = null) =>
        Base + AdminQueryString.Build(
            ("q", query),
            (WaitlistStatusFilters.QueryKey, status == WaitlistStatus.Pending ? null : WaitlistStatusFilters.Slug(status)),
            (PageInfo.QueryKey, AdminQueryString.Page(page)));

    public static string Invite(int id) => $"{Base}/{id}/invitar";
    public static string Revoke(int id) => $"{Base}/{id}/revocar";
    public static string Discard(int id) => $"{Base}/{id}/descartar";
    public const string InviteNew = Base + "/nueva";
}

/// <summary>Formulario «Invitar a alguien nuevo» (D7).</summary>
public sealed class WaitlistInviteNewInput
{
    [Required(ErrorMessage = "Escribe el correo.")]
    [EmailAddress(ErrorMessage = "El correo no es válido.")]
    [StringLength(WaitlistEmail.MaxLength)]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Escribe el nombre.")]
    [StringLength(PersonName.MaxLength)]
    [RegularExpression(PersonName.Pattern, ErrorMessage = "Escribe solo letras y espacios.")]
    public string? Name { get; set; }
}
