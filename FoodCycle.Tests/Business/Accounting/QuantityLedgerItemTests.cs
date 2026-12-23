using FoodCycle.Business.Accounting;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Accounting;

/// <summary>Kalem stok hesabı: Kalan = Toplam − A − D − F (DD-05, DD-39); 30 ekmek senaryosu (AT-01, AT-05, AT-37).</summary>
public class QuantityLedgerItemTests
{
    private const int KalemId = 1;

    private static AllocationEntry E(int id, AllocationStatus durum, decimal miktar, int kalemId = KalemId, int talepId = 1) =>
        new(id, kalemId, talepId, miktar, durum);

    private static ItemQuantities Hesapla(decimal toplam, params AllocationEntry[] girisler) =>
        QuantityLedger.ForItem(KalemId, toplam, girisler);

    private static Allocation Tahsis(int id, int kalemId, decimal miktar, AllocationStatus durum, DateTime? reservedUntil = null) =>
        EntityRebuilder.Rebuild(new AllocationRecord(id, kalemId, 1, miktar, TestData.T0, reservedUntil ?? TestData.T0.AddHours(24), durum));

    public static TheoryData<AllocationStatus> AktifDurumlar() => new()
    {
        AllocationStatus.Proposed, AllocationStatus.Accepted, AllocationStatus.Assigned,
        AllocationStatus.PickedUp, AllocationStatus.AwaitingConfirmation
    };

    public static TheoryData<AllocationStatus> SerbestDurumlar() => new()
    {
        AllocationStatus.Rejected, AllocationStatus.Cancelled, AllocationStatus.Expired
    };

    // --- Temel durumlar ---

    [Fact]
    public void TahsisYoksa_ButunMiktarKalandir()
    {
        var q = Hesapla(30m);

        Assert.Equal(new ItemQuantities(30m, 0m, 0m, 0m, 0m), q);
        Assert.Equal(30m, q.Remaining);
        Assert.False(q.IsOverAllocated);
        Assert.False(q.HasUnclassified);
    }

    [Fact]
    public void Ekmek30_Oneri20Ve10_KalanSifirdir()
    {
        var q = Hesapla(30m, E(1, AllocationStatus.Proposed, 20m, talepId: 1), E(2, AllocationStatus.Proposed, 10m, talepId: 2));

        Assert.Equal(30m, q.Active);
        Assert.Equal(0m, q.Remaining);
        QuantityLedger.EnsureConsistent(q);
    }

    [Fact]
    public void Ekmek30_TeslimOnayindanSonra_Delivered30_KalanSifirdir_YenidenDagitimYoktur()
    {
        var q = Hesapla(30m, E(1, AllocationStatus.Delivered, 20m), E(2, AllocationStatus.Delivered, 10m));

        Assert.Equal(30m, q.Delivered);
        Assert.Equal(0m, q.Active);
        Assert.Equal(0m, q.Remaining);
    }

    [Fact]
    public void Ekmek30_20Delivered_10DeliveryFailed_StokIadesiYoktur()
    {
        var q = Hesapla(30m, E(1, AllocationStatus.Delivered, 20m), E(2, AllocationStatus.DeliveryFailed, 10m));

        Assert.Equal(20m, q.Delivered);
        Assert.Equal(10m, q.DeliveryFailed);
        Assert.Equal(0m, q.Active);
        Assert.Equal(0m, q.Remaining);
        Assert.False(q.IsOverAllocated);
        QuantityLedger.EnsureConsistent(q);
    }

    [Theory]
    [MemberData(nameof(SerbestDurumlar))]
    public void SerbestBirakanTerminalDurumlar_MiktariKalanaDondurur(AllocationStatus durum)
    {
        var q = Hesapla(30m, E(1, durum, 20m));

        Assert.Equal(new ItemQuantities(30m, 0m, 0m, 0m, 0m), q);
        Assert.Equal(30m, q.Remaining);
    }

    [Theory]
    [MemberData(nameof(AktifDurumlar))]
    public void AktifDurumlar_MiktariTutar(AllocationStatus durum)
    {
        var q = Hesapla(30m, E(1, durum, 20m));

        Assert.Equal(20m, q.Active);
        Assert.Equal(10m, q.Remaining);
    }

    [Fact]
    public void KarmaDurumlar_HerTerimDogruToplanir()
    {
        var q = Hesapla(
            100m,
            E(1, AllocationStatus.Proposed, 10m),
            E(2, AllocationStatus.PickedUp, 5m),
            E(3, AllocationStatus.Delivered, 20m),
            E(4, AllocationStatus.Delivered, 5m),
            E(5, AllocationStatus.DeliveryFailed, 8m),
            E(6, AllocationStatus.Rejected, 30m),
            E(7, AllocationStatus.Cancelled, 7m),
            E(8, AllocationStatus.Expired, 3m));

        Assert.Equal(new ItemQuantities(100m, 15m, 25m, 8m, 0m), q);
        Assert.Equal(52m, q.Remaining);
        Assert.Equal(48m, q.Consumed);
    }

    [Fact]
    public void OndalikMiktarlar_KesinHesaplanir()
    {
        var q = Hesapla(5m, E(1, AllocationStatus.Accepted, 2.5m), E(2, AllocationStatus.Delivered, 1.25m), E(3, AllocationStatus.DeliveryFailed, 0.75m));

        Assert.Equal(0.5m, q.Remaining);
    }

    // --- Zamandan bağımsızlık (DD-05) ---

    [Fact]
    public void SuresiGecmisAmaIslenmemisProposed_Expiredolanakadar_AktifSayilir()
    {
        var gecmisSureli = Tahsis(1, KalemId, 20m, AllocationStatus.Proposed, reservedUntil: TestData.T0.AddHours(-48));

        var q = QuantityLedger.ForItem(new FoodCycle.Entities.Donations.DonationItem { Id = KalemId, DonationId = 1, TotalQuantity = 30m }, [gecmisSureli]);

        Assert.Equal(20m, q.Active);
        Assert.Equal(10m, q.Remaining);
    }

    // --- Filtreleme ---

    [Fact]
    public void BaskaKalemlereAitTahsisler_YokSayilir()
    {
        var q = Hesapla(
            30m,
            E(1, AllocationStatus.Proposed, 10m, kalemId: KalemId),
            E(2, AllocationStatus.Proposed, 20m, kalemId: 2),
            E(3, AllocationStatus.Delivered, 5m, kalemId: 3));

        Assert.Equal(10m, q.Active);
        Assert.Equal(0m, q.Delivered);
        Assert.Equal(20m, q.Remaining);
    }

    [Fact]
    public void TalebeGoreFarkliTahsisler_AyniKalemdeToplanir()
    {
        var q = Hesapla(30m, E(1, AllocationStatus.Accepted, 20m, talepId: 1), E(2, AllocationStatus.Accepted, 10m, talepId: 2));

        Assert.Equal(30m, q.Active);
    }

    [Fact]
    public void DonationItemVeAllocationAsiriYuklemesi_CekirdekHesaplaAyniSonucuVerir()
    {
        var kalem = new FoodCycle.Entities.Donations.DonationItem { Id = KalemId, DonationId = 1, TotalQuantity = 30m };
        var tahsisler = new[]
        {
            Tahsis(1, KalemId, 20m, AllocationStatus.Delivered),
            Tahsis(2, KalemId, 10m, AllocationStatus.DeliveryFailed),
            Tahsis(3, 99, 7m, AllocationStatus.Proposed)
        };

        var kolay = QuantityLedger.ForItem(kalem, tahsisler);
        var cekirdek = QuantityLedger.ForItem(KalemId, 30m, tahsisler.Select(AllocationEntry.From));

        Assert.Equal(cekirdek, kolay);
        Assert.Equal(new ItemQuantities(30m, 0m, 20m, 10m, 0m), kolay);
    }

    // --- Tutarlılık ve aşım ---

    [Fact]
    public void TamDolu_EnsureConsistentGecer()
    {
        QuantityLedger.EnsureConsistent(Hesapla(30m, E(1, AllocationStatus.Delivered, 30m)));
        QuantityLedger.EnsureConsistent(Hesapla(30m));
    }

    [Fact]
    public void AsiriTahsis_NegatifKalanKorunur_SifiraYuvarlanmaz_VeEnsureConsistentHataVerir()
    {
        var q = Hesapla(30m, E(1, AllocationStatus.Proposed, 20m), E(2, AllocationStatus.Accepted, 15m));

        Assert.Equal(-5m, q.Remaining);
        Assert.True(q.IsOverAllocated);
        Assert.Throws<QuantityInvariantException>(() => QuantityLedger.EnsureConsistent(q));
    }

    [Fact]
    public void BasarisizTeslimdeDahilAsimi_Yakalanir()
    {
        var q = Hesapla(30m, E(1, AllocationStatus.Delivered, 20m), E(2, AllocationStatus.DeliveryFailed, 10m), E(3, AllocationStatus.Proposed, 5m));

        Assert.Equal(-5m, q.Remaining);
        Assert.Throws<QuantityInvariantException>(() => QuantityLedger.EnsureConsistent(q));
    }

    // --- Bilinmeyen durum (U) ---

    [Fact]
    public void BilinmeyenDurum_StokuSerbestBirakmaz_UKalanidanDuser_VeGorunurdur()
    {
        var q = Hesapla(30m, E(1, (AllocationStatus)99, 5m), E(2, AllocationStatus.Delivered, 10m));

        Assert.Equal(5m, q.Unclassified);
        Assert.True(q.HasUnclassified);
        Assert.Equal(15m, q.Remaining);
        Assert.Equal(0m, q.Active);
    }

    [Fact]
    public void BilinmeyenDurum_KalanPozitifOlsaBile_EnsureConsistentHataVerir()
    {
        var q = Hesapla(30m, E(1, (AllocationStatus)99, 5m));

        Assert.True(q.Remaining > 0);
        var hata = Assert.Throws<QuantityInvariantException>(() => QuantityLedger.EnsureConsistent(q));
        Assert.Contains("Tanımsız", hata.Message);
    }

    [Fact]
    public void UsifirkenFormuller_DD39ileBirebirAyni()
    {
        var girisler = new[]
        {
            E(1, AllocationStatus.Accepted, 6m), E(2, AllocationStatus.Delivered, 9m), E(3, AllocationStatus.DeliveryFailed, 4m), E(4, AllocationStatus.Expired, 3m)
        };

        var q = Hesapla(30m, girisler);

        Assert.Equal(0m, q.Unclassified);
        Assert.Equal(30m - 6m - 9m - 4m, q.Remaining);
    }

    // --- Determinizm ---

    [Fact]
    public void Sonuc_GirisSirasindanBagimsizdir()
    {
        var girisler = new[]
        {
            E(1, AllocationStatus.Proposed, 3m), E(2, AllocationStatus.Delivered, 4m), E(3, AllocationStatus.DeliveryFailed, 5m),
            E(4, AllocationStatus.Rejected, 6m), E(5, AllocationStatus.PickedUp, 7m)
        };

        var ileri = Hesapla(100m, girisler);
        var geri = Hesapla(100m, girisler.Reverse().ToArray());

        Assert.Equal(ileri, geri);
    }

    [Fact]
    public void AyniGirdiIleTekrarHesap_AyniSonucuVerir()
    {
        var girisler = new[] { E(1, AllocationStatus.Proposed, 3m), E(2, AllocationStatus.Delivered, 4m) };

        Assert.Equal(Hesapla(10m, girisler), Hesapla(10m, girisler));
    }
}
