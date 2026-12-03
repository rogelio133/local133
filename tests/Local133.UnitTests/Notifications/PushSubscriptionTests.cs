using Local133.Domain.Notifications.Push;

namespace Local133.UnitTests.Notifications;

/// <summary>Dispositivo suscrito a push (9.1): alta, reasignación a otra sesión u otro usuario y fallas seguidas.</summary>
public class PushSubscriptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid Session = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string Endpoint = "https://fcm.googleapis.com/fcm/send/abc";

    private static PushSubscription Subscription() =>
        PushSubscription.Create("user-1", Session, Endpoint, "p256dh", "auth", "Chrome en Android", Now);

    [Fact]
    public void Alta_ligada_al_usuario_y_a_la_sesion()
    {
        var subscription = Subscription();

        Assert.Equal("user-1", subscription.UserId);
        Assert.Equal(Session, subscription.SessionId);
        Assert.Equal(Endpoint, subscription.Endpoint);
        Assert.Equal("Chrome en Android", subscription.DeviceLabel);
        Assert.Equal(Now, subscription.CreatedAt);
        Assert.Null(subscription.LastSuccessAt);
        Assert.Equal(0, subscription.FailureCount);
    }

    [Fact]
    public void Sin_sesion_no_se_crea()
    {
        Assert.Throws<ArgumentException>(() =>
            PushSubscription.Create("user-1", Guid.Empty, Endpoint, "p256dh", "auth", "Chrome", Now));
        Assert.Throws<ArgumentException>(() =>
            PushSubscription.Create(" ", Session, Endpoint, "p256dh", "auth", "Chrome", Now));
    }

    [Fact]
    public void Reasignar_a_otra_sesion_del_mismo_usuario_conserva_su_historia_y_borra_las_fallas()
    {
        var subscription = Subscription();
        subscription.MarkSuccess(Now);
        subscription.MarkFailure();
        var newSession = Guid.NewGuid();

        subscription.Reassign("user-1", newSession, "p256dh-2", "auth-2", "Chrome en Android", Now.AddDays(1));

        Assert.Equal(newSession, subscription.SessionId);
        Assert.Equal("p256dh-2", subscription.P256dh);
        Assert.Equal("auth-2", subscription.Auth);
        Assert.Equal(0, subscription.FailureCount);
        Assert.Equal(Now, subscription.CreatedAt);
        Assert.Equal(Now, subscription.LastSuccessAt);
    }

    [Fact]
    public void Reasignar_a_otro_usuario_empieza_de_cero()
    {
        var subscription = Subscription();
        subscription.MarkSuccess(Now);

        subscription.Reassign("user-2", Guid.NewGuid(), "p256dh", "auth", "Edge en Windows", Now.AddDays(2));

        Assert.Equal("user-2", subscription.UserId);
        Assert.Equal("Edge en Windows", subscription.DeviceLabel);
        Assert.Equal(Now.AddDays(2), subscription.CreatedAt);
        Assert.Null(subscription.LastSuccessAt);
    }

    [Fact]
    public void A_la_quinta_falla_seguida_hay_que_borrarla_y_un_exito_reinicia_la_cuenta()
    {
        var subscription = Subscription();
        for (var i = 1; i < PushSubscription.MaxConsecutiveFailures; i++)
        {
            Assert.False(subscription.MarkFailure());
        }

        subscription.MarkSuccess(Now);
        Assert.Equal(0, subscription.FailureCount);

        for (var i = 1; i < PushSubscription.MaxConsecutiveFailures; i++)
        {
            Assert.False(subscription.MarkFailure());
        }

        Assert.True(subscription.MarkFailure());
    }

    [Fact]
    public void La_etiqueta_se_recorta_al_tope()
    {
        var subscription = PushSubscription.Create("user-1", Session, Endpoint, "p", "a", new string('x', 100), Now);

        Assert.Equal(PushSubscription.DeviceLabelMaxLength, subscription.DeviceLabel.Length);
    }
}
