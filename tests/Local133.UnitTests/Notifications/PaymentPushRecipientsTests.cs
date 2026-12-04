using Local133.Domain.Notifications;

namespace Local133.UnitTests.Notifications;

/// <summary>A quién avisa «pago recibido» (M1, 9.2) según quién cobró y las preferencias de cada uno.</summary>
public class PaymentPushRecipientsTests
{
    private const string Owner = "owner";
    private const string Seller = "seller";
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);

    private static NotificationPreferences Prefs(string userId, bool payments = true, bool bySellers = true, bool hide = false)
    {
        var preferences = NotificationPreferences.Defaults(userId);
        preferences.Update(payments, bySellers, hide, summariesAndRewards: true, adminOperations: true, Now);
        return preferences;
    }

    [Fact]
    public void Venta_del_dueno_sin_preferencias_le_avisa_con_monto()
    {
        var recipients = PaymentPushRecipients.Resolve(Owner, null, chargedBySeller: false, seller: null);

        var recipient = Assert.Single(recipients);
        Assert.Equal(new PaymentPushRecipient(Owner, IsOwnerOfSellerSale: false, HideAmounts: false), recipient);
    }

    [Fact]
    public void Venta_del_dueno_con_cobros_apagados_no_avisa()
    {
        var recipients = PaymentPushRecipients.Resolve(Owner, Prefs(Owner, payments: false), chargedBySeller: false, seller: null);

        Assert.Empty(recipients);
    }

    [Fact]
    public void Venta_del_dueno_no_depende_de_los_cobros_de_sus_vendedores()
    {
        var recipients = PaymentPushRecipients.Resolve(Owner, Prefs(Owner, bySellers: false), chargedBySeller: false, seller: null);

        Assert.Single(recipients);
    }

    [Fact]
    public void Venta_de_un_vendedor_avisa_al_vendedor_y_al_dueno()
    {
        var recipients = PaymentPushRecipients.Resolve(
            Owner, null, chargedBySeller: true, new SaleSeller(Seller, IsActive: true, Preferences: null));

        Assert.Equal(
            [
                new PaymentPushRecipient(Seller, IsOwnerOfSellerSale: false, HideAmounts: false),
                new PaymentPushRecipient(Owner, IsOwnerOfSellerSale: true, HideAmounts: false),
            ],
            recipients);
    }

    [Fact]
    public void El_dueno_sin_cobros_de_sus_vendedores_no_recibe_los_de_ellos()
    {
        var recipients = PaymentPushRecipients.Resolve(
            Owner, Prefs(Owner, bySellers: false), chargedBySeller: true, new SaleSeller(Seller, true, null));

        Assert.Equal(Seller, Assert.Single(recipients).UserId);
    }

    [Fact]
    public void El_dueno_con_cobros_apagados_sigue_recibiendo_los_de_sus_vendedores()
    {
        var recipients = PaymentPushRecipients.Resolve(
            Owner, Prefs(Owner, payments: false), chargedBySeller: true, new SaleSeller(Seller, true, null));

        Assert.Contains(recipients, r => r.UserId == Owner && r.IsOwnerOfSellerSale);
    }

    [Fact]
    public void El_vendedor_con_cobros_apagados_no_recibe_nada()
    {
        var recipients = PaymentPushRecipients.Resolve(
            Owner, null, chargedBySeller: true, new SaleSeller(Seller, true, Prefs(Seller, payments: false)));

        Assert.Equal(Owner, Assert.Single(recipients).UserId);
    }

    [Fact]
    public void El_vendedor_desactivado_no_recibe_nada()
    {
        var recipients = PaymentPushRecipients.Resolve(
            Owner, null, chargedBySeller: true, new SaleSeller(Seller, IsActive: false, Preferences: null));

        Assert.Equal(Owner, Assert.Single(recipients).UserId);
    }

    [Fact]
    public void Venta_de_un_vendedor_que_ya_no_existe_solo_avisa_al_dueno()
    {
        var recipients = PaymentPushRecipients.Resolve(Owner, null, chargedBySeller: true, seller: null);

        var recipient = Assert.Single(recipients);
        Assert.True(recipient.IsOwnerOfSellerSale);
    }

    [Fact]
    public void Ocultar_montos_es_por_persona()
    {
        var recipients = PaymentPushRecipients.Resolve(
            Owner, Prefs(Owner, hide: true), chargedBySeller: true, new SaleSeller(Seller, true, Prefs(Seller)));

        Assert.False(recipients.Single(r => r.UserId == Seller).HideAmounts);
        Assert.True(recipients.Single(r => r.UserId == Owner).HideAmounts);
    }
}
