namespace Local133.Web.Areas.Merchant.Models;

/// <summary>
/// Inicio del vendedor adicional (/app, 8.6): saludo con su nombre, el negocio para el que cobra, si puede cobrar y su
/// resumen del día. Sin checklist, tarjeta del plan ni avisos del dueño; el de P6 lo pinta el banner del plan.
/// </summary>
/// <param name="Blocked">El negocio no puede cobrar por su estatus o su cuenta bancaria (texto sin liga).</param>
/// <param name="CanCharge">Puede cobrar: el negocio puede y el plan incluye vendedores adicionales.</param>
/// <param name="Today">Su resumen del día; <c>null</c> si el negocio todavía no cobra.</param>
public sealed record SellerHomeViewModel(
    string DisplayName, string? BusinessName, ChargeBlockedNotice? Blocked, bool CanCharge, DaySummaryViewModel? Today);
