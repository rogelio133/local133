using System.Security.Cryptography;
using System.Text;

namespace Local133.Domain.Common;

/// <summary>
/// Token de las ligas de invitación (lista de espera, 7.1, y vendedores adicionales, 8.3): 32 bytes aleatorios en
/// base64url. En la base solo se guarda su SHA-256; el token en claro solo existe en el correo y en la liga.
/// </summary>
public static class InvitationToken
{
    /// <summary>SHA-256 en hexadecimal.</summary>
    public const int HashLength = 64;

    /// <summary>Token en base64url de 32 bytes, sin relleno: 43 caracteres.</summary>
    public const int Length = 43;

    private const int Bytes = 32;

    /// <summary>Token nuevo en claro.</summary>
    public static string New() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(Bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Hash con el que se guarda y se busca el token.</summary>
    public static string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
    }

    /// <summary>Forma de un token emitido (43 caracteres base64url): las ligas con otra forma ni se buscan.</summary>
    public static bool HasShape(string? token) =>
        token is { Length: Length } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
