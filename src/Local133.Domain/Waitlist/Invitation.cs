using System.Security.Cryptography;
using System.Text;
using Local133.Domain.Common;

namespace Local133.Domain.Waitlist;

/// <summary>
/// Invitación para crear cuenta (7.1): de un solo uso, vence a los <see cref="Lifetime"/> y solo sirve para el correo de
/// su entrada. En la base solo queda el hash del token; el token en claro solo existe en el correo.
/// </summary>
public class Invitation : Entity
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>SHA-256 en hexadecimal.</summary>
    public const int TokenHashLength = 64;

    /// <summary>Token en base64url de 32 bytes, sin relleno: 43 caracteres.</summary>
    public const int TokenLength = 43;

    private const int TokenBytes = 32;

    public int WaitlistEntryId { get; private set; }

    /// <summary>Copia normalizada del correo de la entrada.</summary>
    public string Email { get; private set; } = string.Empty;

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Admin que invitó.</summary>
    public string CreatedByUserId { get; private set; } = string.Empty;

    /// <summary>Crea la invitación de la entrada y regresa también el token en claro (solo para armar el correo).</summary>
    public static (Invitation Invitation, string Token) Issue(WaitlistEntry entry, string createdByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdByUserId);

        var token = Base64UrlEncode(RandomNumberGenerator.GetBytes(TokenBytes));
        var invitation = new Invitation
        {
            WaitlistEntryId = entry.Id,
            Email = entry.Email,
            TokenHash = HashToken(token),
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
            CreatedByUserId = createdByUserId,
        };
        return (invitation, token);
    }

    /// <summary>Sin usar, sin revocar y antes de <see cref="ExpiresAt"/> (en el instante exacto ya venció).</summary>
    public bool IsUsable(DateTimeOffset now) => UsedAt is null && RevokedAt is null && now < ExpiresAt;

    /// <summary>Revoca la invitación; regresa <c>false</c> si ya estaba usada o revocada.</summary>
    public bool Revoke(DateTimeOffset now)
    {
        if (UsedAt is not null || RevokedAt is not null)
        {
            return false;
        }

        RevokedAt = now;
        return true;
    }

    /// <summary>Hash con el que se guarda y se busca el token.</summary>
    public static string HashToken(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
    }

    /// <summary>Forma de un token emitido (43 caracteres base64url): las ligas con otra forma ni se buscan.</summary>
    public static bool HasTokenShape(string? token) =>
        token is { Length: TokenLength } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
