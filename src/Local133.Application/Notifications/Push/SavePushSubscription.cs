using System.Text.RegularExpressions;
using FluentValidation;
using Local133.Domain.Notifications.Push;

namespace Local133.Application.Notifications.Push;

/// <summary>
/// Lo que manda el navegador al suscribirse (<c>PushSubscription.toJSON()</c> sin el anidado <c>keys</c>).
/// </summary>
public sealed record SavePushSubscriptionCommand(string? Endpoint, string? P256dh, string? Auth);

public sealed partial class SavePushSubscriptionCommandValidator : AbstractValidator<SavePushSubscriptionCommand>
{
    public const string InvalidMessage = "El navegador mandó una suscripción que no es válida.";

    public SavePushSubscriptionCommandValidator()
    {
        RuleFor(c => c.Endpoint)
            .Must(IsValidEndpoint).WithMessage(InvalidMessage);
        RuleFor(c => c.P256dh)
            .Must(k => IsBase64Url(k, PushSubscription.P256dhLength)).WithMessage(InvalidMessage);
        RuleFor(c => c.Auth)
            .Must(k => IsBase64Url(k, PushSubscription.AuthLength)).WithMessage(InvalidMessage);
    }

    /// <summary>URL https absoluta, sin credenciales y dentro del tope de la columna.</summary>
    public static bool IsValidEndpoint(string? endpoint) =>
        !string.IsNullOrEmpty(endpoint)
        && endpoint.Length <= PushSubscription.EndpointMaxLength
        && Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(uri.UserInfo);

    /// <summary>
    /// base64url sin relleno del largo exacto. Algunos navegadores viejos mandan relleno «=»; se quita antes
    /// (<see cref="NormalizeKey"/>).
    /// </summary>
    public static bool IsBase64Url(string? key, int length)
    {
        var normalized = NormalizeKey(key);
        return normalized.Length == length && Base64UrlRegex().IsMatch(normalized);
    }

    public static string NormalizeKey(string? key) => (key ?? string.Empty).Trim().TrimEnd('=');

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex Base64UrlRegex();
}

/// <summary>Altas y bajas de «este dispositivo» (9.1). Un usuario solo toca las suyas.</summary>
public interface IPushSubscriptions
{
    /// <summary>
    /// Alta o reasignación por <c>Endpoint</c>: si el navegador ya estaba suscrito (con otra sesión u otro usuario),
    /// pasa a este usuario y a esta sesión.
    /// </summary>
    /// <returns>La etiqueta del dispositivo («Chrome en Android»).</returns>
    /// <exception cref="FluentValidation.ValidationException">La suscripción no es válida.</exception>
    Task<string> SaveAsync(
        string userId, Guid sessionId, SavePushSubscriptionCommand command, string? userAgent,
        CancellationToken cancellationToken = default);

    /// <summary>Borra la suscripción si es del usuario; si no existe o es de otro, no hace nada.</summary>
    Task DeleteAsync(string userId, string? endpoint, CancellationToken cancellationToken = default);

    /// <summary>El endpoint es del usuario y de su sesión vigente (para el aviso de prueba).</summary>
    Task<bool> IsCurrentAsync(string userId, Guid sessionId, string? endpoint, CancellationToken cancellationToken = default);

    /// <summary>Etiqueta del dispositivo suscrito en esta sesión («Chrome en Android»), o <c>null</c>.</summary>
    Task<string?> CurrentDeviceLabelAsync(string userId, Guid sessionId, CancellationToken cancellationToken = default);
}
