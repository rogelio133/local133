using Local133.Domain.Waitlist;

namespace Local133.Web.Identity;

/// <summary>
/// Cookie con el token de la invitación (7.1), escrita por <c>/invitacion/{token}</c>. Sobrevive el viaje a Google o
/// Facebook en el alta con proveedor externo. Dura lo que le queda a la invitación; se borra al crear la cuenta.
/// </summary>
public static class InvitationCookie
{
    public const string Name = "l133_inv";

    /// <summary>Token de la cookie si tiene la forma de uno emitido; si no, <c>null</c>.</summary>
    public static string? Read(HttpRequest request)
    {
        var token = request.Cookies[Name];
        return Invitation.HasTokenShape(token) ? token : null;
    }

    public static void Write(HttpResponse response, string token, TimeSpan remaining) =>
        response.Cookies.Append(Name, token, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = response.HttpContext.Request.IsHttps,
            MaxAge = remaining > TimeSpan.Zero ? remaining : TimeSpan.FromMinutes(1),
            Path = "/",
        });

    public static void Delete(HttpResponse response)
    {
        if (response.HttpContext.Request.Cookies.ContainsKey(Name))
        {
            response.Cookies.Delete(Name, new CookieOptions { Path = "/" });
        }
    }
}
