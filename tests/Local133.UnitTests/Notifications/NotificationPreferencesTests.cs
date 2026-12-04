using Local133.Domain.Notifications;

namespace Local133.UnitTests.Notifications;

/// <summary>Preferencias de notificaciones (9.2, 9.4 y 9.6): valores por defecto y cambios.</summary>
public class NotificationPreferencesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Por_defecto_avisa_los_cobros_y_muestra_los_montos()
    {
        var preferences = NotificationPreferences.Defaults("user-1");

        Assert.Equal("user-1", preferences.UserId);
        Assert.True(preferences.Payments);
        Assert.True(preferences.PaymentsBySellers);
        Assert.False(preferences.HideAmounts);
        Assert.True(preferences.SummariesAndRewards);
        Assert.True(preferences.AdminOperations);
    }

    [Fact]
    public void Sin_usuario_no_hay_preferencias()
    {
        Assert.Throws<ArgumentException>(() => NotificationPreferences.Defaults(" "));
    }

    [Fact]
    public void Update_cambia_los_cinco_interruptores()
    {
        var preferences = NotificationPreferences.Defaults("user-1");

        preferences.Update(payments: false, paymentsBySellers: false, hideAmounts: true, summariesAndRewards: false, adminOperations: false, Now);

        Assert.False(preferences.Payments);
        Assert.False(preferences.PaymentsBySellers);
        Assert.True(preferences.HideAmounts);
        Assert.False(preferences.SummariesAndRewards);
        Assert.False(preferences.AdminOperations);
        Assert.Equal(Now, preferences.UpdatedAt);
    }
}
