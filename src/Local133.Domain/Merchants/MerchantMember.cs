using Local133.Domain.Common;

namespace Local133.Domain.Merchants;

/// <summary>
/// Vendedor adicional (rol <c>Seller</c>, Fase 8): una persona con su propia cuenta que cobra dentro del negocio del
/// dueño. Es otro usuario del mismo tenant: lleva <see cref="MerchantId"/> y el filtro global de EF Core. Un usuario
/// pertenece a un solo negocio (índice único en <see cref="UserId"/>), y el dueño nunca es un miembro: sigue siendo
/// <see cref="Merchant.UserId"/>.
/// </summary>
public class MerchantMember : Entity
{
    public int MerchantId { get; private set; }

    /// <summary><c>AspNetUsers.Id</c> del vendedor adicional.</summary>
    public string UserId { get; private set; } = string.Empty;

    /// <summary>Nombre de la persona (<see cref="PersonName"/>, normalizado); lo escribe el dueño al invitar.</summary>
    public string DisplayName { get; private set; } = string.Empty;

    /// <summary><c>false</c> = desactivado por el dueño: no entra al negocio ni cobra.</summary>
    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Última desactivación; <c>null</c> mientras está activo.</summary>
    public DateTimeOffset? DeactivatedAt { get; private set; }

    /// <summary>Dueño que lo invitó.</summary>
    public string InvitedByUserId { get; private set; } = string.Empty;

    public static MerchantMember Create(
        int merchantId, string userId, string displayName, string invitedByUserId, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(merchantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(invitedByUserId);
        if (!PersonName.IsValid(displayName))
        {
            throw new ArgumentException("El nombre del vendedor adicional no es válido.", nameof(displayName));
        }

        return new MerchantMember
        {
            MerchantId = merchantId,
            UserId = userId,
            DisplayName = PersonName.Normalize(displayName),
            IsActive = true,
            CreatedAt = now,
            InvitedByUserId = invitedByUserId,
        };
    }

    /// <summary>Lo desactiva; regresa <c>false</c> si ya estaba desactivado.</summary>
    public bool Deactivate(DateTimeOffset now)
    {
        if (!IsActive)
        {
            return false;
        }

        IsActive = false;
        DeactivatedAt = now;
        return true;
    }

    /// <summary>
    /// Lo reactiva; regresa <c>false</c> si ya estaba activo. El límite del plan lo revisa quien llama (8.4).
    /// </summary>
    public bool Reactivate()
    {
        if (IsActive)
        {
            return false;
        }

        IsActive = true;
        DeactivatedAt = null;
        return true;
    }
}
