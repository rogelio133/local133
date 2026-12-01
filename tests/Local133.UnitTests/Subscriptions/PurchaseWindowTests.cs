using Local133.Domain.Subscriptions;
using static Local133.UnitTests.Subscriptions.PlanStatusTests;

namespace Local133.UnitTests.Subscriptions;

/// <summary>
/// Ventana de compra (2026-11-28): con plan vigente solo se compra 3 días antes de vencer (15 en el anual); en la prueba,
/// la gracia y vencido, siempre; con Básico que no es anual, Pro cuando quiera.
/// </summary>
public class PurchaseWindowTests
{
    private const int GraceDays = 5;

    private static PurchaseAvailability At(Subscription subscription, DateTimeOffset now) =>
        PurchaseWindow.For(subscription, subscription.StatusAt(now, GraceDays), now);

    /// <summary>Prueba vencida en octubre y un pago el 20 de noviembre a las 10:00 (vence el 20 del mes siguiente).</summary>
    private static Subscription Paid(SubscriptionPlan plan, SubscriptionPackage package)
    {
        var subscription = Subscription.StartTrial(1, Mx(2026, 10, 1, 10), trialDays: 15);
        subscription.AddPaidPeriod(plan, package, Mx(2026, 11, 20, 10), GraceDays, subscriptionChargeId: 1);
        return subscription;
    }

    [Fact]
    public void En_el_onboarding_esta_abierta_y_es_la_primera_compra()
    {
        // Ajustes 2026-11-30: puede pagar antes de su primer cobro; lo pagado espera a que termine la prueba.
        var availability = At(new Subscription(), Mx(2026, 11, 20, 10));

        Assert.True(availability.IsOpen);
        Assert.Null(availability.OpensOn);
        Assert.True(availability.IsFirstPurchase);
        Assert.True(availability.Allows(SubscriptionPlan.Basic));
        Assert.True(availability.Allows(SubscriptionPlan.Pro));
    }

    [Fact]
    public void En_la_prueba_siempre_esta_abierta_y_es_la_primera_compra()
    {
        var subscription = Subscription.StartTrial(1, Mx(2026, 11, 1, 10), trialDays: 15);

        var availability = At(subscription, Mx(2026, 11, 2, 10));

        Assert.True(availability.IsOpen);
        Assert.Null(availability.OpensOn);
        Assert.True(availability.IsFirstPurchase);
        Assert.True(availability.Allows(SubscriptionPlan.Basic));
        Assert.True(availability.Allows(SubscriptionPlan.Pro));
    }

    [Fact]
    public void En_la_prueba_con_Basico_mensual_pagado_espera_su_ventana_pero_puede_subir_a_Pro()
    {
        var subscription = Subscription.StartTrial(1, Mx(2026, 11, 1, 10), trialDays: 15);
        subscription.AddPaidPeriod(SubscriptionPlan.Basic, SubscriptionPackage.OneMonth, Mx(2026, 11, 5, 10), GraceDays, 1);

        // Básico del 16/11 al 16/12 (10:00): último día el 16/12, la ventana abre el 13/12.
        var availability = At(subscription, Mx(2026, 11, 5, 11));

        Assert.False(availability.IsOpen);
        Assert.Equal(new DateOnly(2026, 12, 13), availability.OpensOn);
        Assert.False(availability.IsFirstPurchase);
        Assert.False(availability.Allows(SubscriptionPlan.Basic));
        Assert.True(availability.Allows(SubscriptionPlan.Pro));
    }

    [Fact]
    public void Pro_mensual_abre_3_dias_antes_de_vencer()
    {
        var subscription = Paid(SubscriptionPlan.Pro, SubscriptionPackage.OneMonth);

        var before = At(subscription, Mx(2026, 12, 16, 23));
        Assert.False(before.IsOpen);
        Assert.Equal(new DateOnly(2026, 12, 17), before.OpensOn);
        Assert.False(before.Allows(SubscriptionPlan.Pro));
        Assert.False(before.Allows(SubscriptionPlan.Basic));

        var open = At(subscription, Mx(2026, 12, 17, 0));
        Assert.True(open.IsOpen);
        Assert.Null(open.OpensOn);
        Assert.True(open.Allows(SubscriptionPlan.Basic));
        Assert.False(open.IsFirstPurchase);
    }

    [Fact]
    public void El_anual_abre_15_dias_antes_de_vencer()
    {
        var subscription = Paid(SubscriptionPlan.Pro, SubscriptionPackage.Annual);

        var before = At(subscription, Mx(2027, 11, 4, 10));
        Assert.False(before.IsOpen);
        Assert.Equal(new DateOnly(2027, 11, 5), before.OpensOn);

        Assert.True(At(subscription, Mx(2027, 11, 5, 10)).IsOpen);
    }

    [Fact]
    public void Basico_mensual_puede_subir_a_Pro_en_cualquier_momento()
    {
        var availability = At(Paid(SubscriptionPlan.Basic, SubscriptionPackage.OneMonth), Mx(2026, 11, 21, 10));

        Assert.False(availability.IsOpen);
        Assert.True(availability.CanUpgradeToPro);
        Assert.True(availability.Allows(SubscriptionPlan.Pro));
        Assert.False(availability.Allows(SubscriptionPlan.Basic));
        Assert.Equal(new DateOnly(2026, 12, 17), availability.OpensOn);
    }

    [Fact]
    public void Basico_anual_solo_sube_a_Pro_en_su_ventana()
    {
        var subscription = Paid(SubscriptionPlan.Basic, SubscriptionPackage.Annual);

        var availability = At(subscription, Mx(2026, 11, 21, 10));
        Assert.False(availability.CanUpgradeToPro);
        Assert.False(availability.Allows(SubscriptionPlan.Pro));
        Assert.Equal(new DateOnly(2027, 11, 5), availability.OpensOn);

        Assert.True(At(subscription, Mx(2027, 11, 5, 10)).Allows(SubscriptionPlan.Pro));
    }

    [Fact]
    public void Los_dias_de_premio_despues_del_anual_no_le_quitan_los_15_dias()
    {
        var subscription = Paid(SubscriptionPlan.Pro, SubscriptionPackage.Annual);
        subscription.AddDaysPeriod(SubscriptionPeriodKind.ReferralReward, SubscriptionPlan.Pro, 10, Mx(2026, 12, 1, 10), GraceDays);

        // Pro hasta el 30/11/2027: la ventana abre el 15/11.
        var availability = At(subscription, Mx(2027, 11, 14, 10));
        Assert.False(availability.IsOpen);
        Assert.Equal(new DateOnly(2027, 11, 15), availability.OpensOn);
    }

    [Fact]
    public void Los_dias_de_transicion_abren_3_dias_antes_y_Pro_cuando_quiera()
    {
        var subscription = Subscription.StartTrial(1, Mx(2026, 10, 1, 10), trialDays: 15);
        subscription.AddDaysPeriod(SubscriptionPeriodKind.Transition, SubscriptionPlan.Basic, 15, Mx(2026, 12, 1, 10), GraceDays);

        // Básico del 1/12 al 16/12 (10:00): la ventana abre el 13/12.
        var availability = At(subscription, Mx(2026, 12, 2, 10));
        Assert.False(availability.IsOpen);
        Assert.Equal(new DateOnly(2026, 12, 13), availability.OpensOn);
        Assert.True(availability.Allows(SubscriptionPlan.Pro));
        Assert.True(availability.IsFirstPurchase);
    }

    [Fact]
    public void En_la_gracia_y_vencido_siempre_esta_abierta()
    {
        var subscription = Paid(SubscriptionPlan.Basic, SubscriptionPackage.OneMonth);

        var grace = At(subscription, Mx(2026, 12, 22, 10));
        Assert.True(grace.IsOpen);
        Assert.True(grace.Allows(SubscriptionPlan.Basic));

        var expired = At(subscription, Mx(2027, 1, 10, 10));
        Assert.True(expired.IsOpen);
        Assert.True(expired.Allows(SubscriptionPlan.Pro));
        Assert.False(expired.IsFirstPurchase);
    }

    [Fact]
    public void Vencido_sin_haber_pagado_es_la_primera_compra()
    {
        var subscription = Subscription.StartTrial(1, Mx(2026, 10, 1, 10), trialDays: 15);

        var availability = At(subscription, Mx(2026, 11, 20, 10));

        Assert.True(availability.IsOpen);
        Assert.True(availability.IsFirstPurchase);
    }
}
