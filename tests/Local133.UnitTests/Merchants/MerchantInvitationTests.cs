using Local133.Domain.Common;
using Local133.Domain.Merchants;

namespace Local133.UnitTests.Merchants;

/// <summary>Invitación a un vendedor adicional (8.3): token, vigencia de 7 días (P1), correo (P2), uso y revocación.</summary>
public class MerchantInvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    private static (MerchantInvitation Invitation, string Token) Issue(
        string email = "  Juan@Prueba.MX ", string name = "  Juan   Pérez ") =>
        MerchantInvitation.Issue(7, email, name, "duena-1", Now);

    [Fact]
    public void Emitir_guarda_el_hash_y_datos_normalizados()
    {
        var (invitation, token) = Issue();

        Assert.True(InvitationToken.HasShape(token));
        Assert.Equal(InvitationToken.Hash(token), invitation.TokenHash);
        Assert.Equal(InvitationToken.HashLength, invitation.TokenHash.Length);
        Assert.Equal(7, invitation.MerchantId);
        Assert.Equal("juan@prueba.mx", invitation.Email);
        Assert.Equal("Juan Pérez", invitation.DisplayName);
        Assert.Equal("duena-1", invitation.CreatedByUserId);
        Assert.Equal(Now.AddDays(7), invitation.ExpiresAt);
        Assert.Null(invitation.MerchantMemberId);
    }

    [Fact]
    public void Cada_invitacion_lleva_un_token_distinto() =>
        Assert.NotEqual(Issue().Token, Issue().Token);

    [Theory]
    [InlineData("")]
    [InlineData("sin-arroba")]
    [InlineData("@prueba.mx")]
    [InlineData("juan@")]
    [InlineData("juan@@prueba.mx")]
    [InlineData("juan perez@prueba.mx")]
    public void Correo_invalido_no_se_emite(string email) =>
        Assert.Throws<ArgumentException>(() => Issue(email: email));

    [Theory]
    [InlineData("")]
    [InlineData("Juan123")]
    [InlineData("Ma. José")]
    public void Nombre_invalido_no_se_emite(string name) =>
        Assert.Throws<ArgumentException>(() => Issue(name: name));

    [Fact]
    public void Vigente_hasta_antes_del_vencimiento_exacto()
    {
        var (invitation, _) = Issue();

        Assert.True(invitation.IsUsable(Now));
        Assert.True(invitation.IsUsable(Now.AddDays(7).AddTicks(-1)));
        Assert.False(invitation.IsUsable(Now.AddDays(7)));
    }

    [Fact]
    public void Usada_deja_de_servir_y_guarda_el_miembro()
    {
        var (invitation, _) = Issue();

        Assert.True(invitation.MarkUsed(42, Now.AddHours(1)));

        Assert.False(invitation.IsUsable(Now.AddHours(2)));
        Assert.False(invitation.IsOpen);
        Assert.Equal(42, invitation.MerchantMemberId);
        Assert.Equal(Now.AddHours(1), invitation.UsedAt);
        Assert.False(invitation.MarkUsed(43, Now.AddHours(2)));
        Assert.False(invitation.Revoke(Now.AddHours(2)));
    }

    [Fact]
    public void Vencida_no_se_puede_usar()
    {
        var (invitation, _) = Issue();

        Assert.False(invitation.MarkUsed(42, Now.AddDays(7)));
        Assert.Null(invitation.UsedAt);
        Assert.True(invitation.IsOpen);
    }

    [Fact]
    public void Revocada_deja_de_servir_una_sola_vez()
    {
        var (invitation, _) = Issue();

        Assert.True(invitation.Revoke(Now.AddHours(1)));

        Assert.False(invitation.IsUsable(Now.AddHours(1)));
        Assert.False(invitation.Revoke(Now.AddHours(2)));
        Assert.False(invitation.MarkUsed(42, Now.AddHours(2)));
        Assert.Equal(Now.AddHours(1), invitation.RevokedAt);
    }
}
