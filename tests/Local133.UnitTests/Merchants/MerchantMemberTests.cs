using Local133.Domain.Merchants;

namespace Local133.UnitTests.Merchants;

/// <summary>Vendedor adicional (8.2): alta con nombre válido, desactivar y reactivar.</summary>
public class MerchantMemberTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    private static MerchantMember Member() => MerchantMember.Create(7, "user-2", "Juan Pérez", "owner-1", Now);

    [Fact]
    public void Alta_activa_con_el_nombre_normalizado()
    {
        var member = MerchantMember.Create(7, "user-2", "  José   Núñez ", "owner-1", Now);

        Assert.Equal(7, member.MerchantId);
        Assert.Equal("user-2", member.UserId);
        Assert.Equal("José Núñez", member.DisplayName);
        Assert.Equal("owner-1", member.InvitedByUserId);
        Assert.True(member.IsActive);
        Assert.Equal(Now, member.CreatedAt);
        Assert.Null(member.DeactivatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ma. José")]
    [InlineData("Juan 2")]
    public void Nombre_invalido_se_rechaza(string name) =>
        Assert.Throws<ArgumentException>(() => MerchantMember.Create(7, "user-2", name, "owner-1", Now));

    [Fact]
    public void Nombre_demasiado_largo_se_rechaza() =>
        Assert.Throws<ArgumentException>(() =>
            MerchantMember.Create(7, "user-2", new string('a', PersonName.MaxLength + 1), "owner-1", Now));

    [Fact]
    public void Sin_negocio_usuario_o_dueno_se_rechaza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MerchantMember.Create(0, "user-2", "Juan", "owner-1", Now));
        Assert.Throws<ArgumentException>(() => MerchantMember.Create(7, " ", "Juan", "owner-1", Now));
        Assert.Throws<ArgumentException>(() => MerchantMember.Create(7, "user-2", "Juan", "", Now));
    }

    [Fact]
    public void Desactivar_guarda_la_fecha_y_no_se_repite()
    {
        var member = Member();

        Assert.True(member.Deactivate(Now.AddDays(1)));
        Assert.False(member.Deactivate(Now.AddDays(2)));

        Assert.False(member.IsActive);
        Assert.Equal(Now.AddDays(1), member.DeactivatedAt);
    }

    [Fact]
    public void Reactivar_limpia_la_fecha_y_no_se_repite()
    {
        var member = Member();
        Assert.False(member.Reactivate());
        member.Deactivate(Now.AddDays(1));

        Assert.True(member.Reactivate());
        Assert.False(member.Reactivate());

        Assert.True(member.IsActive);
        Assert.Null(member.DeactivatedAt);
    }
}
