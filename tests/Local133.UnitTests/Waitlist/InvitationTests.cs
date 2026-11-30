using Local133.Domain.Waitlist;

namespace Local133.UnitTests.Waitlist;

/// <summary>Invitación: token, hash, vigencia de 7 días, uso y revocación (7.1).</summary>
public class InvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 18, 0, 0, TimeSpan.Zero);

    private static WaitlistEntry Entry() =>
        WaitlistEntry.Create("Ana@Prueba.mx", "Ana", null, null, "v1", Now);

    [Fact]
    public void Emitir_guarda_el_hash_y_no_el_token()
    {
        var (invitation, token) = Invitation.Issue(Entry(), "admin-1", Now);

        Assert.True(Invitation.HasTokenShape(token));
        Assert.Equal(Invitation.HashToken(token), invitation.TokenHash);
        Assert.Equal(Invitation.TokenHashLength, invitation.TokenHash.Length);
        Assert.DoesNotContain(token, invitation.TokenHash);
        Assert.Equal("ana@prueba.mx", invitation.Email);
        Assert.Equal("admin-1", invitation.CreatedByUserId);
        Assert.Equal(Now.AddDays(7), invitation.ExpiresAt);
    }

    [Fact]
    public void Cada_invitacion_lleva_un_token_distinto()
    {
        var (_, first) = Invitation.Issue(Entry(), "admin-1", Now);
        var (_, second) = Invitation.Issue(Entry(), "admin-1", Now);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Vigente_hasta_antes_del_vencimiento_exacto()
    {
        var (invitation, _) = Invitation.Issue(Entry(), "admin-1", Now);

        Assert.True(invitation.IsUsable(Now));
        Assert.True(invitation.IsUsable(invitation.ExpiresAt.AddTicks(-1)));
        Assert.False(invitation.IsUsable(invitation.ExpiresAt));
    }

    [Fact]
    public void Revocada_ya_no_sirve_ni_se_revoca_otra_vez()
    {
        var (invitation, _) = Invitation.Issue(Entry(), "admin-1", Now);

        Assert.True(invitation.Revoke(Now.AddHours(1)));

        Assert.False(invitation.IsUsable(Now.AddHours(2)));
        Assert.Equal(Now.AddHours(1), invitation.RevokedAt);
        Assert.False(invitation.Revoke(Now.AddHours(3)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("corto")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa+")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Ligas_con_otra_forma_no_son_token(string? token)
    {
        Assert.False(Invitation.HasTokenShape(token));
    }

    [Fact]
    public void El_hash_es_estable()
    {
        Assert.Equal(Invitation.HashToken("abc"), Invitation.HashToken("abc"));
        Assert.NotEqual(Invitation.HashToken("abc"), Invitation.HashToken("abd"));
    }
}
