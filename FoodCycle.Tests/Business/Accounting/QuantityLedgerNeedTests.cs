using FoodCycle.Business.Accounting;
using FoodCycle.Entities.Allocations;

namespace FoodCycle.Tests.Business.Accounting;

/// <summary>Talep hesabı: Unmet = Requested − D; OpenCapacity = Unmet − A; F düşülmez (DD-06, DD-39); AT-01, AT-06, AT-37.</summary>
public class QuantityLedgerNeedTests
{
    private const int TalepId = 1;

    private static AllocationEntry E(int id, AllocationStatus durum, decimal miktar, int talepId = TalepId, int kalemId = 1) =>
        new(id, kalemId, talepId, miktar, durum);

    private static NeedQuantities Hesapla(decimal talep, params AllocationEntry[] girisler) =>
        QuantityLedger.ForNeed(TalepId, talep, girisler);

    public static TheoryData<AllocationStatus> AktifDurumlar() => new()
    {
        AllocationStatus.Proposed, AllocationStatus.Accepted, AllocationStatus.Assigned,
        AllocationStatus.PickedUp, AllocationStatus.AwaitingConfirmation
    };

    public static TheoryData<AllocationStatus> SerbestDurumlar() => new()
    {
        AllocationStatus.Rejected, AllocationStatus.Cancelled, AllocationStatus.Expired
    };

    // --- Kabul senaryosu: 30 ekmek, Aşevi 20 ve Öğrenci Merkezi 15 ---

    [Fact]
    public void Asevi_Talep20_Oneri20_AcikKapasiteSifirdir()
    {
        var q = QuantityLedger.ForNeed(1, 20m, [E(1, AllocationStatus.Proposed, 20m, talepId: 1), E(2, AllocationStatus.Proposed, 10m, talepId: 2)]);

        Assert.Equal(20m, q.Unmet);
        Assert.Equal(20m, q.Active);
        Assert.Equal(0m, q.OpenCapacity);
    }

    [Fact]
    public void OgrenciMerkezi_Talep15_Oneri10_AcikKapasite5()
    {
        var q = QuantityLedger.ForNeed(2, 15m, [E(1, AllocationStatus.Proposed, 20m, talepId: 1), E(2, AllocationStatus.Proposed, 10m, talepId: 2)]);

        Assert.Equal(15m, q.Unmet);
        Assert.Equal(10m, q.Active);
        Assert.Equal(5m, q.OpenCapacity);
    }

    [Fact]
    public void TeslimOnayindan_Sonra_Asevi_KalanSifir_OgrenciMerkezi_Kalan5()
    {
        var asevi = QuantityLedger.ForNeed(1, 20m, [E(1, AllocationStatus.Delivered, 20m, talepId: 1)]);
        var ogrenci = QuantityLedger.ForNeed(2, 15m, [E(2, AllocationStatus.Delivered, 10m, talepId: 2)]);

        Assert.Equal(0m, asevi.Unmet);
        Assert.Equal(0m, asevi.OpenCapacity);
        Assert.Equal(5m, ogrenci.Unmet);
        Assert.Equal(5m, ogrenci.OpenCapacity);
    }

    // --- F talebi karşılamaz ---

    [Fact]
    public void DeliveryFailed_TalepIcinKarsilanmisSayilmaz_VeKapasiteyiYenidenAcar()
    {
        var q = Hesapla(15m, E(1, AllocationStatus.DeliveryFailed, 10m));

        Assert.Equal(10m, q.DeliveryFailed);
        Assert.Equal(0m, q.Delivered);
        Assert.Equal(15m, q.Unmet);
        Assert.Equal(15m, q.OpenCapacity);
    }

    [Fact]
    public void DeliveryFailedileDelivered_YanyanaKarsilanmayiYalnizcaDelivered_Belirler()
    {
        var q = Hesapla(15m, E(1, AllocationStatus.Delivered, 5m), E(2, AllocationStatus.DeliveryFailed, 10m));

        Assert.Equal(10m, q.Unmet);
        Assert.Equal(10m, q.OpenCapacity);
    }

    // --- Kapasite tutma ve serbest bırakma ---

    [Theory]
    [MemberData(nameof(AktifDurumlar))]
    public void AktifDurumlar_KapasiteyiTutar(AllocationStatus durum)
    {
        var q = Hesapla(15m, E(1, durum, 10m));

        Assert.Equal(10m, q.Active);
        Assert.Equal(5m, q.OpenCapacity);
        Assert.Equal(15m, q.Unmet);
    }

    [Theory]
    [MemberData(nameof(SerbestDurumlar))]
    public void SerbestBirakanDurumlar_KapasiteyiGeriVerir(AllocationStatus durum)
    {
        var q = Hesapla(15m, E(1, durum, 10m));

        Assert.Equal(15m, q.OpenCapacity);
        Assert.Equal(15m, q.Unmet);
    }

    [Fact]
    public void BaskaTaleplereAitTahsisler_YokSayilir()
    {
        var q = Hesapla(15m, E(1, AllocationStatus.Proposed, 5m, talepId: TalepId), E(2, AllocationStatus.Proposed, 50m, talepId: 9));

        Assert.Equal(5m, q.Active);
        Assert.Equal(10m, q.OpenCapacity);
    }

    [Fact]
    public void AyniTalebeBirdenCokKalemdenTahsis_Toplanir()
    {
        var q = Hesapla(15m, E(1, AllocationStatus.Accepted, 5m, kalemId: 1), E(2, AllocationStatus.Accepted, 4m, kalemId: 2));

        Assert.Equal(9m, q.Active);
        Assert.Equal(6m, q.OpenCapacity);
    }

    // --- Aşımlar ---

    [Fact]
    public void KapasiteAsimi_NegatifKapasiteKorunur_VeEnsureConsistentHataVerir()
    {
        var q = Hesapla(15m, E(1, AllocationStatus.Proposed, 10m), E(2, AllocationStatus.Accepted, 10m));

        Assert.Equal(-5m, q.OpenCapacity);
        Assert.True(q.IsOverReserved);
        Assert.Throws<QuantityInvariantException>(() => QuantityLedger.EnsureConsistent(q));
    }

    [Fact]
    public void TeslimTalebiAsiyorsa_NegatifKarsilanmamisKorunur_VeEnsureConsistentHataVerir()
    {
        var q = Hesapla(10m, E(1, AllocationStatus.Delivered, 12m));

        Assert.Equal(-2m, q.Unmet);
        Assert.True(q.IsOverDelivered);
        Assert.Throws<QuantityInvariantException>(() => QuantityLedger.EnsureConsistent(q));
    }

    [Fact]
    public void TamKapasite_EnsureConsistentGecer()
    {
        QuantityLedger.EnsureConsistent(Hesapla(15m, E(1, AllocationStatus.Proposed, 15m)));
        QuantityLedger.EnsureConsistent(Hesapla(15m));
    }

    // --- Bilinmeyen durum (U) ---

    [Fact]
    public void BilinmeyenDurum_KapasiteyiSerbestBirakmaz_VeKarsilanmisSayilmaz()
    {
        var q = Hesapla(15m, E(1, (AllocationStatus)99, 4m));

        Assert.Equal(4m, q.Unclassified);
        Assert.True(q.HasUnclassified);
        Assert.Equal(15m, q.Unmet);
        Assert.Equal(11m, q.OpenCapacity);
    }

    [Fact]
    public void BilinmeyenDurum_KapasitePozitifOlsaBile_EnsureConsistentHataVerir()
    {
        var q = Hesapla(15m, E(1, (AllocationStatus)99, 4m));

        Assert.True(q.OpenCapacity > 0);
        Assert.Throws<QuantityInvariantException>(() => QuantityLedger.EnsureConsistent(q));
    }

    [Fact]
    public void UsifirkenFormuller_DD39ileBirebirAyni()
    {
        var q = Hesapla(
            20m,
            E(1, AllocationStatus.Accepted, 4m), E(2, AllocationStatus.Delivered, 6m),
            E(3, AllocationStatus.DeliveryFailed, 3m), E(4, AllocationStatus.Cancelled, 2m));

        Assert.Equal(20m - 6m, q.Unmet);
        Assert.Equal(20m - 6m - 4m, q.OpenCapacity);
    }

    // --- Nesne ve determinizm ---

    [Fact]
    public void NeedRequestAsiriYuklemesi_CekirdekHesaplaAyniSonucuVerir()
    {
        var talep = new FoodCycle.Entities.Requests.NeedRequest(2, FoodCycle.Tests.Support.TestData.T0) { Id = TalepId, RequestedQuantity = 15m };
        var tahsis = FoodCycle.DataAccess.Rebuilding.EntityRebuilder.Rebuild(
            new FoodCycle.DataAccess.Rebuilding.AllocationRecord(1, 3, TalepId, 10m, FoodCycle.Tests.Support.TestData.T0, FoodCycle.Tests.Support.TestData.T0.AddHours(24), AllocationStatus.Accepted));

        var kolay = QuantityLedger.ForNeed(talep, [tahsis]);
        var cekirdek = QuantityLedger.ForNeed(TalepId, 15m, [AllocationEntry.From(tahsis)]);

        Assert.Equal(cekirdek, kolay);
        Assert.Equal(5m, kolay.OpenCapacity);
    }

    [Fact]
    public void Sonuc_GirisSirasindanBagimsizdir()
    {
        var girisler = new[]
        {
            E(1, AllocationStatus.Proposed, 3m), E(2, AllocationStatus.Delivered, 4m), E(3, AllocationStatus.DeliveryFailed, 5m), E(4, AllocationStatus.Rejected, 6m)
        };

        Assert.Equal(Hesapla(50m, girisler), Hesapla(50m, girisler.Reverse().ToArray()));
    }
}
