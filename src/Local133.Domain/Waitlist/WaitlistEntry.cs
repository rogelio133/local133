using System.Text.RegularExpressions;
using Local133.Domain.Common;
using Local133.Domain.Legal;
using Local133.Domain.Merchants;

namespace Local133.Domain.Waitlist;

/// <summary>
/// Persona anotada en la lista de espera (7.1). No es de un vendedor: sin filtro multi-tenant; <see cref="MerchantId"/>
/// solo se llena al registrarse, para la pantalla del admin.
/// </summary>
public partial class WaitlistEntry : Entity
{
    public const int BusinessTypeMaxLength = 60;

    /// <summary>Normalizado con <see cref="WaitlistEmail.Normalize"/>; único.</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>Mismas reglas que <see cref="PersonName"/>.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Giro del negocio, texto libre corto.</summary>
    public string? BusinessType { get; private set; }

    /// <summary>Código de quien la recomendó (con la forma de <see cref="Merchants.ReferralCode"/>; no se revisa que exista).</summary>
    public string? ReferralCode { get; private set; }

    /// <summary>
    /// Versión del aviso de privacidad que aceptó al anotarse; <c>null</c> si la anotó el admin (D7): la acepta al
    /// crear su cuenta.
    /// </summary>
    public string? PrivacyNoticeVersion { get; private set; }

    public DateTimeOffset? PrivacyNoticeAcceptedAt { get; private set; }

    /// <summary>La anotó el admin al invitarla directamente (D7), sin pasar por el formulario.</summary>
    public bool AddedByAdmin { get; private set; }

    public WaitlistStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? InvitedAt { get; private set; }

    public DateTimeOffset? RegisteredAt { get; private set; }

    public DateTimeOffset? DiscardedAt { get; private set; }

    /// <summary>Cuenta que se creó con la invitación.</summary>
    public int? MerchantId { get; private set; }

    /// <summary>
    /// Alta en la lista. Normaliza el correo, el nombre y el giro; un código de referido con forma inválida se descarta
    /// (no impide anotarse).
    /// </summary>
    /// <exception cref="ArgumentException">Correo vacío o muy largo, nombre inválido o giro muy largo.</exception>
    public static WaitlistEntry Create(
        string email, string name, string? businessType, string? referralCode, string privacyNoticeVersion, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(privacyNoticeVersion);
        if (privacyNoticeVersion.Length > LegalDocuments.VersionMaxLength)
        {
            throw new ArgumentException("Versión del aviso demasiado larga.", nameof(privacyNoticeVersion));
        }

        var entry = Build(email, name, businessType, referralCode, now);
        entry.PrivacyNoticeVersion = privacyNoticeVersion;
        entry.PrivacyNoticeAcceptedAt = now;
        return entry;
    }

    /// <summary>Entrada que crea el admin para invitar a alguien que no se anotó (D7).</summary>
    public static WaitlistEntry CreateByAdmin(string email, string name, DateTimeOffset now)
    {
        var entry = Build(email, name, businessType: null, referralCode: null, now);
        entry.AddedByAdmin = true;
        return entry;
    }

    private static WaitlistEntry Build(
        string email, string name, string? businessType, string? referralCode, DateTimeOffset now)
    {
        var normalizedEmail = WaitlistEmail.Normalize(email);
        if (normalizedEmail.Length == 0 || normalizedEmail.Length > WaitlistEmail.MaxLength || !normalizedEmail.Contains('@'))
        {
            throw new ArgumentException("El correo no es válido.", nameof(email));
        }

        if (!PersonName.IsValid(name))
        {
            throw new ArgumentException("El nombre solo lleva letras y espacios.", nameof(name));
        }

        var trimmedBusiness = string.IsNullOrWhiteSpace(businessType) ? null : Spaces().Replace(businessType.Trim(), " ");
        if (trimmedBusiness is { Length: > BusinessTypeMaxLength })
        {
            throw new ArgumentException($"El giro admite hasta {BusinessTypeMaxLength} caracteres.", nameof(businessType));
        }

        var code = Merchants.ReferralCode.Normalize(referralCode);

        return new WaitlistEntry
        {
            Email = normalizedEmail,
            Name = PersonName.Normalize(name),
            BusinessType = trimmedBusiness,
            ReferralCode = Merchants.ReferralCode.IsValid(code) ? code : null,
            Status = WaitlistStatus.Pending,
            CreatedAt = now,
        };
    }

    /// <summary>Se puede invitar (o reenviar); también una descartada: el admin puede cambiar de opinión.</summary>
    public bool CanInvite => Status is WaitlistStatus.Pending or WaitlistStatus.Invited or WaitlistStatus.Discarded;

    public bool CanDiscard => Status is WaitlistStatus.Pending or WaitlistStatus.Invited;

    /// <summary>Se le mandó una invitación (la primera o una reenviada).</summary>
    public void MarkInvited(DateTimeOffset now)
    {
        if (!CanInvite)
        {
            throw new InvalidOperationException($"No se puede invitar a una entrada {Status}.");
        }

        Status = WaitlistStatus.Invited;
        InvitedAt = now;
        DiscardedAt = null;
    }

    /// <summary>Se revocó su invitación: vuelve a la fila.</summary>
    public void ReturnToPending()
    {
        if (Status != WaitlistStatus.Invited)
        {
            throw new InvalidOperationException($"Solo una entrada invitada vuelve a la fila (está {Status}).");
        }

        Status = WaitlistStatus.Pending;
        InvitedAt = null;
    }

    /// <summary>Creó su cuenta con la invitación.</summary>
    public void MarkRegistered(int merchantId, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(merchantId);
        if (Status is WaitlistStatus.Registered or WaitlistStatus.Discarded)
        {
            throw new InvalidOperationException($"La entrada ya está {Status}.");
        }

        Status = WaitlistStatus.Registered;
        RegisteredAt = now;
        MerchantId = merchantId;
    }

    public void Discard(DateTimeOffset now)
    {
        if (!CanDiscard)
        {
            throw new InvalidOperationException($"No se puede descartar una entrada {Status}.");
        }

        Status = WaitlistStatus.Discarded;
        DiscardedAt = now;
        InvitedAt = null;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
