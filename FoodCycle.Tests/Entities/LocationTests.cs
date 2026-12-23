using System.Reflection;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Tests.Entities;

public class LocationTests
{
    // --- Mesafe ---

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 4)]
    [InlineData(-2.5, 7.25)]
    [InlineData(1e6, -1e6)]
    public void DistanceTo_AyniKonumlar_Sifirdir(double x, double y)
    {
        var a = new Location(x, y);
        var b = new Location(x, y);

        Assert.Equal(0.0, a.DistanceTo(b));
    }

    [Theory]
    [InlineData(0, 0, 3, 4, 5)]       // AT-01: Aşevi (3, 4) — Fırın (0, 0)
    [InlineData(0, 0, 6, 8, 10)]      // AT-01: Öğrenci Merkezi (6, 8) — Fırın (0, 0)
    [InlineData(1, 1, 4, 5, 5)]
    [InlineData(-3, -4, 0, 0, 5)]
    [InlineData(0, 0, 0, 7, 7)]       // eksen doğrultusunda
    [InlineData(-1, 2, 5, 2, 6)]      // eksen doğrultusunda, negatif başlangıç
    public void DistanceTo_BeklenenMesafeyiVerir(double x1, double y1, double x2, double y2, double beklenen)
    {
        var a = new Location(x1, y1);
        var b = new Location(x2, y2);

        Assert.Equal(beklenen, a.DistanceTo(b), precision: 10);
    }

    [Theory]
    [InlineData(1, 2, -4, 9)]
    [InlineData(0, 0, 3, 4)]
    [InlineData(-5.5, 3.25, 8, -2)]
    public void DistanceTo_Simetriktir(double x1, double y1, double x2, double y2)
    {
        var a = new Location(x1, y1);
        var b = new Location(x2, y2);

        Assert.Equal(a.DistanceTo(b), b.DistanceTo(a));
    }

    [Fact]
    public void DistanceTo_Degiskenlerin_Degerini_Degistirmez()
    {
        var a = new Location(3, 4);
        var b = new Location(0, 0);

        a.DistanceTo(b);

        Assert.Equal(new Location(3, 4), a);
        Assert.Equal(new Location(0, 0), b);
    }

    // --- Geçerli ve geçersiz koordinatlar ---

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-10, 25.5)]
    [InlineData(double.MaxValue, double.MinValue)]
    public void Olusturucu_SonluKoordinatlari_KabulEderVeSaklar(double x, double y)
    {
        var konum = new Location(x, y);

        Assert.Equal(x, konum.X);
        Assert.Equal(y, konum.Y);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Olusturucu_SonluOlmayanX_Reddeder(double x)
    {
        var hata = Assert.Throws<ArgumentOutOfRangeException>(() => new Location(x, 0));

        Assert.Equal("x", hata.ParamName);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Olusturucu_SonluOlmayanY_Reddeder(double y)
    {
        var hata = Assert.Throws<ArgumentOutOfRangeException>(() => new Location(0, y));

        Assert.Equal("y", hata.ParamName);
    }

    [Fact]
    public void Varsayilan_Konum_OrijindirVeGecerlidir()
    {
        var konum = default(Location);

        Assert.Equal(0, konum.X);
        Assert.Equal(0, konum.Y);
        Assert.Equal(5.0, konum.DistanceTo(new Location(3, 4)), precision: 10);
    }

    // --- Değer nesnesi ve değişmezlik ---

    [Fact]
    public void Esitlik_KoordinatlaraGoredir()
    {
        Assert.Equal(new Location(1.5, 2.5), new Location(1.5, 2.5));
        Assert.True(new Location(1.5, 2.5) == new Location(1.5, 2.5));
        Assert.NotEqual(new Location(1.5, 2.5), new Location(2.5, 1.5));
        Assert.Equal(new Location(1.5, 2.5).GetHashCode(), new Location(1.5, 2.5).GetHashCode());
    }

    [Fact]
    public void Degismezlik_KoordinatOzellikleri_SetEdilemez()
    {
        PropertyInfo x = typeof(Location).GetProperty(nameof(Location.X))!;
        PropertyInfo y = typeof(Location).GetProperty(nameof(Location.Y))!;

        Assert.Null(x.SetMethod);
        Assert.Null(y.SetMethod);
    }

    [Fact]
    public void Degismezlik_TipSalttOkunurYapidir_VeButunAlanlarSalttOkunurdur()
    {
        Type tip = typeof(Location);

        Assert.True(tip.IsValueType);
        Assert.Contains(tip.GetCustomAttributes(inherit: false), a => a.GetType().Name == "IsReadOnlyAttribute");

        FieldInfo[] alanlar = tip.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.NotEmpty(alanlar);
        Assert.All(alanlar, alan => Assert.True(alan.IsInitOnly, $"{alan.Name} alanı salt okunur olmalıdır."));
    }

    [Fact]
    public void Degismezlik_KopyaOrijinaliEtkilemez()
    {
        var orijinal = new Location(3, 4);
        var kopya = orijinal;

        // Değer nesnesi yeni bir değerle yer değiştirebilir, mevcut değer değişmez.
        kopya = new Location(9, 9);

        Assert.Equal(3, orijinal.X);
        Assert.Equal(4, orijinal.Y);
        Assert.NotEqual(orijinal, kopya);
    }
}
