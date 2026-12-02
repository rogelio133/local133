namespace Local133.Application.Auth;

/// <summary>Claims propios que se agregan a la cookie al iniciar sesión.</summary>
public static class AppClaimTypes
{
    /// <summary>
    /// Id del <c>Merchant</c> del usuario: el suyo (dueño) o el del negocio al que pertenece (vendedor adicional
    /// activo). Define el tenant de la petición.
    /// </summary>
    public const string MerchantId = "local133:merchant_id";

    /// <summary>Id del <c>MerchantMember</c> (solo vendedores adicionales activos, 8.2).</summary>
    public const string MemberId = "local133:member_id";

    /// <summary>
    /// Id de la sesión (8.1, sesión única): debe coincidir con <c>ApplicationUser.CurrentSessionId</c> en cada
    /// petición; si no, la sesión se abrió en otro dispositivo y esta queda fuera.
    /// </summary>
    public const string SessionId = "local133:sid";
}
