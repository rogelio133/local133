namespace Local133.Domain.Notifications;

/// <summary>Quién recibe «pago recibido» (M1) y cómo.</summary>
/// <param name="UserId"><c>AspNetUsers.Id</c>.</param>
/// <param name="IsOwnerOfSellerSale">Es el dueño y cobró un vendedor adicional: el aviso dice «Cobró Juan».</param>
/// <param name="HideAmounts">Sus preferencias piden ocultar el monto (P2).</param>
public sealed record PaymentPushRecipient(string UserId, bool IsOwnerOfSellerSale, bool HideAmounts);

/// <summary>El vendedor adicional que cobró la venta.</summary>
/// <param name="UserId"><c>MerchantMember.UserId</c>.</param>
/// <param name="IsActive">Desactivado ⇒ ya no recibe nada del negocio.</param>
/// <param name="Preferences">Sus preferencias; <c>null</c> = valores por defecto.</param>
public sealed record SaleSeller(string UserId, bool IsActive, NotificationPreferences? Preferences);

/// <summary>
/// Reglas de «pago recibido» (M1, 9.2). Venta del dueño ⇒ al dueño si tiene «Cobros». Venta de un vendedor adicional ⇒
/// al vendedor si está activo y tiene «Cobros», y al dueño si tiene «Cobros de tus vendedores adicionales» (D3). Los
/// interruptores son independientes. Sin fila de preferencias valen los de
/// <see cref="NotificationPreferences.Defaults"/>.
/// </summary>
public static class PaymentPushRecipients
{
    /// <param name="ownerUserId"><c>Merchant.UserId</c>.</param>
    /// <param name="ownerPreferences">Preferencias del dueño; <c>null</c> = valores por defecto.</param>
    /// <param name="chargedBySeller">La venta lleva <c>SellerMemberId</c>.</param>
    /// <param name="seller">El vendedor adicional, si cobró uno y existe.</param>
    public static IReadOnlyList<PaymentPushRecipient> Resolve(
        string ownerUserId, NotificationPreferences? ownerPreferences, bool chargedBySeller, SaleSeller? seller)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerUserId);
        var owner = ownerPreferences ?? NotificationPreferences.Defaults(ownerUserId);
        var recipients = new List<PaymentPushRecipient>(2);

        if (!chargedBySeller)
        {
            if (owner.Payments)
            {
                recipients.Add(new PaymentPushRecipient(ownerUserId, IsOwnerOfSellerSale: false, owner.HideAmounts));
            }

            return recipients;
        }

        if (seller is { IsActive: true } && seller.UserId != ownerUserId)
        {
            var sellerPreferences = seller.Preferences ?? NotificationPreferences.Defaults(seller.UserId);
            if (sellerPreferences.Payments)
            {
                recipients.Add(new PaymentPushRecipient(seller.UserId, IsOwnerOfSellerSale: false, sellerPreferences.HideAmounts));
            }
        }

        if (owner.PaymentsBySellers)
        {
            recipients.Add(new PaymentPushRecipient(ownerUserId, IsOwnerOfSellerSale: true, owner.HideAmounts));
        }

        return recipients;
    }
}
