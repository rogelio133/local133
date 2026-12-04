using Local133.Domain.Notifications;

namespace Local133.UnitTests.Notifications;

/// <summary>Qué avisos del sitio salen también por push al dueño (9.4) y con qué interruptor.</summary>
public class NotificationPushPolicyTests
{
    [Theory]
    [InlineData(NotificationType.BankAccountActive)]
    [InlineData(NotificationType.BankAccountError)]
    [InlineData(NotificationType.SubscriptionPaid)]
    [InlineData(NotificationType.SubscriptionUpcoming)]
    [InlineData(NotificationType.TrialEnding)]
    [InlineData(NotificationType.PlanDaysEnding)]
    [InlineData(NotificationType.SubscriptionDueToday)]
    [InlineData(NotificationType.SubscriptionGrace)]
    [InlineData(NotificationType.PlanExpired)]
    [InlineData(NotificationType.PlanExpiredFollowUp)]
    public void Cuenta_y_plan_siempre_salen(NotificationType type)
    {
        Assert.Equal(NoticePushCategory.Always, NotificationPushPolicy.CategoryOf(type));
        Assert.True(NotificationPushPolicy.ShouldPush(type, Prefs(summariesAndRewards: false)));
    }

    [Theory]
    [InlineData(NotificationType.ReferralRewardGranted)]
    [InlineData(NotificationType.ReferralRewardPending)]
    [InlineData(NotificationType.ReferralRewardSkipped)]
    [InlineData(NotificationType.MonthlySummary)]
    [InlineData(NotificationType.ProDaysGranted)]
    public void Resumenes_y_premios_dependen_de_su_interruptor(NotificationType type)
    {
        Assert.Equal(NoticePushCategory.SummariesAndRewards, NotificationPushPolicy.CategoryOf(type));
        Assert.True(NotificationPushPolicy.ShouldPush(type, NotificationPreferences.Defaults("owner")));
        Assert.False(NotificationPushPolicy.ShouldPush(type, Prefs(summariesAndRewards: false)));
    }

    [Theory]
    [InlineData(NotificationType.Welcome)]
    [InlineData(NotificationType.PlanChangeAnnouncement)]
    public void Bienvenida_y_anuncio_no_salen_por_push(NotificationType type)
    {
        Assert.Equal(NoticePushCategory.None, NotificationPushPolicy.CategoryOf(type));
        Assert.False(NotificationPushPolicy.ShouldPush(type, NotificationPreferences.Defaults("owner")));
    }

    [Fact]
    public void Cada_tipo_tiene_una_categoria_decidida()
    {
        // Un tipo nuevo cae en None sin querer: esta lista obliga a decidirlo aquí.
        var undecided = Enum.GetValues<NotificationType>()
            .Where(t => NotificationPushPolicy.CategoryOf(t) == NoticePushCategory.None)
            .ToArray();

        Assert.Equal([NotificationType.PlanChangeAnnouncement, NotificationType.Welcome], undecided);
    }

    private static NotificationPreferences Prefs(bool summariesAndRewards)
    {
        var preferences = NotificationPreferences.Defaults("owner");
        preferences.Update(payments: true, paymentsBySellers: true, hideAmounts: false, summariesAndRewards, adminOperations: true, DateTimeOffset.UnixEpoch);
        return preferences;
    }
}
