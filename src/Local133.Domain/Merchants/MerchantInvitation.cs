using Local133.Domain.Common;
using Local133.Domain.Waitlist;

namespace Local133.Domain.Merchants;

/// <summary>
/// Invitación del dueño a un vendedor adicional (8.3): de un solo uso, vence a los <see cref="Lifetime"/> (P1) y solo
/// sirve para su <see cref="Email"/> (P2). Entidad de negocio: lleva <see cref="MerchantId"/> y el filtro de tenant
/// (la búsqueda anónima por token va sin él). En la base solo queda el hash del token.
/// </summary>
public class MerchantInvitation : Entity
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public int MerchantId { get; private set; }

    /// <summary>Correo normalizado (<see cref="WaitlistEmail.Normalize"/>): solo ese correo puede aceptarla.</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>Nombre que escribió el dueño (<see cref="PersonName"/>, normalizado); se propone en el alta.</summary>
    public string DisplayName { get; private set; } = string.Empty;

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Dueño que invitó.</summary>
    public string CreatedByUserId { get; private set; } = string.Empty;

    /// <summary>Vendedor adicional que se creó al aceptarla; nulo mientras no se usa.</summary>
    public int? MerchantMemberId { get; private set; }

    /// <summary>Crea la invitación y regresa también el token en claro (solo para armar la liga y el correo).</summary>
    /// <exception cref="ArgumentException">El correo o el nombre no son válidos.</exception>
    public static (MerchantInvitation Invitation, string Token) Issue(
        int merchantId, string email, string displayName, string createdByUserId, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(merchantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdByUserId);
        if (!IsValidEmail(email))
        {
            throw new ArgumentException("El correo del vendedor adicional no es válido.", nameof(email));
        }
        if (!PersonName.IsValid(displayName))
        {
            throw new ArgumentException("El nombre del vendedor adicional no es válido.", nameof(displayName));
        }

        var token = InvitationToken.New();
        var invitation = new MerchantInvitation
        {
            MerchantId = merchantId,
            Email = WaitlistEmail.Normalize(email),
            DisplayName = PersonName.Normalize(displayName),
            TokenHash = InvitationToken.Hash(token),
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
            CreatedByUserId = createdByUserId,
        };
        return (invitation, token);
    }

    /// <summary>Correo con forma mínima (el formulario ya lo valida con <c>[EmailAddress]</c>).</summary>
    public static bool IsValidEmail(string? email)
    {
        var normalized = WaitlistEmail.Normalize(email);
        var at = normalized.IndexOf('@');
        return normalized.Length is > 0 and <= WaitlistEmail.MaxLength
            && at > 0 && at == normalized.LastIndexOf('@') && at < normalized.Length - 1
            && !normalized.Any(char.IsWhiteSpace);
    }

    /// <summary>Sin usar, sin revocar y antes de <see cref="ExpiresAt"/> (en el instante exacto ya venció).</summary>
    public bool IsUsable(DateTimeOffset now) => UsedAt is null && RevokedAt is null && now < ExpiresAt;

    /// <summary>Sin usar ni revocar, aunque ya haya vencido (P5: las vigentes cuentan contra el límite).</summary>
    public bool IsOpen => UsedAt is null && RevokedAt is null;

    /// <summary>
    /// La marca como usada por <paramref name="memberId"/>; regresa <c>false</c> si ya no estaba vigente. El alta
    /// (<c>AccountRegistration.CreateSellerAsync</c>) hace lo mismo con una actualización condicional en la base, para
    /// que dos altas con el mismo token no pasen las dos.
    /// </summary>
    public bool MarkUsed(int memberId, DateTimeOffset now)
    {
        if (!IsUsable(now))
        {
            return false;
        }

        UsedAt = now;
        MerchantMemberId = memberId;
        return true;
    }

    /// <summary>Revoca la invitación; regresa <c>false</c> si ya estaba usada o revocada.</summary>
    public bool Revoke(DateTimeOffset now)
    {
        if (!IsOpen)
        {
            return false;
        }

        RevokedAt = now;
        return true;
    }
}
