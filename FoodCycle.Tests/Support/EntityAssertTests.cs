using FoodCycle.Entities.Allocations;
using Xunit.Sdk;

namespace FoodCycle.Tests.Support;

/// <summary>EntityAssert'in gerçekten fark yakaladığını sınar (aksi hâlde kayıpsızlık testleri boşuna geçerdi).</summary>
public class EntityAssertTests
{
    private sealed class Sonda
    {
        public int A { get; init; }

        public string? B { get; init; }

        public DateTime Zaman { get; init; }

        public List<int> Liste { get; init; } = [];

        public Sonda? Ic { get; init; }
    }

    private static readonly DateTime T = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AyniDegerler_Gecer()
    {
        var a = new Sonda { A = 1, B = "x", Zaman = T, Liste = [1, 2], Ic = new Sonda { A = 5 } };
        var b = new Sonda { A = 1, B = "x", Zaman = T, Liste = [1, 2], Ic = new Sonda { A = 5 } };

        EntityAssert.Equivalent(a, b);
    }

    [Fact]
    public void IkisiDeNull_Gecer()
    {
        EntityAssert.Equivalent(null, null);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    public void TekBirOzellikFarkli_Yakalanir(string ozellik)
    {
        var beklenen = new Sonda { A = 1, B = "x", Zaman = T };
        var gercek = ozellik == "A"
            ? new Sonda { A = 2, B = "x", Zaman = T }
            : new Sonda { A = 1, B = "y", Zaman = T };

        Assert.ThrowsAny<XunitException>(() => EntityAssert.Equivalent(beklenen, gercek));
    }

    [Fact]
    public void AyniTickFarkliKind_Yakalanir()
    {
        var utc = new Sonda { Zaman = T };
        var belirsiz = new Sonda { Zaman = DateTime.SpecifyKind(T, DateTimeKind.Unspecified) };

        Assert.ThrowsAny<XunitException>(() => EntityAssert.Equivalent(utc, belirsiz));
    }

    [Fact]
    public void NullileDolu_Yakalanir()
    {
        Assert.ThrowsAny<XunitException>(() => EntityAssert.Equivalent(new Sonda { B = "x" }, new Sonda { B = null }));
        Assert.ThrowsAny<XunitException>(() => EntityAssert.Equivalent(null, new Sonda()));
    }

    [Fact]
    public void KoleksiyonSayisiVeElemanFarki_Yakalanir()
    {
        Assert.ThrowsAny<XunitException>(() =>
            EntityAssert.Equivalent(new Sonda { Liste = [1, 2] }, new Sonda { Liste = [1] }));
        Assert.ThrowsAny<XunitException>(() =>
            EntityAssert.Equivalent(new Sonda { Liste = [1, 2] }, new Sonda { Liste = [1, 3] }));
    }

    [Fact]
    public void IcIceNesneFarki_Yakalanir()
    {
        Assert.ThrowsAny<XunitException>(() =>
            EntityAssert.Equivalent(new Sonda { Ic = new Sonda { A = 1 } }, new Sonda { Ic = new Sonda { A = 2 } }));
    }

    [Fact]
    public void FarkliTipler_Yakalanir()
    {
        Assert.ThrowsAny<XunitException>(() => EntityAssert.Equivalent(new Sonda(), "metin"));
    }

    [Fact]
    public void HesaplananOzellikDeKarsilastirilir_IsActiveReservation()
    {
        var proposed = TestData.NewAllocationIn(AllocationStatus.Proposed, 1);
        var delivered = TestData.NewAllocationIn(AllocationStatus.Delivered, 1);

        Assert.ThrowsAny<XunitException>(() => EntityAssert.Equivalent(proposed, delivered));
    }
}
