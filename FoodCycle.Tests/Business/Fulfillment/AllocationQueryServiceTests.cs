using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Fulfillment;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.InMemory;

namespace FoodCycle.Tests.Business.Fulfillment;

/// <summary>
/// DD-47, DD-24, AT-25, UC-07, UC-10, UC-14: tahsis ve teslimat görevlerinin rol kapsamlı, salt okunur listelenmesi ve "süresi doldu,
/// işlenmedi" işareti.
/// </summary>
[Trait("Depo", "Sahte")]
public class AllocationQueryServiceTests
{
    private const int BagisciId = 1;
    private const int AliciId = 2;
    private const int GonulluId = 3;
    private const int YoneticiId = 4;
    private const int DigerAliciId = 6;
    private const int DigerBagisciId = 7;
    private const int DigerGonulluId = 8;

    // TestData: tahsis T0'da oluşur, ReservedUntil = T0 + 24 saat; kalemin teslim son tarihi de T0 + 1 gün (eşitlikte ReservedUntil geçerlidir).
    private static readonly DateTime SonTarih = TestData.T0.AddHours(24);

    [Fact]
    public void Yonetici_ButunTahsisleri_KimlikSirasiylaVeAdresleriyleGorur()
    {
        var (servis, harness) = KurVeriyle();

        var sonuc = servis.ListAllocations(YoneticiId);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal([1, 2, 3, 4], sonuc.Value.Select(t => t.Id));
        Assert.All(sonuc.Value, t => Assert.NotNull(t.PickupAddress));
        Assert.All(sonuc.Value, t => Assert.NotNull(t.DropOffAddress));
        Assert.Single(harness.Fabrika.Acilanlar);
    }

    [Fact]
    public void Alici_YalnizcaKendiTaleplerininTahsisleriniGorur_YalnizcaKendiAdresiniGorur()
    {
        var (servis, _) = KurVeriyle();

        var sonuc = servis.ListAllocations(AliciId);

        Assert.Equal([1, 2, 3], sonuc.Value.Select(t => t.Id));
        Assert.All(sonuc.Value, t => Assert.Equal(AliciId, t.RecipientId));
        Assert.All(sonuc.Value, t => Assert.Null(t.PickupAddress));
        Assert.All(sonuc.Value, t => Assert.Equal("Merkez Mah. 7", t.DropOffAddress));
        Assert.Equal([4], servis.ListAllocations(DigerAliciId).Value.Select(t => t.Id));
    }

    [Fact]
    public void Bagisci_YalnizcaKendiKalemlerininTahsisleriniGorur_YalnizcaKendiAdresiniGorur()
    {
        var (servis, _) = KurVeriyle();

        var sonuc = servis.ListAllocations(BagisciId);

        Assert.Equal([1, 2, 4], sonuc.Value.Select(t => t.Id));
        Assert.All(sonuc.Value, t => Assert.Equal(BagisciId, t.DonorId));
        Assert.All(sonuc.Value, t => Assert.Equal("Çarşı Mah. 1", t.PickupAddress));
        Assert.All(sonuc.Value, t => Assert.Null(t.DropOffAddress));
        Assert.Equal([3], servis.ListAllocations(DigerBagisciId).Value.Select(t => t.Id));
    }

    [Fact]
    public void Gonullu_YalnizcaKendisineAtanmisTeslimatlariAdresleriyleGorur()
    {
        var (servis, _) = KurVeriyle();

        var sonuc = servis.ListAllocations(GonulluId);

        var tahsis = Assert.Single(sonuc.Value);
        Assert.Equal(2, tahsis.Id);
        Assert.Equal(GonulluId, tahsis.VolunteerId);
        Assert.Equal("Çarşı Mah. 1", tahsis.PickupAddress);
        Assert.Equal("Merkez Mah. 7", tahsis.DropOffAddress);
        Assert.Equal([4], servis.ListAllocations(DigerGonulluId).Value.Select(t => t.Id));
    }

    [Fact]
    public void Gorunum_AlanlariKayitlardanDogruAktarir()
    {
        var harness = Duzen();
        var bagis = harness.SeedDonation(BagisciId, 1);
        var talep = harness.SeedNeed(AliciId);
        harness.SeedAllocation(AllocationStatus.Proposed, bagis.Items[0].Id, talep.Id, 12.5m);
        var servis = Servis(harness);

        var t = Assert.Single(servis.ListAllocations(YoneticiId).Value);

        Assert.Equal(AllocationStatus.Proposed, t.Status);
        Assert.Equal(12.5m, t.Quantity);
        Assert.Equal(Unit.Adet, t.Unit);
        Assert.Equal(FoodCategory.BakeryGoods, t.Category);
        Assert.Equal("Ekmek", t.ProductName);
        Assert.Equal(bagis.Id, t.DonationId);
        Assert.Equal(bagis.Items[0].Id, t.DonationItemId);
        Assert.Equal(BagisciId, t.DonorId);
        Assert.Equal("Güneş Fırını", t.DonorOrganizationName);
        Assert.Equal(talep.Id, t.NeedRequestId);
        Assert.Equal(AliciId, t.RecipientId);
        Assert.Equal("Umut Aşevi", t.RecipientOrganizationName);
        Assert.Equal(Priority.High, t.Priority);
        Assert.Equal(TestData.T0, t.NeedCreatedAt);
        Assert.Equal(TestData.NewDonor().Location.DistanceTo(TestData.NewRecipient().Location), t.Distance);
        Assert.Equal(TestData.T0, t.CreatedAt);
        Assert.Equal(SonTarih, t.ReservedUntil);
        Assert.Equal(SonTarih, t.EffectiveDeadline);
        Assert.False(t.IsOverdueUnprocessed);
        Assert.Null(t.VolunteerId);
        Assert.Null(t.AssignedAt);
        Assert.Null(t.PickedUpAt);
        Assert.Null(t.DroppedOffAt);
        Assert.Null(t.ConfirmedAt);
    }

    [Fact]
    public void Gorunum_TeslimatZamanlariniAktarir()
    {
        var harness = Duzen();
        var bagis = harness.SeedDonation(BagisciId, 1);
        var talep = harness.SeedNeed(AliciId);
        harness.SeedAllocation(AllocationStatus.Delivered, bagis.Items[0].Id, talep.Id, 5m);
        harness.SeedDelivery(1, stage: 4, volunteerId: GonulluId);

        var t = Assert.Single(Servis(harness).ListAllocations(AliciId).Value);

        Assert.Equal(GonulluId, t.VolunteerId);
        Assert.Equal(TestData.T0.AddHours(1), t.AssignedAt);
        Assert.Equal(TestData.T0.AddHours(2), t.PickedUpAt);
        Assert.Equal(TestData.T0.AddHours(3), t.DroppedOffAt);
        Assert.Equal(TestData.T0.AddHours(4), t.ConfirmedAt);
    }

    public static TheoryData<AllocationStatus, long, bool> SureIsaretiSinirlari()
    {
        var veri = new TheoryData<AllocationStatus, long, bool>();
        foreach (var durum in Enum.GetValues<AllocationStatus>())
        {
            var islenebilir = durum is AllocationStatus.Proposed or AllocationStatus.Accepted or AllocationStatus.Assigned;
            veri.Add(durum, -1, false);
            veri.Add(durum, 0, islenebilir);
            veri.Add(durum, 1, islenebilir);
        }

        return veri;
    }

    [Theory]
    [MemberData(nameof(SureIsaretiSinirlari))]
    public void SureDolduIslenmediIsareti_SonTarihSinirinda_YalnizcaSureAsimiUygulanabilirDurumlarda(
        AllocationStatus durum,
        long tickFarki,
        bool beklenen)
    {
        var harness = Duzen();
        var bagis = harness.SeedDonation(BagisciId, 1);
        var talep = harness.SeedNeed(AliciId);
        harness.SeedAllocation(durum, bagis.Items[0].Id, talep.Id, 5m);
        harness.Saat.SetUtcNow(new DateTimeOffset(SonTarih.AddTicks(tickFarki)));

        var t = Assert.Single(Servis(harness).ListAllocations(YoneticiId).Value);

        Assert.Equal(beklenen, t.IsOverdueUnprocessed);
        Assert.Equal(durum, t.Status);
    }

    [Fact]
    public void EtkinSonTarih_KaleminDahaErkenTeslimSonTarihiniKullanir()
    {
        var harness = Duzen();
        var kalem = TestData.NewItem();
        kalem.DeliveryDeadline = TestData.T0.AddHours(3);
        var bagis = harness.SeedDonation(BagisciId, kalem);
        var talep = harness.SeedNeed(AliciId);
        harness.SeedAllocation(AllocationStatus.Accepted, bagis.Items[0].Id, talep.Id, 5m);

        var t = Assert.Single(Servis(harness).ListAllocations(YoneticiId).Value);

        Assert.Equal(TestData.T0.AddHours(3), t.EffectiveDeadline);
        Assert.Equal(SonTarih, t.ReservedUntil);
        Assert.True(t.IsOverdueUnprocessed);
    }

    [Fact]
    public void AT25_Listeleme_SuresiDolmusTahsisiDegistirmez_HicbirSeyYazmaz()
    {
        var (servis, harness) = KurVeriyle();
        harness.Saat.SetUtcNow(new DateTimeOffset(SonTarih.AddHours(1)));
        var once = harness.Anlik();

        foreach (var aktor in new[] { YoneticiId, AliciId, BagisciId, GonulluId })
        {
            Assert.True(servis.ListAllocations(aktor).IsSuccess);
        }

        Assert.True(servis.ListOpenDeliveryTasks(GonulluId).IsSuccess);

        var sonra = harness.Anlik();
        Assert.Equal(
            once.Allocations.Values.Select(a => (a.Id, a.Status)),
            sonra.Allocations.Values.Select(a => (a.Id, a.Status)));
        Assert.Equal(once.AuditEvents.Count, sonra.AuditEvents.Count);
        Assert.Equal(once.Deliveries.Count, sonra.Deliveries.Count);
        Assert.Empty(harness.Yazimlar);
        Assert.Equal(0, harness.Commits);
        Assert.All(harness.Fabrika.Acilanlar, a => Assert.Equal(UnitOfWorkMode.Read, a.Mod));
        Assert.All(harness.Fabrika.Acilanlar, a => ServiceHarness.IsBirimiKapali(a.IsBirimi));
        Assert.Contains(servis.ListAllocations(YoneticiId).Value, t => t.IsOverdueUnprocessed);
    }

    [Fact]
    public void AcikGorevler_YalnizcaKabulEdilmisVeGonullusuOlmayanTeslimatlar()
    {
        var harness = Duzen();
        var bagis = harness.SeedDonation(BagisciId, 1);
        var kalem = bagis.Items[0].Id;
        var talep = harness.SeedNeed(AliciId, 100m);
        harness.SeedAllocation(AllocationStatus.Accepted, kalem, talep.Id, 1m);   // 1: açık görev
        harness.SeedAllocation(AllocationStatus.Assigned, kalem, talep.Id, 1m);   // 2: gönüllüsü var
        harness.SeedAllocation(AllocationStatus.Proposed, kalem, talep.Id, 1m);   // 3: teslimat yok
        harness.SeedAllocation(AllocationStatus.Expired, kalem, talep.Id, 1m);    // 4: kabulden sonra süresi dolmuş, teslimat gönüllüsüz
        harness.SeedAllocation(AllocationStatus.Accepted, kalem, talep.Id, 1m);   // 5: açık görev
        harness.SeedDelivery(1, stage: 0);
        harness.SeedDelivery(2, stage: 1, volunteerId: DigerGonulluId);
        harness.SeedDelivery(4, stage: 0);
        harness.SeedDelivery(5, stage: 0);

        var sonuc = Servis(harness).ListOpenDeliveryTasks(GonulluId);

        Assert.Equal([1, 5], sonuc.Value.Select(t => t.Id));
        Assert.All(sonuc.Value, t => Assert.Null(t.VolunteerId));
        // DD-49: görev üstlenilene kadar gönüllüye kurum adresi verilmez; kurum adı ve X/Y uzaklığı görev seçimi için yeterlidir.
        Assert.All(sonuc.Value, t => Assert.Null(t.PickupAddress));
        Assert.All(sonuc.Value, t => Assert.Null(t.DropOffAddress));
        Assert.All(sonuc.Value, t => Assert.False(string.IsNullOrEmpty(t.DonorOrganizationName)));
    }

    [Theory]
    [InlineData(BagisciId)]
    [InlineData(AliciId)]
    [InlineData(YoneticiId)]
    public void AcikGorevler_GonulluOlmayanRol_PermissionDenied(int aktorId)
    {
        var (servis, harness) = KurVeriyle();

        var sonuc = servis.ListOpenDeliveryTasks(aktorId);

        Assert.Equal(BusinessErrorCode.PermissionDenied, sonuc.Error!.Code);
        Assert.Empty(harness.Yazimlar);
    }

    [Fact]
    public void PasifAktor_InactiveUser_BilinmeyenAktor_PermissionDenied()
    {
        var harness = new ServiceHarness(
            TestData.NewDonor(BagisciId, isActive: false),
            TestData.NewRecipient(AliciId, isActive: false),
            TestData.NewVolunteer(GonulluId, isActive: false),
            TestData.NewAdmin(YoneticiId, isActive: false));
        var servis = Servis(harness);

        foreach (var aktor in new[] { BagisciId, AliciId, GonulluId, YoneticiId })
        {
            Assert.Equal(BusinessErrorCode.InactiveUser, servis.ListAllocations(aktor).Error!.Code);
        }

        Assert.Equal(BusinessErrorCode.InactiveUser, servis.ListOpenDeliveryTasks(GonulluId).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, servis.ListAllocations(99).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, servis.ListOpenDeliveryTasks(99).Error!.Code);
    }

    [Fact]
    public void DepoMesgul_StoreBusy_TeknikAyrintiSizmaz()
    {
        var (servis, harness) = KurVeriyle();
        harness.Fabrika.BeginHatasi = new StoreBusyException("database is locked: C:\\gizli.db");

        foreach (var sonuc in new[] { servis.ListAllocations(YoneticiId), servis.ListOpenDeliveryTasks(GonulluId) })
        {
            Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
            Assert.DoesNotContain("gizli", sonuc.Error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void BeklenmeyenTeknikHata_Gizlenmez()
    {
        var (servis, harness) = KurVeriyle();
        harness.Fabrika.BeginHatasi = new InvalidOperationException("disk");

        Assert.Throws<InvalidOperationException>(() => servis.ListAllocations(YoneticiId));
        Assert.Throws<InvalidOperationException>(() => servis.ListOpenDeliveryTasks(GonulluId));
    }

    [Fact]
    public void DenetimKaydiYoksa_SorunIsaretiVeSurecZamanlariBos()
    {
        var (servis, _) = KurVeriyle();

        Assert.All(servis.ListAllocations(YoneticiId).Value, t =>
        {
            Assert.False(t.HasProblemReport);
            Assert.Null(t.AcceptedAt);
            Assert.Null(t.EndedAt);
        });
    }

    [Fact]
    public void SorunKaydiVeKabulZamani_DenetimKayitlarindanOkunur_YalnizcaIlgiliTahsiseYansir()
    {
        var (servis, harness) = KurVeriyle();
        var kabul = TestData.T0.AddHours(2);
        DenetimEkle(harness, (4, AuditActions.Accept, kabul), (4, AuditActions.ReportDeliveryProblem, TestData.T0.AddHours(5)));

        var tahsisler = servis.ListAllocations(YoneticiId).Value;

        var sorunlu = tahsisler.Single(t => t.Id == 4);
        Assert.True(sorunlu.HasProblemReport);
        Assert.Equal(kabul, sorunlu.AcceptedAt);
        Assert.Null(sorunlu.EndedAt);
        Assert.All(tahsisler.Where(t => t.Id != 4), t => Assert.False(t.HasProblemReport));
    }

    [Fact]
    public void SorunKaydi_YoneticininIcNotudur_TahsisiGorenDigerRollereIsaretlenmez()
    {
        var (servis, harness) = KurVeriyle();
        DenetimEkle(harness, (4, AuditActions.ReportDeliveryProblem, TestData.T0.AddHours(5)));

        var alici = servis.ListAllocations(DigerAliciId).Value.Single(t => t.Id == 4);
        var bagisci = servis.ListAllocations(BagisciId).Value.Single(t => t.Id == 4);

        Assert.False(alici.HasProblemReport);
        Assert.False(bagisci.HasProblemReport);
        Assert.True(servis.ListAllocations(YoneticiId).Value.Single(t => t.Id == 4).HasProblemReport);
    }

    [Theory]
    [InlineData(AllocationStatus.Rejected, AuditActions.Reject)]
    [InlineData(AllocationStatus.Cancelled, AuditActions.Cancel)]
    [InlineData(AllocationStatus.Expired, AuditActions.Expire)]
    [InlineData(AllocationStatus.DeliveryFailed, AuditActions.CloseFailedDelivery)]
    public void KapanisZamani_YalnizcaDurumunaUyanDenetimKaydindanOkunur(AllocationStatus durum, string eylem)
    {
        var harness = Duzen();
        var bagis = harness.SeedDonation(BagisciId, 1);
        var talep = harness.SeedNeed(AliciId, 100m);
        harness.SeedAllocation(durum, bagis.Items[0].Id, talep.Id, 2m);
        var kapanis = TestData.T0.AddHours(6);
        // Başka bir eylemin kaydı kapanış zamanı sayılmaz.
        DenetimEkle(harness, (1, AuditActions.Assign, TestData.T0.AddHours(1)), (1, eylem, kapanis));

        var tahsis = Assert.Single(Servis(harness).ListAllocations(YoneticiId).Value);

        Assert.Equal(durum, tahsis.Status);
        Assert.Equal(kapanis, tahsis.EndedAt);
    }

    [Fact]
    public void AktifTahsiste_KapanisEylemiKaydiOlsaBile_KapanisZamaniBosKalir()
    {
        var (servis, harness) = KurVeriyle();
        DenetimEkle(harness, (1, AuditActions.Cancel, TestData.T0.AddHours(3)));

        Assert.Null(servis.ListAllocations(YoneticiId).Value.Single(t => t.Id == 1).EndedAt);
    }

    private static void DenetimEkle(ServiceHarness harness, params (int TahsisId, string Eylem, DateTime Zaman)[] olaylar)
    {
        using var isBirimi = new InMemoryUnitOfWorkFactory(harness.Depo).Begin(UnitOfWorkMode.Write);
        foreach (var (tahsisId, eylem, zaman) in olaylar)
        {
            isBirimi.AuditEvents.Add(new AuditEvent(AuditEntityTypes.Allocation, tahsisId, eylem, YoneticiId, zaman, "Test kaydı"));
        }

        isBirimi.Commit();
    }

    [Fact]
    public void Kurucu_NullBagimlilik_Reddedilir()
    {
        var harness = Duzen();

        Assert.Throws<ArgumentNullException>(() => new AllocationQueryService(null!, harness.Saat));
        Assert.Throws<ArgumentNullException>(() => new AllocationQueryService(harness.Fabrika, null!));
    }

    private static ServiceHarness Duzen() => new(
        TestData.NewDonor(BagisciId),
        TestData.NewRecipient(AliciId),
        TestData.NewVolunteer(GonulluId),
        TestData.NewAdmin(YoneticiId),
        TestData.NewRecipient(DigerAliciId),
        TestData.NewDonor(DigerBagisciId),
        TestData.NewVolunteer(DigerGonulluId));

    private static AllocationQueryService Servis(ServiceHarness harness) => new(harness.Fabrika, harness.Saat);

    /// <summary>
    /// Tahsisler: 1 Proposed (bağışçı 1 → alıcı 2), 2 Assigned (gönüllü 3), 3 Accepted (bağışçı 7 → alıcı 2, açık görev),
    /// 4 PickedUp (bağışçı 1 → alıcı 6, gönüllü 8).
    /// </summary>
    private static (AllocationQueryService Servis, ServiceHarness Harness) KurVeriyle()
    {
        var harness = Duzen();
        var bagis = harness.SeedDonation(BagisciId, 1);
        var digerBagis = harness.SeedDonation(DigerBagisciId, 1);
        var talep = harness.SeedNeed(AliciId, 100m);
        var digerTalep = harness.SeedNeed(DigerAliciId, 100m);

        harness.SeedAllocation(AllocationStatus.Proposed, bagis.Items[0].Id, talep.Id, 2m);
        harness.SeedAllocation(AllocationStatus.Assigned, bagis.Items[0].Id, talep.Id, 2m);
        harness.SeedAllocation(AllocationStatus.Accepted, digerBagis.Items[0].Id, talep.Id, 2m);
        harness.SeedAllocation(AllocationStatus.PickedUp, bagis.Items[0].Id, digerTalep.Id, 2m);
        harness.SeedDelivery(2, stage: 1, volunteerId: GonulluId);
        harness.SeedDelivery(3, stage: 0);
        harness.SeedDelivery(4, stage: 2, volunteerId: DigerGonulluId);

        return (Servis(harness), harness);
    }
}
