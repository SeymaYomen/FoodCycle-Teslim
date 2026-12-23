namespace FoodCycle.Tests.Support;

public class FakeTimeProviderTests
{
    private static readonly DateTimeOffset Baslangic = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GetUtcNow_BaslangicDegeriniVerir_VeUtcDateTimeDoner()
    {
        var saat = new FakeTimeProvider(Baslangic);

        var simdi = saat.GetUtcNow();

        Assert.Equal(Baslangic, simdi);
        Assert.Equal(DateTimeKind.Utc, simdi.UtcDateTime.Kind);
    }

    [Fact]
    public void SifirdanFarkliOfset_UtcyeCevrilir()
    {
        var saat = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 15, 0, 0, TimeSpan.FromHours(3)));

        Assert.Equal(TimeSpan.Zero, saat.GetUtcNow().Offset);
        Assert.Equal(new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc), saat.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public void Advance_SaatiIleriAlir()
    {
        var saat = new FakeTimeProvider(Baslangic);

        saat.Advance(TimeSpan.FromHours(24));

        Assert.Equal(Baslangic.AddHours(24), saat.GetUtcNow());
    }

    [Fact]
    public void SetUtcNow_GeriyeDeAyarlanabilir()
    {
        var saat = new FakeTimeProvider(Baslangic);

        saat.SetUtcNow(Baslangic.AddDays(-1));

        Assert.Equal(Baslangic.AddDays(-1), saat.GetUtcNow());
    }

    [Fact]
    public void AutoAdvance_HerOkumadaIlerler_BoyleceTekNowUtcKuraliSinanabilir()
    {
        var saat = new FakeTimeProvider(Baslangic) { AutoAdvanceAmount = TimeSpan.FromSeconds(1) };

        var birinci = saat.GetUtcNow();
        var ikinci = saat.GetUtcNow();

        Assert.Equal(Baslangic, birinci);
        Assert.Equal(Baslangic.AddSeconds(1), ikinci);
        Assert.NotEqual(birinci, ikinci);
    }

    [Fact]
    public void AutoAdvanceKapaliyken_SaatSabitKalir()
    {
        var saat = new FakeTimeProvider(Baslangic);

        Assert.Equal(saat.GetUtcNow(), saat.GetUtcNow());
    }

    [Fact]
    public void GetUtcNowCallCount_YalnizcaGetUtcNowCagrilariniSayar()
    {
        var saat = new FakeTimeProvider(Baslangic);

        saat.Advance(TimeSpan.FromMinutes(1));
        saat.SetUtcNow(Baslangic);
        Assert.Equal(0, saat.GetUtcNowCallCount);

        _ = saat.GetUtcNow();
        _ = saat.GetUtcNow();
        Assert.Equal(2, saat.GetUtcNowCallCount);
    }

    [Fact]
    public void YerelSaatDilimi_Utcdir_VeZamanlayiciDesteklenmez()
    {
        var saat = new FakeTimeProvider(Baslangic);

        Assert.Equal(TimeZoneInfo.Utc, saat.LocalTimeZone);
        Assert.Throws<NotSupportedException>(() =>
            saat.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan));
    }

    [Fact]
    public void TimeProviderOlarakKullanilabilir()
    {
        TimeProvider saat = new FakeTimeProvider(Baslangic);

        Assert.Equal(Baslangic.UtcDateTime, saat.GetUtcNow().UtcDateTime);
    }
}
