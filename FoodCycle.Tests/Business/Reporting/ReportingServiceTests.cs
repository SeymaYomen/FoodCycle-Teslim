using FoodCycle.Business.Accounting;
using FoodCycle.Business.Common;
using FoodCycle.Business.Reporting;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Reporting;

/// <summary>
/// F3-9 (FR-26, AT-28, AT-39 (a), NFR-12, DD-39, DD-50): rapor kapsamı, DD-39 miktarları, salt okunurluk ve hata davranışı. Sahte depo kullanılır;
/// AT-28'in uçtan uca senaryosu gerçek SQLite üzerinde <c>SqliteReportingTests</c>'tedir.
/// </summary>
[Trait("Depo", "Sahte")]
public class ReportingServiceTests
{
    private const int BagisciId = 1;
    private const int AliciId = 2;
    private const int GonulluId = 3;
    private const int YoneticiId = 4;

    private static ServiceHarness Duzen(bool yoneticiAktif = true) => new(
        TestData.NewDonor(BagisciId),
        TestData.NewRecipient(AliciId),
        TestData.NewVolunteer(GonulluId),
        TestData.NewAdmin(YoneticiId, yoneticiAktif));

    private static ReportingService Servis(ServiceHarness harness) => new(harness.Fabrika, harness.Saat);

    private static DonationItem Kalem(string ad, decimal miktar, Unit birim) => new()
    {
        Category = FoodCategory.BakeryGoods,
        ProductName = ad,
        TotalQuantity = miktar,
        Unit = birim,
        ExpiryAt = TestData.T0.AddDays(2),
        DeliveryDeadline = TestData.T0.AddDays(1),
        StorageCondition = StorageCondition.Ambient,
        IsShelfStable = true
    };

    [Fact]
    public void KismiTeslim_BasarisizTeslim_VeOnayBekleyen_AyriGosterilir_DD39()
    {
        var harness = Duzen();
        var kalem = harness.SeedDonation(BagisciId, Kalem("Ekmek", 30m, Unit.Adet)).Items[0].Id;
        var talep = harness.SeedNeed(AliciId, 20m).Id;
        harness.SeedAllocation(AllocationStatus.Delivered, kalem, talep, 5m);             // 1
        harness.SeedAllocation(AllocationStatus.DeliveryFailed, kalem, talep, 4m);        // 2
        harness.SeedAllocation(AllocationStatus.AwaitingConfirmation, kalem, talep, 3m);  // 3
        harness.SeedAllocation(AllocationStatus.Accepted, kalem, talep, 2m);              // 4
        harness.SeedAllocation(AllocationStatus.AwaitingConfirmation, kalem, talep, 1m);  // 5
        harness.SeedDelivery(1, stage: 4, volunteerId: GonulluId);

        var rapor = Servis(harness).GetReport(YoneticiId).Value;

        var urun = Assert.Single(rapor.Products);
        Assert.Equal((30m, 6m, 5m, 4m, 15m), (urun.Donated, urun.ActiveReserved, urun.Delivered, urun.DeliveryFailed, urun.Available));
        var ihtiyac = Assert.Single(rapor.Needs);
        Assert.Equal((20m, 5m, 4m, 6m, 15m, 9m),
            (ihtiyac.Requested, ihtiyac.Delivered, ihtiyac.DeliveryFailed, ihtiyac.ActiveReserved, ihtiyac.Unmet, ihtiyac.OpenCapacity));
        Assert.Equal((2, 1), (rapor.AwaitingConfirmationCount, rapor.DeliveryFailedCount));
        var teslim = Assert.Single(rapor.ConfirmedDeliveries);
        Assert.Equal((1, 5m, GonulluId, "Gönüllü Ayşe"), (teslim.AllocationId, teslim.Quantity, teslim.VolunteerId, teslim.VolunteerName));
        Assert.Equal(
            [(AllocationStatus.Accepted, 1), (AllocationStatus.AwaitingConfirmation, 2), (AllocationStatus.Delivered, 1), (AllocationStatus.DeliveryFailed, 1)],
            rapor.AllocationsByStatus.Select(s => (s.Status, s.Count)));
    }

    [Fact]
    public void FarkliBirimlerToplanmaz_AyniUrunAdiNormalizeEdilerekBirlestirilir()
    {
        var harness = Duzen();
        harness.SeedDonation(BagisciId, Kalem("Ekmek", 10m, Unit.Adet), Kalem("  EKMEK ", 5m, Unit.Adet), Kalem("Ekmek", 2m, Unit.Kg));

        var rapor = Servis(harness).GetReport(YoneticiId).Value;

        Assert.Equal(
            [(Unit.Adet, 2, 15m), (Unit.Kg, 1, 2m)],
            rapor.Products.Select(p => (p.Unit, p.ItemCount, p.Donated)));
        Assert.All(rapor.Products, p => Assert.Equal("Ekmek", p.ProductName));
    }

    [Fact]
    public void KayitliMiktarDegismeziBozuksa_NegatifSayiGostermez_IstisnaFirlatir()
    {
        var harness = Duzen();
        var kalem = harness.SeedDonation(BagisciId, Kalem("Ekmek", 30m, Unit.Adet)).Items[0].Id;
        var talep = harness.SeedNeed(AliciId, 50m).Id;
        harness.SeedAllocation(AllocationStatus.Delivered, kalem, talep, 20m);
        harness.SeedAllocation(AllocationStatus.Delivered, kalem, talep, 20m);

        Assert.Throws<QuantityInvariantException>(() => Servis(harness).GetReport(YoneticiId));
    }

    [Fact]
    public void SuresiDolmusIslenmemis_Sayilir_DurumDegismez_HicbirSeyYazilmaz_AT25()
    {
        var harness = Duzen();
        var kalem = harness.SeedDonation(BagisciId, Kalem("Ekmek", 30m, Unit.Adet)).Items[0].Id;
        var talep = harness.SeedNeed(AliciId, 20m).Id;
        harness.SeedAllocation(AllocationStatus.Proposed, kalem, talep, 5m, TestData.T0.AddHours(1));

        var rapor = Servis(harness).GetReport(YoneticiId).Value;

        Assert.Equal(1, rapor.OverdueUnprocessedCount);
        Assert.Equal(AllocationStatus.Proposed, harness.Anlik().Allocations.Values.Single().Status);
        Assert.Empty(harness.Yazimlar);
        Assert.Equal(0, harness.Commits);
        var (mod, isBirimi) = Assert.Single(harness.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Read, mod);
        ServiceHarness.IsBirimiKapali(isBirimi);
        Assert.Empty(harness.Olaylar());
    }

    [Fact]
    public void BosVeriTabani_SifirVeBosListeler()
    {
        var harness = Duzen();

        var rapor = Servis(harness).GetReport(YoneticiId).Value;

        Assert.Equal(ReportScope.All, rapor.Scope);
        Assert.Equal(0, rapor.DonationCount);
        Assert.Empty(rapor.Products);
        Assert.Empty(rapor.Needs);
        Assert.Empty(rapor.AllocationsByStatus);
        Assert.Empty(rapor.ConfirmedDeliveries);
        Assert.Equal((0, 0, 0), (rapor.AwaitingConfirmationCount, rapor.DeliveryFailedCount, rapor.OverdueUnprocessedCount));
        Assert.Equal(ServiceHarness.Simdi, rapor.GeneratedAtUtc);
        Assert.Equal(4, rapor.UserCounts.Sum(u => u.Active));
    }

    [Theory]
    [InlineData(BagisciId, ReportScope.OwnDonations)]
    [InlineData(AliciId, ReportScope.OwnNeedRequests)]
    [InlineData(GonulluId, ReportScope.OwnDeliveries)]
    [InlineData(YoneticiId, ReportScope.All)]
    public void Kapsam_RoldenCikarilir_GonulluAdiYalnizcaYoneticiVeGonulluyeGosterilir(int aktorId, ReportScope beklenen)
    {
        var harness = Duzen();
        var kalem = harness.SeedDonation(BagisciId, Kalem("Ekmek", 30m, Unit.Adet)).Items[0].Id;
        var talep = harness.SeedNeed(AliciId, 20m).Id;
        harness.SeedAllocation(AllocationStatus.Delivered, kalem, talep, 5m);
        harness.SeedDelivery(1, stage: 4, volunteerId: GonulluId);

        var rapor = Servis(harness).GetReport(aktorId).Value;

        Assert.Equal(beklenen, rapor.Scope);
        var teslim = Assert.Single(rapor.ConfirmedDeliveries);
        Assert.Equal(aktorId is YoneticiId or GonulluId ? "Gönüllü Ayşe" : null, teslim.VolunteerName);
        Assert.Equal(aktorId == YoneticiId ? 4 : 0, rapor.UserCounts.Sum(u => u.Active + u.Inactive));
    }

    [Fact]
    public void BaskaKurumunKayitlari_RaporaGirmez()
    {
        var harness = new ServiceHarness(
            TestData.NewDonor(BagisciId), TestData.NewRecipient(AliciId), TestData.NewDonor(11), TestData.NewRecipient(12));
        harness.SeedDonation(BagisciId, Kalem("Ekmek", 30m, Unit.Adet));
        harness.SeedDonation(11, Kalem("Simit", 7m, Unit.Adet));
        harness.SeedNeed(AliciId, 20m);
        harness.SeedNeed(12, 9m);

        var bagisci = Servis(harness).GetReport(BagisciId).Value;
        var alici = Servis(harness).GetReport(12).Value;

        Assert.Equal("Ekmek", Assert.Single(bagisci.Products).ProductName);
        Assert.Equal(9m, Assert.Single(alici.Needs).Requested);
    }

    [Fact]
    public void PasifYonetici_InactiveUser_BulunmayanAktor_PermissionDenied()
    {
        var harness = Duzen(yoneticiAktif: false);
        var servis = Servis(harness);

        Assert.Equal(BusinessErrorCode.InactiveUser, servis.GetReport(YoneticiId).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, servis.GetReport(99).Error!.Code);
        Assert.Empty(harness.Yazimlar);
    }

    public static TheoryData<DateTime?, DateTime?, string> GecersizAraliklar() => new()
    {
        { new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Local), null, "from" },
        { null, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Unspecified), "to" },
        { TestData.T0, TestData.T0, "to" },
        { TestData.T0, TestData.T0.AddTicks(-1), "to" }
    };

    [Theory]
    [MemberData(nameof(GecersizAraliklar))]
    public void GecersizTarihAraligi_Validation_VeriTabaninaGidilmez(DateTime? baslangic, DateTime? bitis, string alan)
    {
        var harness = Duzen();

        var sonuc = Servis(harness).GetReport(YoneticiId, new ReportPeriod(baslangic, bitis));

        Assert.Equal(BusinessErrorCode.Validation, sonuc.Error!.Code);
        Assert.Equal(alan, Assert.Single(sonuc.Error.FieldErrors).Field);
        Assert.Empty(harness.Fabrika.Acilanlar);
    }

    [Fact]
    public void TarihAraligi_YariAcik_BaslangicDahil_BitisHaric()
    {
        var harness = Duzen();
        harness.SeedDonation(BagisciId, Kalem("Ekmek", 30m, Unit.Adet)); // CreatedAt = T0
        var servis = Servis(harness);

        Assert.Equal(1, servis.GetReport(YoneticiId, new ReportPeriod(TestData.T0, TestData.T0.AddTicks(1))).Value.DonationCount);
        Assert.Equal(0, servis.GetReport(YoneticiId, new ReportPeriod(TestData.T0.AddTicks(1), null)).Value.DonationCount);
        Assert.Equal(0, servis.GetReport(YoneticiId, new ReportPeriod(null, TestData.T0)).Value.DonationCount);
    }

    [Fact]
    public void DepoMesgul_StoreBusy()
    {
        var harness = Duzen();
        harness.Fabrika.BeginHatasi = new StoreBusyException("database is locked");

        var sonuc = Servis(harness).GetReport(YoneticiId);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain("locked", sonuc.Error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BeklenmeyenTeknikHata_Gizlenmez()
    {
        var harness = Duzen();
        harness.Fabrika.BeginHatasi = new InvalidOperationException("teknik");

        Assert.Throws<InvalidOperationException>(() => Servis(harness).GetReport(YoneticiId));
    }

    [Fact]
    public void RaporModelleri_AdresVeEpostaAlaniIcermez()
    {
        var tipler = typeof(ReportingService).Assembly.GetTypes().Where(t => t.Namespace == typeof(ReportingService).Namespace);

        foreach (var ozellik in tipler.SelectMany(t => t.GetProperties()))
        {
            Assert.DoesNotContain("Address", ozellik.Name, StringComparison.Ordinal);
            Assert.DoesNotContain("Email", ozellik.Name, StringComparison.Ordinal);
            Assert.DoesNotContain("Password", ozellik.Name, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Yapici_NullBagimlilik_Reddedilir()
    {
        var harness = Duzen();

        Assert.Throws<ArgumentNullException>(() => new ReportingService(null!, harness.Saat));
        Assert.Throws<ArgumentNullException>(() => new ReportingService(harness.Fabrika, null!));
    }
}
