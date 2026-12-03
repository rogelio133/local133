using Local133.Domain.Alerts;

namespace Local133.UnitTests.Alerts;

/// <summary>Ventana de los contadores en memoria de A1, A3 y firmas inválidas (9.3).</summary>
public class SlidingWindowCounterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Cuenta_solo_lo_que_cae_dentro_de_la_ventana()
    {
        var counter = new SlidingWindowCounter(TimeSpan.FromHours(1));
        counter.Record(Now.AddMinutes(-11));
        counter.Record(Now.AddMinutes(-9));
        counter.Record(Now.AddMinutes(-1));
        counter.Record(Now);

        Assert.Equal(3, counter.CountSince(Now, TimeSpan.FromMinutes(10)));
        Assert.Equal(4, counter.CountSince(Now, TimeSpan.FromMinutes(15)));
    }

    [Fact]
    public void Justo_en_el_borde_de_la_ventana_ya_no_cuenta()
    {
        var counter = new SlidingWindowCounter(TimeSpan.FromHours(1));
        counter.Record(Now.AddMinutes(-10));

        Assert.Equal(0, counter.CountSince(Now, TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void Olvida_lo_que_sale_de_la_retencion()
    {
        var counter = new SlidingWindowCounter(TimeSpan.FromMinutes(30));
        counter.Record(Now.AddMinutes(-40));
        counter.Record(Now.AddMinutes(-5));

        Assert.Equal(1, counter.CountSince(Now, TimeSpan.FromHours(2)));
    }

    [Fact]
    public void No_pasa_del_tope_de_instantes()
    {
        var counter = new SlidingWindowCounter(TimeSpan.FromHours(1));
        for (var i = 0; i < SlidingWindowCounter.MaxEntries + 10; i++)
        {
            counter.Record(Now);
        }

        Assert.Equal(SlidingWindowCounter.MaxEntries, counter.CountSince(Now, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void Clear_lo_vacia()
    {
        var counter = new SlidingWindowCounter(TimeSpan.FromHours(1));
        counter.Record(Now);

        counter.Clear();

        Assert.Equal(0, counter.CountSince(Now, TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void La_retencion_debe_ser_positiva()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlidingWindowCounter(TimeSpan.Zero));
    }
}
