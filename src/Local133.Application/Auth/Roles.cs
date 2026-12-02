namespace Local133.Application.Auth;

/// <summary>Nombres de los roles de Identity (sembrados en las migraciones <c>Identity</c> y <c>AdditionalSellersModel</c>).</summary>
public static class Roles
{
    public const string Merchant = "Merchant";
    public const string Admin = "Admin";

    /// <summary>
    /// Vendedor adicional (Fase 8): cobra y ve sus ventas dentro del negocio de un dueño (<see cref="Merchant"/>), por
    /// la política <c>MerchantArea</c>. Sembrado en la migración <c>AdditionalSellersModel</c>.
    /// </summary>
    public const string Seller = "Seller";
}
