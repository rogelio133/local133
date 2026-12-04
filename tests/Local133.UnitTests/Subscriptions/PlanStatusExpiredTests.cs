using Local133.Domain.Subscriptions;
using static Local133.UnitTests.Subscriptions.PlanStatusTests;

namespace Local133.UnitTests.Subscriptions;

/// <summary>
/// Cuándo vence el plan y «venció en las últimas 24 h» (A12, 9.6): con un periodo pagado, al terminar la gracia; con la
/// prueba (sin gracia), al terminar la prueba.
/// </summary>
public class PlanStatusExpiredTests
{
    private const int GraceDays = 5;

    /// <summary>19 de noviembre de 2026, 15:00 en México: empieza la prueba de 30 días (termina el 19/dic 15:00).</summary>
    private static readonly DateTimeOffset Activated = Mx(2026, 11, 19, 15);

    private static readonly DateTimeOffset TrialEnd = Mx(2026, 12, 19, 15);

    [Fact]
    public void La_prueba_vence_al_terminar_sin_gracia()
    {
        var subscription = Subscription.StartTrial(1, Activated, trialDays: 30);
        var now = TrialEnd.AddHours(1);

        var status = subscription.StatusAt(now, GraceDays);

        Assert.Equal(PlanTier.Expired, status.Tier);
        Assert.Equal(TrialEnd, status.ExpiresAt);
        Assert.True(status.ExpiredBetween(now.AddHours(-24), now));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(23, true)]
    [InlineData(24, false)] // venció justo en «desde» (excluido): lo contó la corrida anterior
    [InlineData(25, false)]
    public void Solo_cuenta_lo_que_vencio_en_la_ventana(int hoursAgo, bool expected)
    {
        var subscription = Subscription.StartTrial(1, Activated, trialDays: 30);
        var now = TrialEnd.AddHours(hoursAgo);

        var status = subscription.StatusAt(now, GraceDays);

        Assert.Equal(expected, status.ExpiredBetween(now.AddHours(-24), now));
    }

    [Fact]
    public void Lo_pagado_vence_al_terminar_la_gracia_y_no_antes()
    {
        var subscription = Subscription.StartTrial(1, Activated, trialDays: 30);
        subscription.AddPaidPeriod(SubscriptionPlan.Pro, SubscriptionPackage.OneMonth, Mx(2026, 12, 1, 10), GraceDays, 1);
        var paidEnd = subscription.Periods.Max(p => p.EndsAt);

        var inGrace = subscription.StatusAt(paidEnd.AddHours(2), GraceDays);
        Assert.Equal(PlanTier.Grace, inGrace.Tier);
        Assert.False(inGrace.ExpiredBetween(paidEnd.AddHours(-22), paidEnd.AddHours(2)));

        var graceEnd = inGrace.GraceEndsAt!.Value;
        var expired = subscription.StatusAt(graceEnd.AddHours(3), GraceDays);
        Assert.Equal(PlanTier.Expired, expired.Tier);
        Assert.Equal(graceEnd, expired.ExpiresAt);
        Assert.True(expired.ExpiredBetween(graceEnd.AddHours(-21), graceEnd.AddHours(3)));
    }

    [Fact]
    public void Vigente_u_onboarding_nunca_vencio()
    {
        var subscription = Subscription.StartTrial(1, Activated, trialDays: 30);
        var now = Mx(2026, 12, 1, 9);

        Assert.False(subscription.StatusAt(now, GraceDays).ExpiredBetween(now.AddHours(-24), now));
        Assert.False(PlanStatus.Onboarding.ExpiredBetween(now.AddHours(-24), now));
        Assert.Null(PlanStatus.Onboarding.ExpiresAt);
    }
}
