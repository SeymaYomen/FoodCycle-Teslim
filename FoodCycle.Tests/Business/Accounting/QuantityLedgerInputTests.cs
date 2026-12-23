using FoodCycle.Business.Accounting;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Requests;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Accounting;

/// <summary>Girdi doğrulaması, yinelenme, taşma, tek geçişli numaralandırma ve Entities'in değiştirilmemesi.</summary>
public class QuantityLedgerInputTests
{
    private static AllocationEntry E(int id, AllocationStatus durum, decimal miktar, int kalemId = 1, int talepId = 1) =>
        new(id, kalemId, talepId, miktar, durum);

    private static Allocation Tahsis(int id, int kalemId, int talepId, decimal miktar, AllocationStatus durum) =>
        EntityRebuilder.Rebuild(new AllocationRecord(id, kalemId, talepId, miktar, TestData.T0, TestData.T0.AddHours(24), durum));

    // --- Null ---

    [Fact]
    public void NullGirdiler_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => QuantityLedger.ForItem(1, 10m, null!));
        Assert.Throws<ArgumentNullException>(() => QuantityLedger.ForNeed(1, 10m, null!));
        Assert.Throws<ArgumentNullException>(() => QuantityLedger.ForItem((DonationItem)null!, []));
        Assert.Throws<ArgumentNullException>(() => QuantityLedger.ForItem(new DonationItem { Id = 1, TotalQuantity = 5m }, null!));
        Assert.Throws<ArgumentNullException>(() => QuantityLedger.ForNeed((NeedRequest)null!, []));
        Assert.Throws<ArgumentNullException>(() => QuantityLedger.ForNeed(new NeedRequest(1, TestData.T0) { Id = 1, RequestedQuantity = 5m }, null!));
    }

    [Fact]
    public void ListedeNullTahsis_ArgumentException()
    {
        var kalem = new DonationItem { Id = 1, DonationId = 1, TotalQuantity = 5m };
        var talep = new NeedRequest(1, TestData.T0) { Id = 1, RequestedQuantity = 5m };

        Assert.Throws<ArgumentException>(() => QuantityLedger.ForItem(kalem, [null!]));
        Assert.Throws<ArgumentException>(() => QuantityLedger.ForNeed(talep, [null!]));
    }

    [Fact]
    public void BosListe_GecerlidirVeBosHesapVerir()
    {
        Assert.Equal(new ItemQuantities(5m, 0m, 0m, 0m, 0m), QuantityLedger.ForItem(1, 5m, []));
        Assert.Equal(new NeedQuantities(5m, 0m, 0m, 0m, 0m), QuantityLedger.ForNeed(1, 5m, []));
    }

    // --- Kaydedilmemiş taslak nesneler ---

    [Fact]
    public void KaydedilmemisKalemVeTalep_ArgumentException()
    {
        var taslakKalem = new DonationItem { TotalQuantity = 5m };
        var taslakTalep = new NeedRequest(1, TestData.T0) { RequestedQuantity = 5m };

        Assert.Throws<ArgumentException>(() => QuantityLedger.ForItem(taslakKalem, []));
        Assert.Throws<ArgumentException>(() => QuantityLedger.ForNeed(taslakTalep, []));
    }

    // --- Kimlik ve toplam/talep miktarı ---

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void PozitifOlmayanKimlik_ArgumentOutOfRangeException(int kimlik)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityLedger.ForItem(kimlik, 5m, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityLedger.ForNeed(kimlik, 5m, []));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void PozitifOlmayanToplamVeTalepMiktari_ArgumentOutOfRangeException(int miktar)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityLedger.ForItem(1, miktar, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantityLedger.ForNeed(1, miktar, []));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            QuantityLedger.ForItem(new DonationItem { Id = 1, DonationId = 1, TotalQuantity = miktar }, []));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            QuantityLedger.ForNeed(new NeedRequest(1, TestData.T0) { Id = 1, RequestedQuantity = miktar }, []));
    }

    // --- Tahsis girişi geçerliliği ---

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void IlgiliTahsisMiktariPozitifDegilse_ArgumentException(int miktar)
    {
        Assert.Throws<ArgumentException>(() => QuantityLedger.ForItem(1, 10m, [E(1, AllocationStatus.Proposed, miktar)]));
        Assert.Throws<ArgumentException>(() => QuantityLedger.ForNeed(1, 10m, [E(1, AllocationStatus.Rejected, miktar)]));
    }

    [Fact]
    public void IlgiliTahsisKimligiNegatifse_ArgumentException()
    {
        Assert.Throws<ArgumentException>(() => QuantityLedger.ForItem(1, 10m, [E(-1, AllocationStatus.Proposed, 1m)]));
    }

    [Fact]
    public void IlgisizGecersizGiris_Dogrulanmaz_VeYokSayilir()
    {
        // Başka kaleme ait olduğundan bu hesapta hiç değerlendirilmez.
        var q = QuantityLedger.ForItem(1, 10m, [E(1, AllocationStatus.Proposed, 3m), E(-4, AllocationStatus.Proposed, -9m, kalemId: 2)]);

        Assert.Equal(3m, q.Active);
    }

    // --- Yinelenme ---

    [Fact]
    public void TekrarlananPozitifTahsisKimligi_ArgumentException()
    {
        var iki = new[] { E(7, AllocationStatus.Proposed, 3m), E(7, AllocationStatus.Proposed, 3m) };

        Assert.Throws<ArgumentException>(() => QuantityLedger.ForItem(1, 10m, iki));
        Assert.Throws<ArgumentException>(() => QuantityLedger.ForNeed(1, 10m, iki));
    }

    [Fact]
    public void IlgisizTahsislerdekiYinelenme_BuHesabiEtkilemez()
    {
        var q = QuantityLedger.ForItem(1, 10m, [E(7, AllocationStatus.Proposed, 3m, kalemId: 2), E(7, AllocationStatus.Proposed, 3m, kalemId: 2), E(8, AllocationStatus.Proposed, 2m)]);

        Assert.Equal(2m, q.Active);
    }

    [Fact]
    public void KaydedilmemisIdSifirGirisler_AyriAdaylarDirVeHerBiriSayilir()
    {
        var q = QuantityLedger.ForItem(1, 10m, [E(0, AllocationStatus.Proposed, 3m), E(0, AllocationStatus.Proposed, 3m), E(5, AllocationStatus.Proposed, 2m)]);

        Assert.Equal(8m, q.Active);
        Assert.Equal(2m, q.Remaining);
    }

    // --- Taşma ---

    [Fact]
    public void DecimalTasmasi_GizlenmezOverflowExceptionDoner()
    {
        var giris = new[] { E(1, AllocationStatus.Proposed, decimal.MaxValue), E(2, AllocationStatus.Proposed, 1m) };

        Assert.Throws<OverflowException>(() => QuantityLedger.ForItem(1, decimal.MaxValue, giris));
        Assert.Throws<OverflowException>(() => QuantityLedger.ForNeed(1, decimal.MaxValue, giris));
    }

    [Fact]
    public void BuyukAmaTasmayanMiktarlar_DogruHesaplanir()
    {
        var q = QuantityLedger.ForItem(1, 1_000_000_000_000m, [E(1, AllocationStatus.Delivered, 999_999_999_999m)]);

        Assert.Equal(1m, q.Remaining);
    }

    // --- Tek geçişli numaralandırma ---

    private static IEnumerable<AllocationEntry> Say(IEnumerable<AllocationEntry> kaynak, Action sayac)
    {
        sayac();
        foreach (var giris in kaynak)
        {
            yield return giris;
        }
    }

    [Fact]
    public void Girdi_YalnizcaBirKezNumaralandirilir()
    {
        var sayi = 0;
        var kaynak = Say([E(1, AllocationStatus.Proposed, 3m), E(2, AllocationStatus.Delivered, 4m)], () => sayi++);

        _ = QuantityLedger.ForItem(1, 10m, kaynak);

        Assert.Equal(1, sayi);
    }

    // --- Entities değiştirilmez ---

    [Fact]
    public void Hesap_EntitiesNesneleriniVeListeyiDegistirmez()
    {
        var kalem = new DonationItem { Id = 1, DonationId = 1, TotalQuantity = 30m };
        var talep = new NeedRequest(2, TestData.T0) { Id = 1, RequestedQuantity = 20m };
        var tahsisler = new List<Allocation>
        {
            Tahsis(1, 1, 1, 20m, AllocationStatus.Accepted),
            Tahsis(2, 1, 1, 10m, AllocationStatus.Delivered)
        };
        var once = tahsisler.Select(EntityRebuilder.ToRecord).ToList();

        _ = QuantityLedger.ForItem(kalem, tahsisler);
        _ = QuantityLedger.ForNeed(talep, tahsisler);

        Assert.Equal(2, tahsisler.Count);
        Assert.Equal(once, tahsisler.Select(EntityRebuilder.ToRecord).ToList());
        Assert.Equal(30m, kalem.TotalQuantity);
        Assert.Equal(20m, talep.RequestedQuantity);
        Assert.Equal(NeedRequestStatus.Open, talep.Status);
    }

    [Fact]
    public void TahsisListesiVeKalemTalepNesneleri_KolaylikAsiriYuklemelerindeDogruSuzulur()
    {
        var kalem = new DonationItem { Id = 1, DonationId = 1, TotalQuantity = 30m };
        var talep = new NeedRequest(2, TestData.T0) { Id = 5, RequestedQuantity = 20m };
        Allocation[] tahsisler =
        [
            Tahsis(1, 1, 5, 10m, AllocationStatus.Accepted),
            Tahsis(2, 1, 6, 8m, AllocationStatus.Accepted),
            Tahsis(3, 2, 5, 4m, AllocationStatus.Accepted)
        ];

        var kalemHesabi = QuantityLedger.ForItem(kalem, tahsisler);
        var talepHesabi = QuantityLedger.ForNeed(talep, tahsisler);

        Assert.Equal(18m, kalemHesabi.Active);
        Assert.Equal(14m, talepHesabi.Active);
    }
}
