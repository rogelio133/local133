using System.Text.Json.Serialization;

namespace Local133.Web.Notifications;

/// <summary>Tipo de aviso (toast). Success e Info se borran solos; Warning y Error se quedan hasta cerrarlos.</summary>
public enum NotificationKind
{
    Success,
    Info,
    Warning,
    Error,
}

/// <summary>Aviso que se muestra como toast de Bootstrap en la siguiente página (ver <see cref="NotificationExtensions"/>).</summary>
public sealed record Notification(NotificationKind Kind, string Message)
{
    /// <summary>Milisegundos que dura en pantalla un aviso que se borra solo (igual que en <c>wwwroot/js/notifications.js</c>).</summary>
    public const int AutoHideDelayMs = 5000;

    [JsonIgnore]
    public bool AutoHide => Kind is NotificationKind.Success or NotificationKind.Info;

    /// <summary>Los que se quedan interrumpen al lector de pantalla (<c>alert</c>); los demás, no (<c>status</c>).</summary>
    [JsonIgnore]
    public string Role => AutoHide ? "status" : "alert";

    [JsonIgnore]
    public string Slug => Kind.ToString().ToLowerInvariant();

    [JsonIgnore]
    public string CssClass => Kind switch
    {
        NotificationKind.Success => "text-bg-success",
        NotificationKind.Info => "text-bg-info",
        NotificationKind.Warning => "text-bg-warning",
        _ => "text-bg-danger",
    };

    [JsonIgnore]
    public string Icon => Kind switch
    {
        NotificationKind.Success => "bi-check-circle-fill",
        NotificationKind.Info => "bi-info-circle-fill",
        NotificationKind.Warning => "bi-exclamation-triangle-fill",
        _ => "bi-x-octagon-fill",
    };

    /// <summary>Fondo oscuro ⇒ botón de cerrar claro.</summary>
    [JsonIgnore]
    public bool DarkBackground => Kind is NotificationKind.Success or NotificationKind.Error;
}
