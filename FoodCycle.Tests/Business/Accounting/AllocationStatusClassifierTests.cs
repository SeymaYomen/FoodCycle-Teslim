using FoodCycle.Business.Accounting;
using FoodCycle.Entities.Allocations;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Accounting;

/// <summary>DD-39: her tanımlı <see cref="AllocationStatus"/> açıkça sınıflandırılmıştır; tanımsız değerler stok serbest bırakmaz.</summary>
public class AllocationStatusClassifierTests
{
    // Testin bağımsız beklentisi: sınıflandırıcıdan türetilmez.
    public static TheoryData<AllocationStatus, AllocationQuantityKind> Beklenen() => new()
    {
        { AllocationStatus.Proposed, AllocationQuantityKind.Active },
        { AllocationStatus.Accepted, AllocationQuantityKind.Active },
        { AllocationStatus.Assigned, AllocationQuantityKind.Active },
        { AllocationStatus.PickedUp, AllocationQuantityKind.Active },
        { AllocationStatus.AwaitingConfirmation, AllocationQuantityKind.Active },
        { AllocationStatus.Delivered, AllocationQuantityKind.Delivered },
        { AllocationStatus.DeliveryFailed, AllocationQuantityKind.DeliveryFailed },
        { AllocationStatus.Rejected, AllocationQuantityKind.Released },
        { AllocationStatus.Cancelled, AllocationQuantityKind.Released },
        { AllocationStatus.Expired, AllocationQuantityKind.Released }
    };

    public static TheoryData<AllocationStatus> TumDurumlar()
    {
        var veri = new TheoryData<AllocationStatus>();
        foreach (var durum in Enum.GetValues<AllocationStatus>())
        {
            veri.Add(durum);
        }

        return veri;
    }

    [Theory]
    [MemberData(nameof(Beklenen))]
    public void Classify_HerTanimliDurumuBeklenenTerimeAyirir(AllocationStatus durum, AllocationQuantityKind beklenen)
    {
        Assert.Equal(beklenen, AllocationStatusClassifier.Classify(durum));
    }

    [Fact]
    public void BeklenenTablo_BütunTanimliDurumlariKapsar()
    {
        var tablo = Beklenen().Select(satir => (AllocationStatus)satir[0]).ToHashSet();

        Assert.Equal(Enum.GetValues<AllocationStatus>().Length, tablo.Count);
        Assert.True(tablo.SetEquals(Enum.GetValues<AllocationStatus>()));
    }

    [Theory]
    [MemberData(nameof(TumDurumlar))]
    public void TanimliHicbirDurum_SinifsizKalmaz(AllocationStatus durum)
    {
        Assert.NotEqual(AllocationQuantityKind.Unclassified, AllocationStatusClassifier.Classify(durum));
    }

    [Theory]
    [InlineData(99)]
    [InlineData(-1)]
    [InlineData(10)]
    public void TanimsizDeger_Unclassifieddir_VeSerbestBirakmaz(int sayi)
    {
        var sonuc = AllocationStatusClassifier.Classify((AllocationStatus)sayi);

        Assert.Equal(AllocationQuantityKind.Unclassified, sonuc);
        Assert.NotEqual(AllocationQuantityKind.Released, sonuc);
    }

    [Theory]
    [MemberData(nameof(TumDurumlar))]
    public void AktifSinifi_EntitiesIsActiveReservationIleUyumludur(AllocationStatus durum)
    {
        var tahsis = TestData.NewAllocationIn(durum, 1);

        Assert.Equal(tahsis.IsActiveReservation, AllocationStatusClassifier.Classify(durum) == AllocationQuantityKind.Active);
    }

    [Fact]
    public void SerbestBirakanDurumlar_YalnizcaRejectedCancelledExpiredtir()
    {
        var serbest = Enum.GetValues<AllocationStatus>()
            .Where(d => AllocationStatusClassifier.Classify(d) == AllocationQuantityKind.Released)
            .ToHashSet();

        Assert.True(serbest.SetEquals([AllocationStatus.Rejected, AllocationStatus.Cancelled, AllocationStatus.Expired]));
    }

    [Fact]
    public void DeliveredVeDeliveryFailed_AyriTerimlerdir_VeBirbirineKarismaz()
    {
        Assert.NotEqual(
            AllocationStatusClassifier.Classify(AllocationStatus.Delivered),
            AllocationStatusClassifier.Classify(AllocationStatus.DeliveryFailed));
    }

    // --- AllocationEntry ---

    [Fact]
    public void AllocationEntry_From_TahsisAlanlariniKopyalar()
    {
        var tahsis = TestData.NewAllocationIn(AllocationStatus.Assigned, 7);

        var kayit = AllocationEntry.From(tahsis);

        Assert.Equal(new AllocationEntry(7, 3, 5, 20m, AllocationStatus.Assigned), kayit);
    }

    [Fact]
    public void AllocationEntry_From_NullReddedilir()
    {
        Assert.Throws<ArgumentNullException>(() => AllocationEntry.From(null!));
    }

    [Fact]
    public void AllocationEntry_From_TahsisiDegistirmez()
    {
        var tahsis = TestData.NewAllocationIn(AllocationStatus.Accepted, 7);

        _ = AllocationEntry.From(tahsis);

        Assert.Equal(AllocationStatus.Accepted, tahsis.Status);
        Assert.Equal(7, tahsis.Id);
    }
}
