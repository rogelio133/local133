using Local133.Domain.Common;
using Local133.Domain.Waitlist;

namespace Local133.UnitTests.Common;

/// <summary>Token de las ligas de invitación, compartido por la lista de espera (7.1) y los vendedores adicionales (8.3).</summary>
public class InvitationTokenTests
{
    [Fact]
    public void Token_nuevo_tiene_43_caracteres_base64url()
    {
        var token = InvitationToken.New();

        Assert.Equal(InvitationToken.Length, token.Length);
        Assert.True(InvitationToken.HasShape(token));
        Assert.DoesNotContain('=', token);
        Assert.DoesNotContain('+', token);
        Assert.DoesNotContain('/', token);
    }

    [Fact]
    public void Hash_es_sha256_en_hexadecimal_minusculas()
    {
        // SHA-256 de "abc".
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", InvitationToken.Hash("abc"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("corto")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa!")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Otra_forma_no_es_token(string? token) => Assert.False(InvitationToken.HasShape(token));

    [Fact]
    public void La_invitacion_de_la_lista_usa_el_mismo_token()
    {
        var token = InvitationToken.New();

        Assert.Equal(InvitationToken.Hash(token), Invitation.HashToken(token));
        Assert.True(Invitation.HasTokenShape(token));
        Assert.Equal(InvitationToken.Length, Invitation.TokenLength);
    }
}
