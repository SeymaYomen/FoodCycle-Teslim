using System.Reflection;
using System.Runtime.ExceptionServices;
using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Matching;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Matching;

/// <summary>
/// FR-11…FR-14, BR-03, BR-06…BR-10, BR-16, DD-01, DD-24, DD-26, DD-39, DD-40, DD-44 (P-4, P-7), DD-42 (P-1): eşleştirme çalıştırması.
/// Geri alma ve eş zamanlılık testleri sahte deponun iş birimi davranışını kullanır; gerçek SQLite yazma kilidi, transaction ve
/// eşzamanlılık güvenliğinin kanıtı değildir (AT-32 ve AT-42 (c) Faz 4'te).
/// </summary>
[Trait("Depo", "Sahte")]
public class MatchingServiceTests
{
    private const int FirinId = 1;
    private const int AsevId = 2;
    private const int GonulluId = 3;
    private const int YoneticiId = 4;
    private const int DigerBagisciId = 5;
    private const int OgrenciMerkeziId = 6;
    private const int PasifYoneticiId = 9;

    private static readonly DateTime Simdi = ServiceHarness.Simdi;

    public static TheoryData<UserRole> Roller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            veri.Add(rol);
        }

        return veri;
    }

    public static TheoryData<UserRole> EslestirmeYetkisiOlmayanRoller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>().Where(r => r != UserRole.Admin))
        {
            veri.Add(rol);
        }

        return veri;
    }

    // ---------- AT-01: 30 ekmek, Aşevi 20 (Yüksek, 5) ve Öğrenci Merkezi 15 (Orta, 10) ----------

    [Fact]
    public void RunMatching_AT01_YirmiArtiOn_OnerilerVeGerekceler()
    {
        var ortam = Ortam.AT01();

        var sonuc = ortam.Servis.RunMatching(YoneticiId);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(
            [(1, 1, 20m, Priority.High, 5d), (1, 2, 10m, Priority.Medium, 10d)],
            sonuc.Value.Proposals.Select(o => (o.DonationItemId, o.NeedRequestId, o.Quantity, o.Priority, o.Distance)));
        Assert.Equal([1, 2], sonuc.Value.Proposals.Select(o => o.AllocationId));
        Assert.All(sonuc.Value.Proposals, o => Assert.Equal(Simdi.AddHours(24), o.ReservedUntil));
        Assert.Empty(sonuc.Value.ExpiredBeforeMatching);
        var talepZamanlari = ortam.Duzen.Anlik().NeedRequests;
        Assert.All(sonuc.Value.Proposals, o => Assert.Equal(talepZamanlari[o.NeedRequestId].CreatedAt, o.NeedCreatedAt));   // FR-14, AT-27 (b)

        var tahsisler = ortam.Duzen.Anlik().Allocations.OrderBy(k => k.Key).Select(k => k.Value).ToList();
        Assert.Equal([AllocationStatus.Proposed, AllocationStatus.Proposed], tahsisler.Select(a => a.Status));
        Assert.All(tahsisler, a =>
        {
            Assert.Equal(Simdi, a.CreatedAt);
            Assert.Equal(DateTimeKind.Utc, a.CreatedAt.Kind);
            Assert.Equal(Simdi.AddHours(24), a.ReservedUntil);
        });
    }

    [Fact]
    public void RunMatching_AT01_OneriSonrasiStokVeKapasite_DonationVeNeedServisleriyleAyniDegerleriVerir()
    {
        var ortam = Ortam.AT01();

        ortam.Servis.RunMatching(YoneticiId);

        var bagis = new DonationService(ortam.Duzen.Fabrika, ortam.Duzen.Saat).GetDonation(FirinId, 1).Value;
        var talepler = new NeedRequestService(ortam.Duzen.Fabrika, ortam.Duzen.Saat);
        var asev = talepler.GetNeedRequest(AsevId, 1).Value;
        var ogrenci = talepler.GetNeedRequest(OgrenciMerkeziId, 2).Value;
        Assert.Equal(new ItemQuantities(30m, 30m, 0m, 0m, 0m), bagis.Items[0].Quantities);
        Assert.Equal(0m, bagis.Items[0].AvailableQuantity);
        Assert.Equal(DonationDisplayStatus.InProgress, bagis.DisplayStatus);
        Assert.Equal((20m, 0m), (asev.UnmetQuantity, asev.OpenCapacity));
        Assert.Equal((15m, 5m), (ogrenci.UnmetQuantity, ogrenci.OpenCapacity));
    }

    [Fact]
    public void RunMatching_AT05_TekrarCalistirma_YinelenenTahsisOlusturmaz_YazimVeCommitYapmaz()
    {
        var ortam = Ortam.AT01();
        ortam.Servis.RunMatching(YoneticiId);
        var once = ortam.Duzen.Anlik();
        ortam.Duzen.SayaclariSifirla();

        var ikinci = ortam.Servis.RunMatching(YoneticiId);

        Assert.True(ikinci.IsSuccess);
        Assert.Empty(ikinci.Value.Proposals);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Equal(0, ortam.Duzen.Commits);
        var sonra = ortam.Duzen.Anlik();
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), sonra.Allocations.OrderBy(k => k.Key));
        Assert.Equal(2, sonra.AuditEvents.Count);
    }

    [Fact]
    public void RunMatching_AT06_TalepKalemdenKucukse_OneriTalepKapasitesiyleSinirlanir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(50m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 15m));

        var oneri = Assert.Single(ortam.Servis.RunMatching(YoneticiId).Value.Proposals);

        Assert.Equal(15m, oneri.Quantity);
    }

    [Fact]
    public void RunMatching_KismiEslestirme_IkinciTalepKalanKadarAlir_KapasitesiAsilmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m, Priority.High));
        ortam.Duzen.SeedNeed(Talep(OgrenciMerkeziId, 20m, Priority.Medium));

        var oneriler = ortam.Servis.RunMatching(YoneticiId).Value.Proposals;

        Assert.Equal([20m, 10m], oneriler.Select(o => o.Quantity));
        var ogrenci = new NeedRequestService(ortam.Duzen.Fabrika, ortam.Duzen.Saat).GetNeedRequest(OgrenciMerkeziId, 2).Value;
        Assert.Equal((10m, 10m), (ogrenci.Quantities.Active, ogrenci.OpenCapacity));
    }

    [Fact]
    public void RunMatching_BirKalemBirdenCokTalebeVeBirTalepBirdenCokKaleme_DagitilirKaynaklarAsilmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(12m), Kalem(10m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 15m, Priority.High));
        ortam.Duzen.SeedNeed(Talep(OgrenciMerkeziId, 20m, Priority.Medium));

        var oneriler = ortam.Servis.RunMatching(YoneticiId).Value.Proposals;

        Assert.Equal([(1, 1, 12m), (2, 1, 3m), (2, 2, 7m)], oneriler.Select(o => (o.DonationItemId, o.NeedRequestId, o.Quantity)));
        Assert.Equal(22m, oneriler.Sum(o => o.Quantity));
    }

    // ---------- Mevcut tahsisler ----------

    [Fact]
    public void RunMatching_MevcutAktifTahsisler_YenidenOlusturulmaz_KalanStoktanOnerilir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(AllocationStatus.Accepted, 1, 99, 25m);

        var oneri = Assert.Single(ortam.Servis.RunMatching(YoneticiId).Value.Proposals);

        Assert.Equal(5m, oneri.Quantity);
        Assert.Equal(2, ortam.Duzen.Anlik().Allocations.Count);
    }

    [Fact]
    public void RunMatching_DeliveredVeDeliveryFailed_StogaDonmez_FKapasiteyiDusmez()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, 1, 98, 10m);
        ortam.Duzen.SeedAllocation(AllocationStatus.DeliveryFailed, 1, 99, 10m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, 7, 1, 5m);
        ortam.Duzen.SeedAllocation(AllocationStatus.DeliveryFailed, 8, 1, 5m);

        var oneri = Assert.Single(ortam.Servis.RunMatching(YoneticiId).Value.Proposals);

        Assert.Equal(10m, oneri.Quantity); // kalem kalanı 10; talep açık kapasitesi 15
    }

    [Theory]
    [InlineData(AllocationStatus.Rejected)]
    [InlineData(AllocationStatus.Cancelled)]
    [InlineData(AllocationStatus.Expired)]
    public void RunMatching_SerbestBirakanDurumlar_StokuYenidenKullanilabilirKilar(AllocationStatus durum)
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(durum, 1, 99, 30m);

        var oneri = Assert.Single(ortam.Servis.RunMatching(YoneticiId).Value.Proposals);

        Assert.Equal(20m, oneri.Quantity);
    }

    [Fact]
    public void RunMatching_TutarsizVeri_AsiriTahsis_QuantityInvariantException_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 99, 25m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, 1, 98, 10m);

        Assert.Throws<QuantityInvariantException>(() => ortam.Servis.RunMatching(YoneticiId));

        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Equal(2, ortam.Duzen.Anlik().Allocations.Count);
        Assert.Empty(ortam.Duzen.Olaylar());
    }

    // ---------- P-4 ----------

    [Fact]
    public void RunMatching_P4_RejectedIkiliYenidenOnerilmez_DigerleriEslesir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m, Priority.High));
        ortam.Duzen.SeedNeed(Talep(OgrenciMerkeziId, 10m, Priority.Medium));
        ortam.Duzen.SeedAllocation(AllocationStatus.Rejected, 1, 1, 20m);

        var oneriler = ortam.Servis.RunMatching(YoneticiId).Value.Proposals;

        var oneri = Assert.Single(oneriler);
        Assert.Equal((1, 2, 10m), (oneri.DonationItemId, oneri.NeedRequestId, oneri.Quantity));
    }

    [Fact]
    public void RunMatching_P4_RejectedOlanKalemBaskaTalebeVerilir_RejectedOlanTalepBaskaKaleme()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m), Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m, Priority.High));
        ortam.Duzen.SeedAllocation(AllocationStatus.Rejected, 1, 1, 20m);

        var oneri = Assert.Single(ortam.Servis.RunMatching(YoneticiId).Value.Proposals);

        Assert.Equal((2, 1, 20m), (oneri.DonationItemId, oneri.NeedRequestId, oneri.Quantity));
    }

    // ---------- P-7 ----------

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void RunMatching_P7_RequiredBySiniri_TamAndaReddedilir(long tickFarki, bool beklenenOneri)
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m, requiredBy: Simdi.AddTicks(tickFarki)));

        var sonuc = ortam.Servis.RunMatching(YoneticiId);

        Assert.Equal(beklenenOneri, sonuc.Value.Proposals.Count == 1);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void RunMatching_P7_UrunSonTarihiSiniri_TamAndaReddedilir(long tickFarki, bool beklenenOneri)
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m, sonKullanma: Simdi.AddTicks(tickFarki), teslim: null));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));

        var sonuc = ortam.Servis.RunMatching(YoneticiId);

        Assert.Equal(beklenenOneri, sonuc.Value.Proposals.Count == 1);
    }

    [Fact]
    public void RunMatching_P7_SaatIlerledikceAyniVeriArtikUygunDegildir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m, sonKullanma: null, teslim: Simdi.AddHours(2)));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));

        var once = ortam.Servis.RunMatching(YoneticiId);
        ortam.Duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddHours(2)));
        // İlk çalıştırmanın önerisi süre aşımı işlemince Expired olur; ikinci çalıştırma yeni öneri üretmez (teslim son tarihi geldi).
        var sonra = ortam.Servis.RunMatching(YoneticiId);

        Assert.Single(once.Value.Proposals);
        Assert.Empty(sonra.Value.Proposals);
        Assert.Single(sonra.Value.ExpiredBeforeMatching);
    }

    // ---------- Uygunluk: saklama, ürün, hesap ve kayıt durumu ----------

    [Fact]
    public void RunMatching_SaklamaKosuluBirebirEsitDegilse_ElenirVeGecersizSaklamaBeyaniElenir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m, saklama: StorageCondition.Chilled));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m, saklama: StorageCondition.Ambient));

        Assert.Empty(ortam.Servis.RunMatching(YoneticiId).Value.Proposals);

        var sut = new DonationItem
        {
            Category = FoodCategory.DairyProducts, ProductName = "Süt", TotalQuantity = 10m, Unit = Unit.Adet,
            ExpiryAt = Simdi.AddDays(5), StorageCondition = StorageCondition.Ambient, IsShelfStable = false
        };
        var ortam2 = new Ortam();
        ortam2.Duzen.SeedDonation(FirinId, sut);
        ortam2.Duzen.SeedNeed(Talep(AsevId, 5m, kategori: FoodCategory.DairyProducts, ad: "Süt", saklama: StorageCondition.Ambient));
        Assert.Empty(ortam2.Servis.RunMatching(YoneticiId).Value.Proposals);
    }

    [Fact]
    public void RunMatching_UrunAdiNormalizeEdilirKarsilastirilir_FarkliUrunBirimVeKategoriEslesmez()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m, ad: "  EKMEK "), Kalem(30m, ad: "Pasta"), Kalem(30m, birim: Unit.Kg));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m, ad: "ekmek"));

        var oneri = Assert.Single(ortam.Servis.RunMatching(YoneticiId).Value.Proposals);

        Assert.Equal(1, oneri.DonationItemId);
    }

    [Fact]
    public void RunMatching_PasifBagisciVeyaPasifAlici_EslesmeyeAlinmaz_MevcutTahsislerEtkilenmez()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(DigerBagisciId, Kalem(30m));    // pasif bağışçı
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(PasifAliciId, 20m));          // pasif alıcı
        ortam.Duzen.SeedAllocation(AllocationStatus.Accepted, 2, 1, 5m);

        var sonuc = ortam.Servis.RunMatching(YoneticiId);

        Assert.Empty(sonuc.Value.Proposals);
        Assert.Equal(AllocationStatus.Accepted, ortam.Duzen.Anlik().Allocations[1].Status);
    }

    [Fact]
    public void RunMatching_HataliVeEksikKayitlar_Elenir_IslemDurmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(99, Kalem(30m));                       // bağışçı kullanıcısı yok
        ortam.Duzen.SeedDonation(FirinId, Kalem(0m), Kalem(30m));      // sıfır miktarlı kalem
        ortam.Duzen.SeedNeed(Talep(GonulluId, 10m));                    // alıcı olmayan kullanıcı
        ortam.Duzen.SeedNeed(new NeedRequest(AsevId, Simdi.AddHours(-1)) { ProductName = "Ekmek" });   // eksik talep taslağı
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));

        var oneri = Assert.Single(ortam.Servis.RunMatching(YoneticiId).Value.Proposals);

        Assert.Equal((3, 3, 20m), (oneri.DonationItemId, oneri.NeedRequestId, oneri.Quantity));
    }

    [Fact]
    public void RunMatching_KapaliTalepEslesmeyeAlinmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(AsevId, 20m, closed: true);

        Assert.Empty(ortam.Servis.RunMatching(YoneticiId).Value.Proposals);
    }

    // ---------- R-08: deterministik sıra ve repository dönüş sırası ----------

    [Fact]
    public void RunMatching_R08_RepositoryTersSiradaDondurseDeAyniOneriler_AyniKimliklerleUretilir()
    {
        var normal = Ortam.CokluVeri(tersSira: false);
        var ters = Ortam.CokluVeri(tersSira: true);

        var normalOneriler = normal.Servis.RunMatching(YoneticiId).Value.Proposals;
        var tersOneriler = ters.Servis.RunMatching(YoneticiId).Value.Proposals;

        Assert.NotEmpty(normalOneriler);
        Assert.Equal(normalOneriler, tersOneriler);
        Assert.Equal(
            normal.Duzen.Anlik().Allocations.OrderBy(k => k.Key).Select(k => k.Value),
            ters.Duzen.Anlik().Allocations.OrderBy(k => k.Key).Select(k => k.Value));
    }

    [Fact]
    public void RunMatching_R08_OncelikMesafedenOnceGelir_ArdindanTalepZamaniVeKimlik()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(100m));
        ortam.Duzen.SeedNeed(Talep(OgrenciMerkeziId, 1m, Priority.Low));                                  // 1: uzak, düşük
        ortam.Duzen.SeedNeed(Talep(OgrenciMerkeziId, 1m, Priority.High));                                 // 2: uzak, yüksek
        ortam.Duzen.SeedNeed(Talep(AsevId, 1m, Priority.High, olusturulma: Simdi.AddHours(-1)));          // 3: yakın, yüksek, geç
        ortam.Duzen.SeedNeed(Talep(AsevId, 1m, Priority.High, olusturulma: Simdi.AddHours(-3)));          // 4: yakın, yüksek, erken

        var oneriler = ortam.Servis.RunMatching(YoneticiId).Value.Proposals;

        Assert.Equal([4, 3, 2, 1], oneriler.Select(o => o.NeedRequestId));
    }

    // ---------- Süre aşımı entegrasyonu (F3-5) ----------

    [Fact]
    public void RunMatching_OncedenSuresiDolmusTahsisler_ExpiredYapilir_SerbestKalanStokAyniCalistirmadaKullanilir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 99, 30m, reservedUntilUtc: Simdi.AddHours(-1));

        var sonuc = ortam.Servis.RunMatching(YoneticiId);

        Assert.Equal([(1, AllocationStatus.Proposed)], sonuc.Value.ExpiredBeforeMatching.Select(e => (e.AllocationId, e.PreviousStatus)));
        Assert.Equal(20m, Assert.Single(sonuc.Value.Proposals).Quantity);
        Assert.Equal(AllocationStatus.Expired, ortam.Duzen.Anlik().Allocations[1].Status);
        Assert.Equal([AuditActions.Expire, AuditActions.Propose], ortam.Duzen.Olaylar().Select(o => o.Action));
        Assert.All(ortam.Duzen.Olaylar(), o => Assert.Equal(Simdi, o.Timestamp));
    }

    [Fact]
    public void RunMatching_SuresiGecmisAmaExpiredYapilamayanTahsis_KullanilabilirStokSayilmaz()
    {
        // PickedUp süre aşımına tabi değildir: ReservedUntil geçmiş olsa da aktif rezervasyondur (DD-05, DD-40).
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(AllocationStatus.PickedUp, 1, 99, 30m, reservedUntilUtc: Simdi.AddDays(-3));

        var sonuc = ortam.Servis.RunMatching(YoneticiId);

        Assert.Empty(sonuc.Value.Proposals);
        Assert.Empty(sonuc.Value.ExpiredBeforeMatching);
        Assert.Equal(AllocationStatus.PickedUp, ortam.Duzen.Anlik().Allocations[1].Status);
    }

    [Fact]
    public void RunMatching_TekNowUtc_SuresiAsimiVeEslestirmeAyniDegeriKullanir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 99, 5m, reservedUntilUtc: Simdi.AddMinutes(-1));
        ortam.Duzen.Saat.AutoAdvanceAmount = TimeSpan.FromMinutes(7);

        ortam.Servis.RunMatching(YoneticiId);

        Assert.Equal(1, ortam.Duzen.Saat.GetUtcNowCallCount);
        var olaylar = ortam.Duzen.Olaylar();
        Assert.Equal(2, olaylar.Count);
        Assert.All(olaylar, o => Assert.Equal(Simdi, o.Timestamp));
        Assert.Equal(Simdi, ortam.Duzen.Anlik().Allocations[2].CreatedAt);
    }

    [Fact]
    public void RunMatching_SureAsimiIstisnaylaBasarisizOlursa_EslestirmeBaslamaz_YeniTahsisOlusmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 99, 30m, reservedUntilUtc: Simdi.AddHours(-1));
        var hata = new IOException("disk hatası");
        ortam.Duzen.HataNoktasi = ("Allocations.TryUpdate", hata);

        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.RunMatching(YoneticiId)));

        Assert.Single(ortam.Duzen.Anlik().Allocations);
        Assert.Equal(AllocationStatus.Proposed, ortam.Duzen.Anlik().Allocations[1].Status);
        Assert.Empty(ortam.Duzen.Olaylar());
        Assert.Equal(2, ortam.Duzen.Fabrika.Acilanlar.Count); // yetki (Read) ve süre aşımı (Write); eşleştirme UoW'u açılmadı
    }

    [Fact]
    public void RunMatching_SureAsimiStoreBusyDonerse_ayniHataSonucaYansirEslestirmeBaslamaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 99, 30m, reservedUntilUtc: Simdi.AddHours(-1));
        ortam.Duzen.HataNoktasi = ("Allocations.TryUpdate", new StoreBusyException("teknik-ayrinti"));

        var sonuc = ortam.Servis.RunMatching(YoneticiId);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain("teknik-ayrinti", sonuc.Error.Message);
        Assert.Single(ortam.Duzen.Anlik().Allocations);
        Assert.Equal(2, ortam.Duzen.Fabrika.Acilanlar.Count);
    }

    [Fact]
    public void RunMatching_UowSirasi_YetkiOkumaSureAsimiYazmaEslestirmeYazma()
    {
        var ortam = Ortam.AT01();

        ortam.Servis.RunMatching(YoneticiId);

        Assert.Equal(
            [UnitOfWorkMode.Read, UnitOfWorkMode.Write, UnitOfWorkMode.Write],
            ortam.Duzen.Fabrika.Acilanlar.Select(a => a.Mod));
        Assert.All(ortam.Duzen.Fabrika.Acilanlar, a => ServiceHarness.IsBirimiKapali(a.IsBirimi));
        Assert.Equal(1, ortam.Duzen.Commits);
    }

    // ---------- Audit ve atomiklik ----------

    [Fact]
    public void RunMatching_AuditEventleri_GercekKimliklerleProposeOlarakAyniUowdaYazilir()
    {
        var ortam = Ortam.AT01();

        ortam.Servis.RunMatching(YoneticiId);

        var olaylar = ortam.Duzen.Olaylar();
        Assert.Equal([1, 2], olaylar.Select(o => o.EntityId));
        Assert.All(olaylar, o =>
        {
            Assert.Equal(AuditEntityTypes.Allocation, o.EntityType);
            Assert.Equal(AuditActions.Propose, o.Action);
            Assert.Equal(YoneticiId, o.ActorId);
            Assert.Equal(Simdi, o.Timestamp);
            Assert.Equal(DateTimeKind.Utc, o.Timestamp.Kind);
            Assert.DoesNotContain("@", o.Description);
            Assert.DoesNotContain("hash-", o.Description);
        });
        Assert.Equal("Eşleştirme önerisi oluşturuldu (kalem: 1, talep: 1, miktar: 20).", olaylar[0].Description);
        Assert.Equal("Eşleştirme önerisi oluşturuldu (kalem: 1, talep: 2, miktar: 10).", olaylar[1].Description);
        Assert.Equal(
            ["Allocations.Add", "AuditEvents.Add", "Allocations.Add", "AuditEvents.Add", "Commit"],
            ortam.Duzen.Yazimlar);
    }

    // Hata yalnızca eşleştirme fazında tetiklenir: süre aşımı fazı da aynı işlemleri (iki Expire olayı ve bir Commit) yazar.
    [Theory]
    [InlineData("Allocations.Add", 1)]
    [InlineData("AuditEvents.Add", 3)]
    [InlineData("Commit", 2)]
    public void RunMatching_YazmaHatasi_HicbirTahsisVeProposeOlayiKaliciOlmaz_SureAsimiKalir_TekrarDenemeBasarili(string nokta, int hataSirasi)
    {
        var ortam = Ortam.AT01();
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 99, 1m, reservedUntilUtc: Simdi.AddHours(-1));
        ortam.Duzen.SeedAllocation(AllocationStatus.Accepted, 1, 98, 1m, reservedUntilUtc: Simdi.AddHours(-1));
        var hata = new IOException("disk hatası");
        var sayaclar = new Dictionary<string, int>();
        ortam.Duzen.Depo.BeforeWrite = yazim =>
        {
            sayaclar[yazim] = sayaclar.GetValueOrDefault(yazim) + 1;
            if (yazim == nokta && sayaclar[yazim] == hataSirasi)
            {
                throw hata;
            }
        };

        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.RunMatching(YoneticiId)));

        var anlik = ortam.Duzen.Anlik();
        Assert.Equal([1, 2], anlik.Allocations.Keys.Order()); // yalnızca hazırlanan iki tahsis; yeni tahsis kalmadı
        Assert.All(anlik.Allocations.Values, a => Assert.Equal(AllocationStatus.Expired, a.Status)); // süre aşımı ayrı commit
        Assert.DoesNotContain(ortam.Duzen.Olaylar(), o => o.Action == AuditActions.Propose);
        Assert.Equal(2, ortam.Duzen.Olaylar().Count(o => o.Action == AuditActions.Expire));

        ortam.Duzen.Depo.BeforeWrite = null;
        var tekrar = ortam.Servis.RunMatching(YoneticiId);
        Assert.Equal([3, 4], tekrar.Value.Proposals.Select(o => o.AllocationId));
        Assert.Equal(2, ortam.Duzen.Olaylar().Count(o => o.Action == AuditActions.Propose));
    }

    [Fact]
    public void RunMatching_IkinciOlayYazilirkenHata_ZatenYazilanIlkTahsisDeGeriAlinir()
    {
        var ortam = Ortam.AT01();
        var olayYazimi = 0;
        ortam.Duzen.Depo.BeforeWrite = yazim =>
        {
            if (yazim == "AuditEvents.Add" && ++olayYazimi == 2)
            {
                throw new IOException("ikinci olay yazılamadı");
            }
        };

        Assert.Throws<IOException>(() => ortam.Servis.RunMatching(YoneticiId));

        Assert.Empty(ortam.Duzen.Anlik().Allocations);
        Assert.Empty(ortam.Duzen.Olaylar());
        Assert.Equal(0, ortam.Duzen.Commits);
    }

    [Fact]
    public void RunMatching_YazmaKilidiAlinamazsa_StoreBusy_HicbirSeyYazilmaz()
    {
        var ortam = Ortam.AT01();
        using var mesgulEden = ortam.Duzen.IcFabrika.Begin(UnitOfWorkMode.Write);

        var sonuc = ortam.Servis.RunMatching(YoneticiId);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Empty(ortam.Duzen.Anlik().Allocations);
    }

    [Theory]
    [InlineData("Allocations.Add")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void RunMatching_YazmaSirasindaStoreBusy_SonucaCevrilir_TeknikMetinSizmaz_HicbirSeyKaliciOlmaz(string nokta)
    {
        const string teknikMetin = "teknik-ayrinti: database is locked";
        var ortam = Ortam.AT01();
        ortam.Duzen.HataNoktasi = (nokta, new StoreBusyException(teknikMetin));

        var sonuc = ortam.Servis.RunMatching(YoneticiId);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain(teknikMetin, sonuc.Error.Message);
        Assert.Empty(ortam.Duzen.Anlik().Allocations);
        Assert.Empty(ortam.Duzen.Olaylar());
    }

    [Fact]
    public void RunMatching_BeklenmeyenDepoIstisnasi_Yutulmaz()
    {
        var ortam = Ortam.AT01();
        var hata = new IOException("disk hatası");
        ortam.Duzen.Fabrika.BeginHatasi = hata;

        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.RunMatching(YoneticiId)));
    }

    // ---------- Eşzamanlılık (sahte depo; gerçek kilit Faz 4) ----------

    [Fact]
    public void RunMatching_SureAsimiIleEslestirmeArasindaBaskaIslemStokuAyirirsa_GuncelVeriOkunurAsiriTahsisOlusmaz()
    {
        var ortam = Ortam.AT01();
        var arayaGiren = new AraIslemFabrikasi(ortam.Duzen.Fabrika, ucuncuAcilista: () =>
        {
            using var uow = ortam.Duzen.IcFabrika.Begin(UnitOfWorkMode.Write);
            uow.Allocations.Add(TestData.NewAllocationIn(AllocationStatus.Proposed, 0, 1, 77, 30m));
            uow.Commit();
        });
        var servis = new MatchingService(arayaGiren, ortam.Duzen.Saat, new ExpirationService(arayaGiren));

        var sonuc = servis.RunMatching(YoneticiId);

        Assert.True(sonuc.IsSuccess);
        Assert.Empty(sonuc.Value.Proposals);
        var tahsis = Assert.Single(ortam.Duzen.Anlik().Allocations.Values);
        Assert.Equal(30m, tahsis.Quantity);
    }

    [Fact]
    public void RunMatching_EslestirmeUowAcilmadanAktorPasiflestirilirse_AktorYenidenYuklenirVeIslemReddedilir()
    {
        var ortam = Ortam.AT01();
        var arayaGiren = new AraIslemFabrikasi(ortam.Duzen.Fabrika, ucuncuAcilista: () =>
        {
            using var uow = ortam.Duzen.IcFabrika.Begin(UnitOfWorkMode.Write);
            var yonetici = uow.Users.GetById(YoneticiId)!;
            yonetici.Deactivate();
            uow.Users.Update(yonetici);
            uow.Commit();
        });
        var servis = new MatchingService(arayaGiren, ortam.Duzen.Saat, new ExpirationService(arayaGiren));

        var sonuc = servis.RunMatching(YoneticiId);

        Assert.Equal(BusinessErrorCode.InactiveUser, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Anlik().Allocations);
        Assert.Empty(ortam.Duzen.Olaylar());
    }

    // ---------- Yetki ----------

    [Fact]
    public void RunMatching_Admin_Yetkilidir()
    {
        Assert.True(Ortam.AT01().Servis.RunMatching(YoneticiId).IsSuccess);
    }

    [Theory]
    [MemberData(nameof(EslestirmeYetkisiOlmayanRoller))]
    public void RunMatching_AdminOlmayanAktif_PermissionDenied_SureAsimiTetiklenmezHicbirSeyYazilmaz(UserRole rol)
    {
        var ortam = new Ortam(ekKullanici: TestData.NewUser(rol, 20, isActive: true));
        ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
        ortam.Duzen.SeedNeed(Talep(AsevId, 20m));
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 99, 5m, reservedUntilUtc: Simdi.AddHours(-1));

        var sonuc = ortam.Servis.RunMatching(20);

        Assert.Equal(BusinessErrorCode.PermissionDenied, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Equal(AllocationStatus.Proposed, ortam.Duzen.Anlik().Allocations[1].Status);
        Assert.Empty(ortam.Duzen.Olaylar());
        Assert.Single(ortam.Duzen.Fabrika.Acilanlar);
    }

    [Fact]
    public void RunMatching_PasifYonetici_InactiveUser_HicbirSeyYazilmaz()
    {
        var ortam = Ortam.AT01();

        var sonuc = ortam.Servis.RunMatching(PasifYoneticiId);

        Assert.Equal(BusinessErrorCode.InactiveUser, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Empty(ortam.Duzen.Anlik().Allocations);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(0)]
    [InlineData(-1)]
    public void RunMatching_BulunamayanAktor_PermissionDenied(int aktorId)
    {
        var ortam = Ortam.AT01();

        var sonuc = ortam.Servis.RunMatching(aktorId);

        Assert.Equal(BusinessErrorCode.PermissionDenied, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
    }

    [Fact]
    public void RunMatching_HataMesajlari_ParolaOzetiVeEpostaIcermez()
    {
        var ortam = Ortam.AT01();
        var hatalar = new[] { ortam.Servis.RunMatching(DigerBagisciId).Error, ortam.Servis.RunMatching(PasifYoneticiId).Error, ortam.Servis.RunMatching(99).Error };

        Assert.All(hatalar, hata =>
        {
            Assert.DoesNotContain("hash-", hata!.Message);
            Assert.DoesNotContain("@", hata.Message);
        });
    }

    // ---------- Girdi, API ve mimari ----------

    [Fact]
    public void Yapici_NullBagimlilikReddedilir()
    {
        var ortam = new Ortam();
        var sure = new ExpirationService(ortam.Duzen.Fabrika);

        Assert.Throws<ArgumentNullException>(() => new MatchingService(null!, ortam.Duzen.Saat, sure));
        Assert.Throws<ArgumentNullException>(() => new MatchingService(ortam.Duzen.Fabrika, null!, sure));
        Assert.Throws<ArgumentNullException>(() => new MatchingService(ortam.Duzen.Fabrika, ortam.Duzen.Saat, null!));
        Assert.Throws<ArgumentNullException>(() => new MatchingService(ortam.Duzen.Fabrika, ortam.Duzen.Saat, sure, null!));
    }

    [Fact]
    public void Api_YalnizcaRunMatching_ZamanKullaniciGirdisiOlarakAlinmaz_MotorSaatVeDepoKullanmaz()
    {
        var yontemler = typeof(MatchingService)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .ToArray();
        var motorAlanlari = typeof(MatchingEngine).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        var yontem = Assert.Single(yontemler);
        Assert.Equal("RunMatching", yontem.Name);
        Assert.Equal([typeof(int)], yontem.GetParameters().Select(p => p.ParameterType));
        Assert.DoesNotContain(motorAlanlari, f => f.FieldType == typeof(TimeProvider) || f.FieldType == typeof(IUnitOfWorkFactory));
    }

    // ---------- Yardımcılar ----------

    private const int PasifAliciId = 7;
    private const int PasifBagisciId = DigerBagisciId;

    private static DonationItem Kalem(
        decimal miktar,
        string ad = "Ekmek",
        Unit birim = Unit.Adet,
        StorageCondition saklama = StorageCondition.Ambient,
        DateTime? sonKullanma = null,
        DateTime? teslim = null,
        FoodCategory kategori = FoodCategory.BakeryGoods)
    {
        var varsayilan = sonKullanma is null && teslim is null;
        return new DonationItem
        {
            Category = kategori,
            ProductName = ad,
            TotalQuantity = miktar,
            Unit = birim,
            ExpiryAt = varsayilan ? Simdi.AddDays(31) : sonKullanma,
            DeliveryDeadline = varsayilan ? Simdi.AddDays(30) : teslim,
            StorageCondition = saklama,
            IsShelfStable = true
        };
    }

    private static NeedRequest Talep(
        int alicId,
        decimal miktar,
        Priority oncelik = Priority.High,
        string ad = "Ekmek",
        FoodCategory kategori = FoodCategory.BakeryGoods,
        StorageCondition saklama = StorageCondition.Ambient,
        DateTime? olusturulma = null,
        DateTime? requiredBy = null) =>
        new(alicId, olusturulma ?? Simdi.AddHours(-1))
        {
            Category = kategori,
            ProductName = ad,
            RequestedQuantity = miktar,
            Unit = Unit.Adet,
            Priority = oncelik,
            RequiredBy = requiredBy ?? Simdi.AddDays(20),
            AcceptedStorageCondition = saklama
        };

    private sealed class Ortam
    {
        public Ortam(bool tersSira = false, User? ekKullanici = null)
        {
            var kullanicilar = new List<User>
            {
                new Donor(FirinId, "Fırın Yetkilisi", "firin@example.com", "hash-donor", "Güneş Fırını", "Çarşı", new Location(0, 0)),
                new Donor(DigerBagisciId, "Market Yetkilisi", "market@example.com", "hash-donor", "Market", "Merkez", new Location(1, 1), isActive: false),
                new Recipient(AsevId, "Aşevi Yetkilisi", "asev@example.com", "hash-alici", "Umut Aşevi", "Merkez", new Location(3, 4)),
                new Recipient(OgrenciMerkeziId, "Öğrenci Merkezi", "ogrenci@example.com", "hash-alici", "Öğrenci Merkezi", "Kampüs", new Location(6, 8)),
                new Recipient(PasifAliciId, "Pasif Kurum", "pasif@example.com", "hash-alici", "Pasif Kurum", "Uzak", new Location(2, 2), isActive: false),
                TestData.NewVolunteer(GonulluId),
                TestData.NewAdmin(YoneticiId),
                TestData.NewAdmin(PasifYoneticiId, isActive: false)
            };
            if (ekKullanici is not null)
            {
                kullanicilar.Add(ekKullanici);
            }

            Duzen = new ServiceHarness([.. kullanicilar]);
            IUnitOfWorkFactory fabrika = tersSira ? new TersSiraFabrikasi(Duzen.Fabrika) : Duzen.Fabrika;
            Servis = new MatchingService(fabrika, Duzen.Saat, new ExpirationService(fabrika));
        }

        public ServiceHarness Duzen { get; }

        public MatchingService Servis { get; }

        /// <summary>30 ekmek; Aşevi 20 (Yüksek, uzaklık 5) ve Öğrenci Merkezi 15 (Orta, uzaklık 10) ister (AT-01).</summary>
        public static Ortam AT01()
        {
            var ortam = new Ortam();
            ortam.Duzen.SeedDonation(FirinId, Kalem(30m));
            ortam.Duzen.SeedNeed(Talep(AsevId, 20m, Priority.High, olusturulma: Simdi.AddHours(-2)));
            ortam.Duzen.SeedNeed(Talep(OgrenciMerkeziId, 15m, Priority.Medium, olusturulma: Simdi.AddHours(-1)));
            return ortam;
        }

        /// <summary>Birden çok kalem ve talep; eşit öncelik, mesafe ve zamanlar içerir (sıra bağımsızlığı testi için).</summary>
        public static Ortam CokluVeri(bool tersSira)
        {
            var ortam = new Ortam(tersSira);
            ortam.Duzen.SeedDonation(FirinId, Kalem(12m), Kalem(7m), Kalem(30m, ad: "Pasta"));
            ortam.Duzen.SeedNeed(Talep(AsevId, 9m, Priority.Medium, olusturulma: Simdi.AddHours(-3)));
            ortam.Duzen.SeedNeed(Talep(OgrenciMerkeziId, 14m, Priority.High, olusturulma: Simdi.AddHours(-1)));
            ortam.Duzen.SeedNeed(Talep(OgrenciMerkeziId, 20m, Priority.High, olusturulma: Simdi.AddHours(-1)));
            ortam.Duzen.SeedNeed(Talep(AsevId, 5m, Priority.Low, ad: "Pasta"));
            ortam.Duzen.SeedAllocation(AllocationStatus.Rejected, 1, 2, 14m);
            return ortam;
        }
    }

    /// <summary>
    /// Servislerin açtığı <i>üçüncü</i> iş biriminden önce (yetki okuması, süre aşımı ve eşleştirme sırasıyla üçüncüsü) bir eylem çalıştırır:
    /// süre aşımı tamamlandıktan sonra, eşleştirme kilidi alınmadan önce araya giren başka bir işlemi taklit eder.
    /// </summary>
    private sealed class AraIslemFabrikasi(IUnitOfWorkFactory ic, Action ucuncuAcilista) : IUnitOfWorkFactory
    {
        private int _acilan;

        public IUnitOfWork Begin(UnitOfWorkMode mode)
        {
            if (++_acilan == 3)
            {
                ucuncuAcilista();
            }

            return ic.Begin(mode);
        }
    }

    private sealed class TersSiraFabrikasi(IUnitOfWorkFactory ic) : IUnitOfWorkFactory
    {
        public IUnitOfWork Begin(UnitOfWorkMode mode) => new TersSiraIsBirimi(ic.Begin(mode));
    }

    private sealed class TersSiraIsBirimi(IUnitOfWork ic) : IUnitOfWork
    {
        public UnitOfWorkMode Mode => ic.Mode;

        public IUserRepository Users => TersSiraProxy.Sar(ic.Users);

        public IDonationRepository Donations => TersSiraProxy.Sar(ic.Donations);

        public INeedRequestRepository NeedRequests => TersSiraProxy.Sar(ic.NeedRequests);

        public IAllocationRepository Allocations => TersSiraProxy.Sar(ic.Allocations);

        public IDeliveryRepository Deliveries => ic.Deliveries;

        public IAuditEventRepository AuditEvents => ic.AuditEvents;

        public void Commit() => ic.Commit();

        public void Dispose() => ic.Dispose();
    }

    /// <summary>Bir deponun <c>IReadOnlyList&lt;T&gt;</c> döndüren her yönteminin sonucunu ters sırada döndürür (repository sırasına güvenilmediğini sınamak için).</summary>
    public class TersSiraProxy : DispatchProxy
    {
        private object _hedef = null!;

        public static T Sar<T>(T hedef)
            where T : class
        {
            var vekil = Create<T, TersSiraProxy>();
            ((TersSiraProxy)(object)vekil)._hedef = hedef;
            return vekil;
        }

        protected override object? Invoke(MethodInfo? yontem, object?[]? argumanlar)
        {
            try
            {
                var sonuc = yontem!.Invoke(_hedef, argumanlar);
                if (sonuc is not null
                    && yontem.ReturnType.IsGenericType
                    && yontem.ReturnType.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
                {
                    var elemanlar = ((System.Collections.IEnumerable)sonuc).Cast<object>().Reverse().ToArray();
                    var dizi = Array.CreateInstance(yontem.ReturnType.GetGenericArguments()[0], elemanlar.Length);
                    Array.Copy(elemanlar, dizi, elemanlar.Length);
                    return dizi;
                }

                return sonuc;
            }
            catch (TargetInvocationException hata)
            {
                ExceptionDispatchInfo.Capture(hata.InnerException!).Throw();
                throw;
            }
        }
    }
}
