using System.Reflection;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Reservations;

/// <summary>
/// FR-18, BR-03, BR-11, BR-16, BR-18, DD-03, DD-05, DD-24, DD-39, DD-40, DD-42 (R-11 Faz 3 test planı): süre aşımı işlemi. Geri alma
/// ve eş zamanlılık testleri sahte deponun iş birimi davranışını kullanır; gerçek SQLite transaction, kilit ve eşzamanlılık
/// güvenliğinin kanıtı değildir (AT-26 hata bölümü ve AT-42 (c) Faz 4'te).
/// </summary>
[Trait("Depo", "Sahte")]
public class ExpirationServiceTests
{
    private const int BagisciId = 1;
    private const int AliciId = 2;
    private const int GonulluId = 3;
    private const int YoneticiId = 4;
    private const int PasifId = 8;

    // TestData tahsisleri: CreatedAt = T0, ReservedUntil = T0 + 24 saat (DD-40).
    private static readonly DateTime Vade = TestData.T0.AddHours(24);

    public static TheoryData<UserRole> Roller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            veri.Add(rol);
        }

        return veri;
    }

    public static TheoryData<AllocationStatus> SurePasifDurumlari()
    {
        var veri = new TheoryData<AllocationStatus>();
        foreach (var durum in Enum.GetValues<AllocationStatus>().Where(d => !ReservationPolicy.AppliesTo(d)))
        {
            veri.Add(durum);
        }

        return veri;
    }

    // ---------- Genel işlem: kapsam, atomiklik, tekrar ----------

    [Fact]
    public void ExpireOverdue_AT26Senaryosu_YalnizcaUcUygunTahsisExpiredOlur_HerBiriIcinOlayYazilir()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();

        var sonuc = ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(
            [
                new ExpiredAllocation(1, AllocationStatus.Proposed, ExpirationTrigger.ReservedUntil, Vade),
                new ExpiredAllocation(2, AllocationStatus.Accepted, ExpirationTrigger.ReservedUntil, Vade),
                new ExpiredAllocation(3, AllocationStatus.Assigned, ExpirationTrigger.ReservedUntil, Vade)
            ],
            sonuc.Value.Expired);
        Assert.Empty(sonuc.Value.SkippedAllocationIds);
        Assert.Equal(
            [AllocationStatus.Expired, AllocationStatus.Expired, AllocationStatus.Expired, AllocationStatus.PickedUp, AllocationStatus.Proposed],
            Durumlar(ortam));

        var olaylar = ortam.Duzen.Olaylar();
        Assert.Equal([1, 2, 3], olaylar.Select(o => o.EntityId));
        Assert.All(olaylar, olay =>
        {
            Assert.Equal(AuditEntityTypes.Allocation, olay.EntityType);
            Assert.Equal(AuditActions.Expire, olay.Action);
            Assert.Equal(YoneticiId, olay.ActorId);
            Assert.Equal(Vade, olay.Timestamp);
            Assert.Equal(DateTimeKind.Utc, olay.Timestamp.Kind);
        });
        Assert.Contains("Proposed durumundan Expired", olaylar[0].Description);
        Assert.Contains("Accepted durumundan Expired", olaylar[1].Description);
        Assert.Contains("Assigned durumundan Expired", olaylar[2].Description);
    }

    [Fact]
    public void ExpireOverdue_TekWriteUow_TahsisOlayCiftleriVeTekCommit_UowKapanir()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();

        ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        Assert.Equal(
            [
                "Allocations.TryUpdate", "AuditEvents.Add",
                "Allocations.TryUpdate", "AuditEvents.Add",
                "Allocations.TryUpdate", "AuditEvents.Add",
                "Commit"
            ],
            ortam.Duzen.Yazimlar);
        var (mod, isBirimi) = Assert.Single(ortam.Duzen.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Write, mod);
        Assert.Equal(1, ortam.Duzen.Commits);
        ServiceHarness.IsBirimiKapali(isBirimi);
    }

    [Fact]
    public void ExpireOverdue_IkinciCalistirma_TekrarlanabilirdirHicbirSeyDegistirmez_CommitYapmaz()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();
        ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);
        var once = ortam.Duzen.Anlik();
        ortam.Duzen.SayaclariSifirla();

        var sonuc = ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade.AddHours(1));

        Assert.True(sonuc.IsSuccess);
        Assert.Empty(sonuc.Value.Expired);
        Assert.Empty(sonuc.Value.SkippedAllocationIds);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Equal(0, ortam.Duzen.Commits);
        var sonra = ortam.Duzen.Anlik();
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), sonra.Allocations.OrderBy(k => k.Key));
        Assert.Equal(3, sonra.AuditEvents.Count);
    }

    [Theory]
    [InlineData("Allocations.TryUpdate")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void ExpireOverdue_YazmaHatasi_IstisnaYayilir_HicbirTahsisVeOlayDegismez_TekrarDenemeBasarili(string nokta)
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();
        var once = ortam.Duzen.Anlik();
        var hata = new IOException("disk hatası");
        ortam.Duzen.HataNoktasi = (nokta, hata);

        var yakalanan = Assert.Throws<IOException>(() => ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade));

        Assert.Same(hata, yakalanan);
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), ortam.Duzen.Anlik().Allocations.OrderBy(k => k.Key));
        Assert.Empty(ortam.Duzen.Olaylar());
        Assert.Equal(0, ortam.Duzen.Commits);
        ServiceHarness.IsBirimiKapali(Assert.Single(ortam.Duzen.Fabrika.Acilanlar).IsBirimi);

        ortam.Duzen.HataNoktasi = null;
        Assert.Equal(3, ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade).Value.Expired.Count);
        Assert.Equal(3, ortam.Duzen.Olaylar().Count);
    }

    [Fact]
    public void ExpireOverdue_IkinciOlayYazilirkenHata_ZatenIslenmisGorunenTahsislerDeGeriAlinir()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();
        var once = ortam.Duzen.Anlik();
        var olayYazimi = 0;
        ortam.Duzen.Depo.BeforeWrite = yazim =>
        {
            if (yazim == "AuditEvents.Add" && ++olayYazimi == 2)
            {
                throw new IOException("ikinci olay yazılamadı");
            }
        };

        Assert.Throws<IOException>(() => ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade));

        Assert.Equal(once.Allocations.OrderBy(k => k.Key), ortam.Duzen.Anlik().Allocations.OrderBy(k => k.Key));
        Assert.Empty(ortam.Duzen.Olaylar());
        Assert.Equal(0, ortam.Duzen.Commits);
    }

    [Fact]
    public void ExpireOverdue_YazmaKilidiAlinamazsa_StoreBusy_HicbirSeyYazilmaz()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();
        using var mesgulEden = ortam.Duzen.IcFabrika.Begin(UnitOfWorkMode.Write);

        var sonuc = ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Empty(ortam.Duzen.Olaylar());
    }

    [Theory]
    [InlineData("Allocations.TryUpdate")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void ExpireOverdue_YazmaSirasindaStoreBusy_SonucaCevrilir_TeknikMetinSizmaz_HicbirSeyKaliciOlmaz(string nokta)
    {
        const string teknikMetin = "teknik-ayrinti: database is locked";
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();
        ortam.Duzen.HataNoktasi = (nokta, new StoreBusyException(teknikMetin));

        var sonuc = ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain(teknikMetin, sonuc.Error.Message);
        Assert.Equal(AllocationStatus.Proposed, ortam.Duzen.Anlik().Allocations[1].Status);
        Assert.Empty(ortam.Duzen.Olaylar());
    }

    [Fact]
    public void ExpireOverdue_BeklenmeyenDepoIstisnasi_Yutulmaz()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();
        var hata = new IOException("disk hatası");
        ortam.Duzen.Fabrika.BeginHatasi = hata;

        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade)));
    }

    // ---------- Kapsam: süre sınırı, durumlar, kaynaklar ----------

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void ExpireOverdue_ReservedUntilSiniri_BirTickOncesiDegismez_TamAndaVeSonrasindaExpiredOlur(long tickFarki, bool beklenenExpired)
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed);

        var sonuc = ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade.AddTicks(tickFarki));

        Assert.Equal(beklenenExpired, sonuc.Value.Expired.Count == 1);
        Assert.Equal(beklenenExpired ? AllocationStatus.Expired : AllocationStatus.Proposed, ortam.Duzen.Anlik().Allocations[1].Status);
        Assert.Equal(beklenenExpired ? 1 : 0, ortam.Duzen.Olaylar().Count);
    }

    [Theory]
    [InlineData(AllocationStatus.Proposed)]
    [InlineData(AllocationStatus.Accepted)]
    [InlineData(AllocationStatus.Assigned)]
    public void ExpireOverdue_UygunUcDurumdaKabulSonrasiDaSureSifirlanmazVeUzatilmaz(AllocationStatus durum)
    {
        var ortam = new Ortam();
        ortam.TekTahsis(durum);
        var once = ortam.Duzen.Anlik().Allocations[1];

        var sonuc = ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        Assert.Equal(durum, Assert.Single(sonuc.Value.Expired).PreviousStatus);
        var sonra = ortam.Duzen.Anlik().Allocations[1];
        Assert.Equal(once with { Status = AllocationStatus.Expired }, sonra);
        Assert.Equal(Vade, sonra.ReservedUntil);
        Assert.Equal(TestData.T0, sonra.CreatedAt);
    }

    [Theory]
    [MemberData(nameof(SurePasifDurumlari))]
    public void ExpireOverdue_PickedUpAwaitingVeTerminalDurumlar_SuresiGecseDeDegismez_DeliveryFailedUretilmez(AllocationStatus durum)
    {
        var ortam = new Ortam();
        ortam.TekTahsis(durum);
        ortam.Duzen.SeedDelivery(1, stage: 2);
        var once = ortam.Duzen.Anlik();

        var sonuc = ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade.AddDays(30));

        Assert.True(sonuc.IsSuccess);
        Assert.Empty(sonuc.Value.Expired);
        Assert.Empty(ortam.Duzen.Yazimlar);
        var sonra = ortam.Duzen.Anlik();
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), sonra.Allocations.OrderBy(k => k.Key));
        Assert.Equal(once.Deliveries.OrderBy(k => k.Key), sonra.Deliveries.OrderBy(k => k.Key));
        Assert.DoesNotContain(sonra.Allocations.Values, a => a.Status == AllocationStatus.DeliveryFailed && durum != AllocationStatus.DeliveryFailed);
        Assert.Empty(sonra.AuditEvents);
    }

    [Theory]
    [InlineData(10, 48, ExpirationTrigger.ItemDeliveryDeadline, "kalem teslim son tarihi")]
    [InlineData(48, 10, ExpirationTrigger.ItemExpiryAt, "kalem son kullanma tarihi")]
    public void ExpireOverdue_KalemTarihiReservedUntildenErkenseOnunlaDolar_KaynakAciklamadaYazar(
        int teslimSaat,
        int sonKullanmaSaat,
        ExpirationTrigger beklenen,
        string kaynakMetni)
    {
        var ortam = new Ortam(kalem: Kalem(TestData.T0.AddHours(teslimSaat), TestData.T0.AddHours(sonKullanmaSaat)));
        ortam.TekTahsis(AllocationStatus.Accepted);
        var kalemTarihi = TestData.T0.AddHours(10);

        var oncesi = ortam.Servis.ExpireOverdueAllocations(YoneticiId, kalemTarihi.AddTicks(-1));
        var sonrasi = ortam.Servis.ExpireOverdueAllocations(YoneticiId, kalemTarihi);

        Assert.Empty(oncesi.Value.Expired);
        var gecis = Assert.Single(sonrasi.Value.Expired);
        Assert.Equal((beklenen, kalemTarihi), (gecis.Trigger, gecis.DeadlineUtc));
        var olay = Assert.Single(ortam.Duzen.Olaylar());
        Assert.Contains(kaynakMetni, olay.Description);
        Assert.Contains(kalemTarihi.ToString("O", System.Globalization.CultureInfo.InvariantCulture), olay.Description);
        Assert.Equal(Vade, ortam.Duzen.Anlik().Allocations[1].ReservedUntil);
    }

    [Fact]
    public void ExpireOverdue_AciklamaSabitSablondur_EskiDurumKaynakVeSonTarihiIcerir_KullaniciVerisiIcermez()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed);

        ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        var olay = Assert.Single(ortam.Duzen.Olaylar());
        Assert.Equal(
            "Süre aşımı: tahsis Proposed durumundan Expired durumuna geçirildi (rezervasyon süresi: 2026-12-10T12:00:00.0000000Z).",
            olay.Description);
        Assert.DoesNotContain("@", olay.Description);
        Assert.DoesNotContain("hash-", olay.Description);
    }

    // ---------- R-11 (DD-42) Faz 3 test planı ----------

    [Fact]
    public void R11_AssignedDaGecikmisPickedUpKaydi_SureDolunca_Expired_MiktarSerbestKalir_BilinenSinirlama()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Assigned, miktar: 12m);
        ortam.Duzen.SeedDelivery(1, stage: 1);
        var bagis = new DonationService(ortam.Duzen.Fabrika, ortam.Duzen.Saat);
        ortam.Duzen.Saat.SetUtcNow(new DateTimeOffset(TestData.T0.AddHours(1)));
        var once = bagis.GetDonation(BagisciId, 1).Value.Items[0].Quantities;

        var sonuc = ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        Assert.Equal(AllocationStatus.Assigned, Assert.Single(sonuc.Value.Expired).PreviousStatus);
        ortam.Duzen.Saat.SetUtcNow(new DateTimeOffset(TestData.T0.AddHours(2)));
        var sonra = bagis.GetDonation(BagisciId, 1).Value.Items[0].Quantities;
        Assert.Equal((12m, 18m), (once.Active, once.Remaining));
        Assert.Equal((0m, 30m), (sonra.Active, sonra.Remaining));
    }

    [Fact]
    public void R11_AssignedTahsiste_OlayAciklamasiGonulluAtandiginiVeTeslimAlmaKaydiOlmadiginiBelirtir()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Assigned);
        ortam.Duzen.SeedDelivery(1, stage: 1);

        ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        var olay = Assert.Single(ortam.Duzen.Olaylar());
        Assert.Equal(
            "Süre aşımı: tahsis Assigned durumundan Expired durumuna geçirildi (rezervasyon süresi: 2026-12-10T12:00:00.0000000Z). Gönüllü atanmıştı; teslim alma kaydı yoktu.",
            olay.Description); // gönüllü kimliği veya adı yazılmaz
    }

    [Fact]
    public void R11_AssignedAmaTeslimatKaydiBeklenenDegilse_AciklamaBunuBelirtir_AcikGorevNotuEklenmez()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Assigned);

        ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        var olay = Assert.Single(ortam.Duzen.Olaylar());
        Assert.EndsWith("Teslimat kaydında gönüllü ataması veya teslim alma durumu beklenenden farklıydı.", olay.Description);
    }

    [Fact]
    public void R11_ProposedVeAcceptedAciklamasinda_GonulluNotuYoktur()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed);
        ortam.TekTahsis(AllocationStatus.Accepted);

        ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        Assert.All(ortam.Duzen.Olaylar(), olay => Assert.DoesNotContain("Gönüllü", olay.Description));
    }

    [Fact]
    public void R11_ExpiredSonrasiTeslimatKaydiSilinmezVeDegismez_PickedUpAtYazilmaz()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Assigned);
        ortam.Duzen.SeedDelivery(1, stage: 1);
        var once = ortam.Duzen.Anlik().Deliveries.Single().Value;

        ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        var sonra = Assert.Single(ortam.Duzen.Anlik().Deliveries).Value;
        Assert.Equal(once, sonra);
        Assert.Null(sonra.PickedUpAt);
        Assert.Equal(AllocationStatus.Expired, ortam.Duzen.Anlik().Allocations[1].Status);
        Assert.DoesNotContain(ortam.Duzen.Anlik().Allocations.Values, a => a.Status == AllocationStatus.DeliveryFailed);
    }

    // ---------- Stok ve diğer kayıtlar ----------

    [Fact]
    public void ExpireOverdue_StokiDogrudanDegistirmez_YalnizcaTahsisDurumuDegisir_MiktarDurumdanHesaplanir()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed, miktar: 10m);
        ortam.TekTahsis(AllocationStatus.Accepted, miktar: 5m, reservedUntil: Vade.AddDays(10));
        var bagis = new DonationService(ortam.Duzen.Fabrika, ortam.Duzen.Saat);
        var once = ortam.Duzen.Anlik();
        var oncekiMiktarlar = bagis.GetDonation(BagisciId, 1).Value.Items[0].Quantities;

        ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade);

        var sonra = ortam.Duzen.Anlik();
        var sonrakiMiktarlar = bagis.GetDonation(BagisciId, 1).Value.Items[0].Quantities;
        Assert.Equal((30m, 15m, 15m), (oncekiMiktarlar.Total, oncekiMiktarlar.Active, oncekiMiktarlar.Remaining));
        Assert.Equal((30m, 5m, 25m), (sonrakiMiktarlar.Total, sonrakiMiktarlar.Active, sonrakiMiktarlar.Remaining));
        Assert.Equal(once.Donations.OrderBy(k => k.Key), sonra.Donations.OrderBy(k => k.Key));
        Assert.Equal(once.NeedRequests.OrderBy(k => k.Key), sonra.NeedRequests.OrderBy(k => k.Key));
        Assert.Equal(once.Users.OrderBy(k => k.Key), sonra.Users.OrderBy(k => k.Key));
        Assert.Equal(
            once.Allocations.Values.Select(a => a with { Status = AllocationStatus.Proposed }).OrderBy(a => a.Id),
            sonra.Allocations.Values.Select(a => a with { Status = AllocationStatus.Proposed }).OrderBy(a => a.Id));
    }

    [Fact]
    public void ExpireOverdue_SuresiGecmisKayitYenidenAcilistaKaybolmaz_SonrakiTetikleyicideIslenir()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed);

        // Uygulamanın kapatılıp açılması: aynı depoya bağlı yeni servis örneği.
        var yenidenAcilan = new ExpirationService(ortam.Duzen.IcFabrika);
        var sonuc = yenidenAcilan.ExpireOverdueAllocations(YoneticiId, Vade.AddDays(3));

        Assert.Equal(1, Assert.Single(sonuc.Value.Expired).AllocationId);
        Assert.Equal(Vade.AddDays(3), Assert.Single(ortam.Duzen.Olaylar()).Timestamp);
    }

    [Fact]
    public void ExpireOverdue_DurumKosulluGuncellemeReddedilirse_TahsisAtlanir_OlayYazilmaz_DigerleriIslenir()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();
        var yarisFabrikasi = new YarisFabrikasi(ortam.Duzen.Fabrika, kaybedenTahsisId: 2);
        var servis = new ExpirationService(yarisFabrikasi);

        var sonuc = servis.ExpireOverdueAllocations(YoneticiId, Vade);

        Assert.Equal([1, 3], sonuc.Value.Expired.Select(e => e.AllocationId));
        Assert.Equal([2], sonuc.Value.SkippedAllocationIds);
        Assert.Equal(AllocationStatus.Accepted, ortam.Duzen.Anlik().Allocations[2].Status);
        Assert.Equal([1, 3], ortam.Duzen.Olaylar().Select(o => o.EntityId));
        Assert.Equal(1, ortam.Duzen.Commits);
    }

    [Fact]
    public void ExpireOverdue_TahsisinKalemiYoksa_VeriButunluguHatasiIstisnaOlarakYayilir_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, donationItemId: 77, needRequestId: 1, 10m);

        Assert.Throws<InvalidOperationException>(() => ortam.Servis.ExpireOverdueAllocations(YoneticiId, Vade));

        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Empty(ortam.Duzen.Olaylar());
    }

    // ---------- Aktör ve girdi ----------

    [Theory]
    [MemberData(nameof(Roller))]
    public void Aktor_AyriIzinGerekmez_VarOlanHerAktifKullaniciTetikleyebilir_OlayAktoruTetikleyendir(UserRole rol)
    {
        var ortam = new Ortam(ekKullanici: TestData.NewUser(rol, 20, isActive: true));
        ortam.TekTahsis(AllocationStatus.Proposed);

        var sonuc = ortam.Servis.ExpireOverdueAllocations(20, Vade);

        Assert.Single(sonuc.Value.Expired);
        Assert.Equal(20, Assert.Single(ortam.Duzen.Olaylar()).ActorId);
    }

    [Fact]
    public void Aktor_PasifKullanici_InactiveUser_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed);

        var sonuc = ortam.Servis.ExpireOverdueAllocations(PasifId, Vade);

        Assert.Equal(BusinessErrorCode.InactiveUser, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Equal(AllocationStatus.Proposed, ortam.Duzen.Anlik().Allocations[1].Status);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(0)]
    [InlineData(-1)]
    public void Aktor_BulunamayanKullanici_PermissionDenied_HicbirSeyYazilmaz(int aktorId)
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed);

        var genel = ortam.Servis.ExpireOverdueAllocations(aktorId, Vade);
        var tek = ortam.Servis.ExpireIfOverdue(aktorId, 1, Vade);

        Assert.Equal(BusinessErrorCode.PermissionDenied, genel.Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, tek.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void NowUtc_UtcOlmayanDeger_DonusturulmedenReddedilir_UowAcilmaz(DateTimeKind tur)
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed);
        var yerel = DateTime.SpecifyKind(Vade, tur);

        Assert.Throws<ArgumentException>(() => ortam.Servis.ExpireOverdueAllocations(YoneticiId, yerel));
        Assert.Throws<ArgumentException>(() => ortam.Servis.ExpireIfOverdue(YoneticiId, 1, yerel));

        Assert.Empty(ortam.Duzen.Fabrika.Acilanlar);
    }

    [Fact]
    public void Servis_SaatiKendisiOkumaz_NowUtcCagirandanGelir_TekDegerAcikBiciminde()
    {
        var kurucular = typeof(ExpirationService).GetConstructors();
        var alanlar = typeof(ExpirationService).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        var yapici = Assert.Single(kurucular);
        Assert.Equal([typeof(IUnitOfWorkFactory)], yapici.GetParameters().Select(p => p.ParameterType));
        Assert.DoesNotContain(alanlar, f => f.FieldType == typeof(TimeProvider));
        Assert.Equal(
            ["ExpireIfOverdue", "ExpireOverdueAllocations"],
            typeof(ExpirationService).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(m => m.Name).Order());
    }

    // ---------- Tek tahsis ----------

    [Fact]
    public void ExpireIfOverdue_YalnizcaIstenenTahsisiIsler_DigerSuresiDolmuslarahDokunmaz()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();

        var sonuc = ortam.Servis.ExpireIfOverdue(AliciId, 2, Vade);

        var gecis = Assert.Single(sonuc.Value.Expired);
        Assert.Equal((2, AllocationStatus.Accepted), (gecis.AllocationId, gecis.PreviousStatus));
        Assert.Equal(
            [AllocationStatus.Proposed, AllocationStatus.Expired, AllocationStatus.Assigned, AllocationStatus.PickedUp, AllocationStatus.Proposed],
            Durumlar(ortam));
        var olay = Assert.Single(ortam.Duzen.Olaylar());
        Assert.Equal((2, AliciId, AuditActions.Expire), (olay.EntityId, olay.ActorId, olay.Action));
        Assert.Equal(["Allocations.TryUpdate", "AuditEvents.Add", "Commit"], ortam.Duzen.Yazimlar);
    }

    [Fact]
    public void ExpireIfOverdue_SuresiDolmamisVeyaSurePasifDurumdaOlan_DegismezBosSonucDoner_CommitYapilmaz()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();

        var taze = ortam.Servis.ExpireIfOverdue(AliciId, 5, Vade);
        var pickedUp = ortam.Servis.ExpireIfOverdue(AliciId, 4, Vade.AddDays(30));
        var vadesiGelmemis = ortam.Servis.ExpireIfOverdue(AliciId, 1, Vade.AddTicks(-1));

        Assert.All(new[] { taze, pickedUp, vadesiGelmemis }, sonuc =>
        {
            Assert.True(sonuc.IsSuccess);
            Assert.Empty(sonuc.Value.Expired);
        });
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Equal(0, ortam.Duzen.Commits);
        Assert.Equal(AllocationStatus.PickedUp, ortam.Duzen.Anlik().Allocations[4].Status);
    }

    [Fact]
    public void ExpireIfOverdue_BulunamayanTahsis_NotFound_HicbirSeyYazilmaz()
    {
        var ortam = Ortam.UcSuresiDolmusBirPickedUpBirTaze();

        var sonuc = ortam.Servis.ExpireIfOverdue(AliciId, 99, Vade);

        Assert.Equal(BusinessErrorCode.NotFound, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
    }

    [Fact]
    public void ExpireIfOverdue_SonuncuAT09_ExpiredGeciciDegilKalicidir_KullaniciIsleminiReddetmekGeriAlmaz()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed);

        ortam.Servis.ExpireIfOverdue(AliciId, 1, Vade);

        // Kullanıcının kabulü: süre aşımı kendi transaction'ında commit edildiği için tahsis Expired'dır ve kabul reddedilir.
        Assert.Equal(1, ortam.Duzen.Commits);
        using (var uow = ortam.Duzen.IcFabrika.Begin(UnitOfWorkMode.Read))
        {
            var tahsis = uow.Allocations.GetById(1)!;
            Assert.Throws<InvalidOperationException>(tahsis.Accept);
        }

        Assert.Equal(AllocationStatus.Expired, ortam.Duzen.Anlik().Allocations[1].Status);
    }

    [Fact]
    public void ExpireIfOverdue_DurumKosulluGuncellemeReddedilirse_AtlanirVeOlayYazilmaz()
    {
        var ortam = new Ortam();
        ortam.TekTahsis(AllocationStatus.Proposed);
        var servis = new ExpirationService(new YarisFabrikasi(ortam.Duzen.Fabrika, kaybedenTahsisId: 1));

        var sonuc = servis.ExpireIfOverdue(AliciId, 1, Vade);

        Assert.Empty(sonuc.Value.Expired);
        Assert.Equal([1], sonuc.Value.SkippedAllocationIds);
        Assert.Empty(ortam.Duzen.Olaylar());
        Assert.Equal(0, ortam.Duzen.Commits);
    }

    // ---------- Yardımcılar ----------

    private static List<AllocationStatus> Durumlar(Ortam ortam) =>
        ortam.Duzen.Anlik().Allocations.OrderBy(k => k.Key).Select(k => k.Value.Status).ToList();

    private static DonationItem Kalem(DateTime teslimSonTarihi, DateTime sonKullanma) => new()
    {
        Category = FoodCategory.BakeryGoods,
        ProductName = "Ekmek",
        TotalQuantity = 30m,
        Unit = Unit.Adet,
        ExpiryAt = sonKullanma,
        DeliveryDeadline = teslimSonTarihi,
        StorageCondition = StorageCondition.Ambient,
        IsShelfStable = true
    };

    private sealed class Ortam
    {
        public Ortam(DonationItem? kalem = null, User? ekKullanici = null)
        {
            var kullanicilar = new List<User>
            {
                TestData.NewDonor(BagisciId),
                TestData.NewRecipient(AliciId),
                TestData.NewVolunteer(GonulluId),
                TestData.NewAdmin(YoneticiId),
                TestData.NewDonor(PasifId, isActive: false)
            };
            if (ekKullanici is not null)
            {
                kullanicilar.Add(ekKullanici);
            }

            Duzen = new ServiceHarness([.. kullanicilar]);
            // Varsayılan kalemin tarihleri tahsis sürelerinden çok sonradır; süreyi yalnızca ReservedUntil belirler.
            Duzen.SeedDonation(BagisciId, kalem ?? Kalem(TestData.T0.AddDays(30), TestData.T0.AddDays(31)));

            Servis = new ExpirationService(Duzen.Fabrika);
        }

        public ServiceHarness Duzen { get; }

        public ExpirationService Servis { get; }

        public void TekTahsis(AllocationStatus durum, decimal miktar = 10m, DateTime? reservedUntil = null) =>
            Duzen.SeedAllocation(durum, donationItemId: 1, needRequestId: 1, miktar, reservedUntil);

        /// <summary>
        /// AT-26 verisi: 1 Proposed, 2 Accepted, 3 Assigned (üçü de süresi dolmuş), 4 PickedUp (süresi dolmuş ama değişmez),
        /// 5 Proposed (süresi dolmamış).
        /// </summary>
        public static Ortam UcSuresiDolmusBirPickedUpBirTaze()
        {
            var ortam = new Ortam();
            ortam.TekTahsis(AllocationStatus.Proposed, 2m);
            ortam.TekTahsis(AllocationStatus.Accepted, 2m);
            ortam.TekTahsis(AllocationStatus.Assigned, 2m);
            ortam.TekTahsis(AllocationStatus.PickedUp, 2m);
            ortam.TekTahsis(AllocationStatus.Proposed, 2m, Vade.AddDays(5));
            ortam.Duzen.SeedDelivery(3, stage: 1);
            return ortam;
        }
    }

    /// <summary>
    /// Eş zamanlı bir işlemin aynı tahsisi önceden ilerlettiği durumu taklit eder: belirtilen tahsis için durum koşullu güncelleme,
    /// hiçbir şey yazmadan <c>false</c> döndürür (<c>IAllocationRepository.TryUpdate</c> sözleşmesi).
    /// </summary>
    private sealed class YarisFabrikasi(IUnitOfWorkFactory ic, int kaybedenTahsisId) : IUnitOfWorkFactory
    {
        public IUnitOfWork Begin(UnitOfWorkMode mode) => new YarisIsBirimi(ic.Begin(mode), kaybedenTahsisId);
    }

    private sealed class YarisIsBirimi(IUnitOfWork ic, int kaybedenTahsisId) : IUnitOfWork
    {
        public UnitOfWorkMode Mode => ic.Mode;

        public IUserRepository Users => ic.Users;

        public IDonationRepository Donations => ic.Donations;

        public INeedRequestRepository NeedRequests => ic.NeedRequests;

        public IAllocationRepository Allocations => new YarisTahsisDeposu(ic.Allocations, kaybedenTahsisId);

        public IDeliveryRepository Deliveries => ic.Deliveries;

        public IAuditEventRepository AuditEvents => ic.AuditEvents;

        public void Commit() => ic.Commit();

        public void Dispose() => ic.Dispose();
    }

    private sealed class YarisTahsisDeposu(IAllocationRepository ic, int kaybedenTahsisId) : IAllocationRepository
    {
        public Allocation Add(Allocation allocation) => ic.Add(allocation);

        public Allocation? GetById(int id) => ic.GetById(id);

        public IReadOnlyList<Allocation> GetByDonationItem(int donationItemId) => ic.GetByDonationItem(donationItemId);

        public IReadOnlyList<Allocation> GetByNeedRequest(int needRequestId) => ic.GetByNeedRequest(needRequestId);

        public IReadOnlyList<Allocation> GetByStatuses(IReadOnlyCollection<AllocationStatus> statuses) => ic.GetByStatuses(statuses);

        public IReadOnlyList<Allocation> GetAll() => ic.GetAll();

        public bool TryUpdate(Allocation allocation, AllocationStatus expectedStatus) =>
            allocation.Id != kaybedenTahsisId && ic.TryUpdate(allocation, expectedStatus);
    }
}
