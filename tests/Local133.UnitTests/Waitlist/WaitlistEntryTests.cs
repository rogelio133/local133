using Local133.Domain.Legal;
using Local133.Domain.Waitlist;

namespace Local133.UnitTests.Waitlist;

/// <summary>Alta en la lista de espera (normalización) y transiciones de la entrada (7.1).</summary>
public class WaitlistEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 18, 0, 0, TimeSpan.Zero);

    private static WaitlistEntry Pending(string email = "ana@prueba.mx") =>
        WaitlistEntry.Create(email, "Ana López", null, null, LegalDocuments.CurrentPrivacyNoticeVersion, Now);

    [Fact]
    public void El_alta_normaliza_correo_nombre_giro_y_codigo()
    {
        var entry = WaitlistEntry.Create(
            "  Ana.Lopez@Prueba.MX ", "  Ana   López ", "  Tacos   al pastor ", "abc-234", "v1", Now);

        Assert.Equal("ana.lopez@prueba.mx", entry.Email);
        Assert.Equal("Ana López", entry.Name);
        Assert.Equal("Tacos al pastor", entry.BusinessType);
        Assert.Equal("ABC234", entry.ReferralCode);
        Assert.Equal("v1", entry.PrivacyNoticeVersion);
        Assert.Equal(Now, entry.PrivacyNoticeAcceptedAt);
        Assert.Equal(WaitlistStatus.Pending, entry.Status);
        Assert.Equal(Now, entry.CreatedAt);
    }

    [Fact]
    public void Un_codigo_con_forma_invalida_se_descarta_sin_impedir_el_alta()
    {
        var entry = WaitlistEntry.Create("ana@prueba.mx", "Ana", " ", "ABC10I", "v1", Now);

        Assert.Null(entry.ReferralCode);
        Assert.Null(entry.BusinessType);
    }

    [Theory]
    [InlineData("", "Ana")]
    [InlineData("sin-arroba", "Ana")]
    [InlineData("ana@prueba.mx", "Ana 2")]
    [InlineData("ana@prueba.mx", "")]
    public void Datos_invalidos_no_crean_la_entrada(string email, string name)
    {
        Assert.Throws<ArgumentException>(() => WaitlistEntry.Create(email, name, null, null, "v1", Now));
    }

    [Fact]
    public void La_que_anota_el_admin_no_tiene_aviso_aceptado()
    {
        var entry = WaitlistEntry.CreateByAdmin(" Luis@Prueba.mx", "Luis", Now);

        Assert.Equal("luis@prueba.mx", entry.Email);
        Assert.True(entry.AddedByAdmin);
        Assert.Null(entry.PrivacyNoticeVersion);
        Assert.Null(entry.PrivacyNoticeAcceptedAt);
        Assert.Equal(WaitlistStatus.Pending, entry.Status);
    }

    [Fact]
    public void Un_giro_de_mas_de_60_no_se_acepta()
    {
        Assert.Throws<ArgumentException>(() =>
            WaitlistEntry.Create("ana@prueba.mx", "Ana", new string('a', 61), null, "v1", Now));
    }

    [Fact]
    public void Invitar_y_revocar_la_regresa_a_la_fila()
    {
        var entry = Pending();

        entry.MarkInvited(Now.AddHours(1));
        Assert.Equal(WaitlistStatus.Invited, entry.Status);
        Assert.Equal(Now.AddHours(1), entry.InvitedAt);

        entry.ReturnToPending();
        Assert.Equal(WaitlistStatus.Pending, entry.Status);
        Assert.Null(entry.InvitedAt);
    }

    [Fact]
    public void Reenviar_vuelve_a_marcarla_invitada()
    {
        var entry = Pending();
        entry.MarkInvited(Now);

        entry.MarkInvited(Now.AddDays(8));

        Assert.Equal(Now.AddDays(8), entry.InvitedAt);
    }

    [Fact]
    public void Registrada_guarda_el_vendedor_y_ya_no_se_invita_ni_se_descarta()
    {
        var entry = Pending();
        entry.MarkInvited(Now);

        entry.MarkRegistered(42, Now.AddDays(1));

        Assert.Equal(WaitlistStatus.Registered, entry.Status);
        Assert.Equal(42, entry.MerchantId);
        Assert.Equal(Now.AddDays(1), entry.RegisteredAt);
        Assert.False(entry.CanInvite);
        Assert.False(entry.CanDiscard);
        Assert.Throws<InvalidOperationException>(() => entry.MarkInvited(Now));
        Assert.Throws<InvalidOperationException>(() => entry.Discard(Now));
        Assert.Throws<InvalidOperationException>(() => entry.MarkRegistered(43, Now));
    }

    [Fact]
    public void Descartada_no_se_registra_ni_vuelve_a_la_fila_pero_se_puede_invitar()
    {
        var entry = Pending();

        entry.Discard(Now);

        Assert.Equal(WaitlistStatus.Discarded, entry.Status);
        Assert.Equal(Now, entry.DiscardedAt);
        Assert.Throws<InvalidOperationException>(() => entry.MarkRegistered(1, Now));
        Assert.Throws<InvalidOperationException>(() => entry.ReturnToPending());
        Assert.Throws<InvalidOperationException>(() => entry.Discard(Now));

        entry.MarkInvited(Now.AddDays(1));
        Assert.Equal(WaitlistStatus.Invited, entry.Status);
        Assert.Null(entry.DiscardedAt);
    }

    [Fact]
    public void Solo_una_invitada_vuelve_a_la_fila()
    {
        Assert.Throws<InvalidOperationException>(() => Pending().ReturnToPending());
    }

    [Fact]
    public void El_correo_se_compara_sin_mayusculas_ni_espacios()
    {
        Assert.True(WaitlistEmail.AreSame(" Ana@Prueba.mx", "ana@prueba.MX "));
        Assert.False(WaitlistEmail.AreSame("ana@prueba.mx", "otra@prueba.mx"));
        Assert.False(WaitlistEmail.AreSame("", ""));
    }
}
