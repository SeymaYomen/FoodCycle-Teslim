using System.Reflection;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Fulfillment;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using static FoodCycle.Tests.Business.Fulfillment.FulfillmentFixture;

namespace FoodCycle.Tests.Business.Fulfillment;

/// <summary>
/// FR-19…FR-22, BR-03, BR-12, BR-13, BR-15, BR-16, DD-13, DD-14, DD-15, DD-24, DD-37, DD-40, DD-43, DD-45 (P-8), R-11: görev üstlenme, teslim alma,
/// bırakma ve alıcı doğrulaması. Geri alma ve eş zamanlılık testleri sahte deponun iş birimi davranışını kullanır; gerçek SQLite transaction
/// ve eşzamanlılık güvencesinin kanıtı değildir (Faz 4).
/// </summary>
[Trait("Depo", "Sahte")]
public class DeliveryServiceTests
{
    public static TheoryData<UserRole> GonulluOlmayanRoller() => Rollerden(r => r != UserRole.Volunteer);

    public static TheoryData<UserRole> AliciOlmayanRoller() => Rollerden(r => r != UserRole.Recipient);

    public static TheoryData<AllocationStatus> AcceptedOlmayanDurumlar() => Durumlar(Disinda(AllocationStatus.Accepted));

    public static TheoryData<AllocationStatus> AssignedOlmayanDurumlar() => Durumlar(Disinda(AllocationStatus.Assigned));

    public static TheoryData<AllocationStatus> PickedUpOlmayanDurumlar() => Durumlar(Disinda(AllocationStatus.PickedUp));

    public static TheoryData<AllocationStatus> AwaitingOlmayanDurumlar() => Durumlar(Disinda(AllocationStatus.AwaitingConfirmation));

    // ====================== Görev üstlenme (FR-19) ======================

    [Fact]
    public void Ustlenme_Basarili_TahsisAssignedOlur_GonulluVeAtamaZamaniYazilir_TekOlay()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);

        var sonuc = f.Teslimat.ClaimTask(GonulluId, id);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(AllocationStatus.Assigned, f.Durum(id));
        var teslimat = Assert.Single(f.Duzen.Anlik().Deliveries.Values);
        Assert.Equal((GonulluId, Simdi), (teslimat.VolunteerId, teslimat.AssignedAt));
        Assert.Null(teslimat.PickedUpAt);
        var olay = Assert.Single(f.Duzen.Olaylar());
        Assert.Equal((AuditEntityTypes.Allocation, id, AuditActions.Assign, GonulluId, Simdi), (olay.EntityType, olay.EntityId, olay.Action, olay.ActorId, olay.Timestamp));
        Assert.Equal($"Gönüllü görevi üstlendi (tahsis: {id}, kalem: 1, talep: 1, teslimat: 1).", olay.Description);
        Assert.Equal(["Allocations.TryUpdate", "Deliveries.Update", "AuditEvents.Add", "Commit"], f.Duzen.Yazimlar);
        Assert.Equal([UnitOfWorkMode.Read, UnitOfWorkMode.Write, UnitOfWorkMode.Write], f.Duzen.Fabrika.Acilanlar.Select(a => a.Mod));
        Assert.All(f.Duzen.Fabrika.Acilanlar, a => ServiceHarness.IsBirimiKapali(a.IsBirimi));
    }

    [Theory]
    [MemberData(nameof(GonulluOlmayanRoller))]
    public void Ustlenme_GonulluOlmayanAktif_PermissionDenied(UserRole rol)
    {
        var f = new FulfillmentFixture(TestData.NewUser(rol, 20, isActive: true));
        var id = f.Tahsisle(AllocationStatus.Accepted);

        Reddedildi(f, f.Teslimat.ClaimTask(20, id).Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Ustlenme_PasifBulunamayanAktorVeTahsis_Reddedilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);

        Reddedildi(f, f.Teslimat.ClaimTask(PasifGonulluId, id).Error, BusinessErrorCode.InactiveUser);
        Reddedildi(f, f.Teslimat.ClaimTask(99, id).Error, BusinessErrorCode.PermissionDenied);
        Reddedildi(f, f.Teslimat.ClaimTask(GonulluId, 99).Error, BusinessErrorCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(AcceptedOlmayanDurumlar))]
    public void Ustlenme_AcceptedOlmayanDurum_Reddedilir_AtamaYapilmaz(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum, gonulluId: DigerGonulluId);
        var once = f.Duzen.Anlik();

        var sonuc = f.Teslimat.ClaimTask(GonulluId, id);

        Reddedildi(f, sonuc.Error, durum == AllocationStatus.Expired ? BusinessErrorCode.Expired : BusinessErrorCode.InvalidState);
        Assert.Equal(once.Deliveries.OrderBy(k => k.Key), f.Duzen.Anlik().Deliveries.OrderBy(k => k.Key));
    }

    [Fact]
    public void Ustlenme_IkinciGonullu_InvalidState_IlkAtamaKorunur_TekOlay()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);
        Assert.True(f.Teslimat.ClaimTask(GonulluId, id).IsSuccess);

        var ikinci = f.Teslimat.ClaimTask(DigerGonulluId, id);

        Assert.Equal(BusinessErrorCode.InvalidState, ikinci.Error!.Code);
        Assert.Equal(GonulluId, f.Duzen.Anlik().Deliveries.Single().Value.VolunteerId);
        Assert.Single(f.Duzen.Olaylar());
    }

    [Fact]
    public void Ustlenme_AcceptedAmaTeslimatKaydiYokVeyaZatenAtanmis_UyumsuzKayit_InvalidState_Onarilmaz()
    {
        var yok = new FulfillmentFixture();
        var yokId = yok.Tahsisle(AllocationStatus.Accepted, teslimatsiz: true);
        Reddedildi(yok, yok.Teslimat.ClaimTask(GonulluId, yokId).Error, BusinessErrorCode.InvalidState);
        Assert.Empty(yok.Duzen.Anlik().Deliveries);

        var atanmis = new FulfillmentFixture();
        var atanmisId = atanmis.Tahsisle(AllocationStatus.Accepted, teslimatsiz: true);
        atanmis.TeslimatKaydi(atanmisId, DigerGonulluId, atama: TestData.T0.AddHours(1));
        Reddedildi(atanmis, atanmis.Teslimat.ClaimTask(GonulluId, atanmisId).Error, BusinessErrorCode.InvalidState);
        Assert.Equal(DigerGonulluId, atanmis.Duzen.Anlik().Deliveries.Single().Value.VolunteerId);
    }

    [Fact]
    public void Ustlenme_BaskaTahsislerinTeslimatlarinaDokunmaz()
    {
        var f = new FulfillmentFixture();
        var a = f.Tahsisle(AllocationStatus.Accepted, miktar: 5m);
        var b = f.Tahsisle(AllocationStatus.Accepted, miktar: 5m);

        f.Teslimat.ClaimTask(GonulluId, a);

        var teslimatlar = f.Duzen.Anlik().Deliveries.Values.OrderBy(d => d.AllocationId).ToList();
        Assert.Equal(GonulluId, teslimatlar[0].VolunteerId);
        Assert.Null(teslimatlar[1].VolunteerId);
        Assert.Equal(AllocationStatus.Accepted, f.Durum(b));
    }

    // ---- Üstlenme: süre aşımı (DD-24, DD-40) ----

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public void Ustlenme_ReservedUntilSiniri_BirTickOncesiUstlenilir_TamAndaExpiredOlurVeReddedilir(long tickFarki, bool ustlenilir)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted, reservedUntilUtc: Simdi.AddTicks(tickFarki));

        var sonuc = f.Teslimat.ClaimTask(GonulluId, id);

        Assert.Equal(ustlenilir, sonuc.IsSuccess);
        if (ustlenilir)
        {
            Assert.Equal(AllocationStatus.Assigned, f.Durum(id));
            return;
        }

        Assert.Equal(BusinessErrorCode.Expired, sonuc.Error!.Code);
        Assert.Equal(AllocationStatus.Expired, f.Durum(id));
        Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.VolunteerId);
        Assert.Equal([AuditActions.Expire], f.Duzen.Olaylar().Select(o => o.Action));
    }

    [Fact]
    public void Ustlenme_YetkisizKullanici_SuresiDolmusTahsisinSureAsimiIsleminiTetikleyemez()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted, reservedUntilUtc: Simdi.AddHours(-1));

        Reddedildi(f, f.Teslimat.ClaimTask(AsevId, id).Error, BusinessErrorCode.PermissionDenied);

        Assert.Equal(AllocationStatus.Accepted, f.Durum(id));
        Assert.All(f.Duzen.Fabrika.Acilanlar, a => Assert.Equal(UnitOfWorkMode.Read, a.Mod));
    }

    [Fact]
    public void Ustlenme_TekNowUtc_SureAsimiVeAtamaAyniDegeriKullanir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);
        f.Duzen.Saat.AutoAdvanceAmount = TimeSpan.FromMinutes(7);

        f.Teslimat.ClaimTask(GonulluId, id);

        Assert.Equal(1, f.Duzen.Saat.GetUtcNowCallCount);
        Assert.Equal(Simdi, f.Duzen.Anlik().Deliveries.Single().Value.AssignedAt);
        Assert.All(f.Duzen.Olaylar(), o => Assert.Equal(Simdi, o.Timestamp));
    }

    [Fact]
    public void Ustlenme_SureAsimiBasarisizOlursa_AtamaYapilmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted, reservedUntilUtc: Simdi.AddHours(-1));

        f.Duzen.HataNoktasi = ("Allocations.TryUpdate", new IOException("disk"));
        Assert.Throws<IOException>(() => f.Teslimat.ClaimTask(GonulluId, id));
        f.Duzen.HataNoktasi = ("Allocations.TryUpdate", new StoreBusyException("teknik-ayrinti"));
        var busy = f.Teslimat.ClaimTask(GonulluId, id);

        Assert.Equal(BusinessErrorCode.StoreBusy, busy.Error!.Code);
        Assert.Equal(AllocationStatus.Accepted, f.Durum(id));
        Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.VolunteerId);
    }

    // ---- Üstlenme: atomiklik ----

    [Fact]
    public void Ustlenme_DurumKosulluGuncellemeReddedilirse_Conflict_TeslimatGuncellenmezOlayYazilmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);
        f.Kur(new LostUpdateFactory(f.Duzen.Fabrika, id));

        var sonuc = f.Teslimat.ClaimTask(GonulluId, id);

        Assert.Equal(BusinessErrorCode.Conflict, sonuc.Error!.Code);
        Assert.Equal(AllocationStatus.Accepted, f.Durum(id));
        Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.VolunteerId);
        Assert.Empty(f.Duzen.Olaylar());
        Assert.Equal(0, f.Duzen.Commits);
    }

    [Theory]
    [InlineData("Allocations.TryUpdate")]
    [InlineData("Deliveries.Update")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void Ustlenme_YazmaHatasi_HicbirSeyKaliciOlmaz_StoreBusySonucaCevrilir_TekrarDenemeBasarili(string nokta)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);
        var once = f.Duzen.Anlik();

        f.Duzen.HataNoktasi = (nokta, new IOException("disk hatası"));
        Assert.Throws<IOException>(() => f.Teslimat.ClaimTask(GonulluId, id));
        f.Duzen.HataNoktasi = (nokta, new StoreBusyException("teknik-ayrinti"));
        var busy = f.Teslimat.ClaimTask(GonulluId, id);

        Assert.Equal(BusinessErrorCode.StoreBusy, busy.Error!.Code);
        Assert.DoesNotContain("teknik-ayrinti", busy.Error.Message);
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), f.Duzen.Anlik().Allocations.OrderBy(k => k.Key));
        Assert.Equal(once.Deliveries.OrderBy(k => k.Key), f.Duzen.Anlik().Deliveries.OrderBy(k => k.Key));
        Assert.Empty(f.Duzen.Olaylar());

        f.Duzen.HataNoktasi = null;
        Assert.True(f.Teslimat.ClaimTask(GonulluId, id).IsSuccess);
    }

    // ====================== Teslim alma (FR-20) + R-11 ======================

    [Fact]
    public void TeslimAlma_Basarili_TahsisPickedUpOlur_ZamanYazilir_TekOlay()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned);

        var sonuc = f.Teslimat.ReportPickedUp(GonulluId, id);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(AllocationStatus.PickedUp, f.Durum(id));
        var teslimat = f.Duzen.Anlik().Deliveries.Single().Value;
        Assert.Equal(Simdi, teslimat.PickedUpAt);
        Assert.Equal(GonulluId, teslimat.VolunteerId);
        var olay = Assert.Single(f.Duzen.Olaylar());
        Assert.Equal((AuditEntityTypes.Allocation, id, AuditActions.PickUp, GonulluId, Simdi), (olay.EntityType, olay.EntityId, olay.Action, olay.ActorId, olay.Timestamp));
        Assert.Equal($"Teslim alma kaydedildi (tahsis: {id}, kalem: 1, talep: 1, teslimat: 1).", olay.Description);
        Assert.Equal(["Allocations.TryUpdate", "Deliveries.Update", "AuditEvents.Add", "Commit"], f.Duzen.Yazimlar);
    }

    [Theory]
    [MemberData(nameof(GonulluOlmayanRoller))]
    public void TeslimAlma_GonulluOlmayanAktif_PermissionDenied(UserRole rol)
    {
        var f = new FulfillmentFixture(TestData.NewUser(rol, 20, isActive: true));
        var id = f.Tahsisle(AllocationStatus.Assigned);

        Reddedildi(f, f.Teslimat.ReportPickedUp(20, id).Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void TeslimAlma_BaskaGonullununTeslimati_NotOwner_AtanmamisGonulluDeNotOwner_VeriDegismez()
    {
        var f = new FulfillmentFixture();
        var atanmis = f.Tahsisle(AllocationStatus.Assigned, gonulluId: GonulluId);
        var acik = f.Tahsisle(AllocationStatus.Accepted, miktar: 5m);
        var once = f.Duzen.Anlik();

        Reddedildi(f, f.Teslimat.ReportPickedUp(DigerGonulluId, atanmis).Error, BusinessErrorCode.NotOwner);
        Reddedildi(f, f.Teslimat.ReportPickedUp(GonulluId, acik).Error, BusinessErrorCode.NotOwner);
        Reddedildi(f, f.Teslimat.ReportPickedUp(GonulluId, 99).Error, BusinessErrorCode.NotFound);
        Assert.Equal(once.Deliveries.OrderBy(k => k.Key), f.Duzen.Anlik().Deliveries.OrderBy(k => k.Key));
    }

    [Fact]
    public void TeslimAlma_PasifGonullu_InactiveUser_BulunamayanAktorPermissionDenied()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned, gonulluId: PasifGonulluId);

        Reddedildi(f, f.Teslimat.ReportPickedUp(PasifGonulluId, id).Error, BusinessErrorCode.InactiveUser);
        Reddedildi(f, f.Teslimat.ReportPickedUp(99, id).Error, BusinessErrorCode.PermissionDenied);
    }

    [Theory]
    [MemberData(nameof(AssignedOlmayanDurumlar))]
    public void TeslimAlma_AssignedOlmayanDurum_Reddedilir_AtanmadanTeslimAlmaYapilamaz(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum, teslimatsiz: true);
        if (durum is AllocationStatus.Accepted or AllocationStatus.PickedUp or AllocationStatus.AwaitingConfirmation or AllocationStatus.Delivered or AllocationStatus.DeliveryFailed)
        {
            f.Duzen.SeedDelivery(id, stage: durum == AllocationStatus.Accepted ? 0 : 3, volunteerId: GonulluId);
        }
        else
        {
            f.Duzen.SeedDelivery(id, stage: 1, volunteerId: GonulluId);
        }

        var sonuc = f.Teslimat.ReportPickedUp(GonulluId, id);

        var beklenen = durum switch
        {
            AllocationStatus.Expired => BusinessErrorCode.Expired,
            AllocationStatus.Accepted => BusinessErrorCode.NotOwner,   // gönüllü atanmamış: sahiplik denetimi önce çalışır
            _ => BusinessErrorCode.InvalidState
        };
        Reddedildi(f, sonuc.Error, beklenen);
    }

    [Fact]
    public void TeslimAlma_TahsisAssignedAmaTeslimatKaydiUyumsuz_AtamaZamaniYokVeyaZatenAlinmis_InvalidState_Onarilmaz()
    {
        var atamasiz = new FulfillmentFixture();
        var a = atamasiz.Tahsisle(AllocationStatus.Assigned, teslimatsiz: true);
        atamasiz.Duzen.SeedDelivery(new Delivery(a));   // gönüllü yok: sahiplik NotOwner
        Reddedildi(atamasiz, atamasiz.Teslimat.ReportPickedUp(GonulluId, a).Error, BusinessErrorCode.NotOwner);

        var alinmis = new FulfillmentFixture();
        var b = alinmis.Tahsisle(AllocationStatus.Assigned, teslimatsiz: true);
        alinmis.TeslimatKaydi(b, GonulluId, atama: TestData.T0.AddHours(1), teslimAlma: TestData.T0.AddHours(2));
        Reddedildi(alinmis, alinmis.Teslimat.ReportPickedUp(GonulluId, b).Error, BusinessErrorCode.InvalidState);
        Assert.Equal(TestData.T0.AddHours(2), alinmis.Duzen.Anlik().Deliveries.Single().Value.PickedUpAt);
    }

    [Fact]
    public void TeslimAlma_IkinciKez_InvalidState_TerminalDurumBozulmaz_CiftOlayYok()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned);
        Assert.True(f.Teslimat.ReportPickedUp(GonulluId, id).IsSuccess);

        var ikinci = f.Teslimat.ReportPickedUp(GonulluId, id);

        Assert.Equal(BusinessErrorCode.InvalidState, ikinci.Error!.Code);
        Assert.Single(f.Duzen.Olaylar());
    }

    // ---- P-8 kronoloji (DD-45) ----

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void P8_TeslimAlma_AtamaZamaniSiniri_EsitlikKabul_BirTickIleriReddedilir(long atamaFarki, bool kabul)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned, teslimatsiz: true);
        f.TeslimatKaydi(id, GonulluId, atama: Simdi.AddTicks(atamaFarki));

        var sonuc = f.Teslimat.ReportPickedUp(GonulluId, id);

        Assert.Equal(kabul, sonuc.IsSuccess);
        if (!kabul)
        {
            Reddedildi(f, sonuc.Error, BusinessErrorCode.InvalidState);
            Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.PickedUpAt);
            Assert.Equal(AllocationStatus.Assigned, f.Durum(id));
        }
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void P8_Birakma_TeslimAlmaZamaniSiniri_EsitlikKabul_BirTickIleriReddedilir(long farki, bool kabul)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp, teslimatsiz: true);
        f.TeslimatKaydi(id, GonulluId, atama: TestData.T0.AddHours(1), teslimAlma: Simdi.AddTicks(farki));

        var sonuc = f.Teslimat.ReportDroppedOff(GonulluId, id);

        Assert.Equal(kabul, sonuc.IsSuccess);
        if (!kabul)
        {
            Reddedildi(f, sonuc.Error, BusinessErrorCode.InvalidState);
            Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.DropOffAt);
        }
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void P8_Onay_BirakmaZamaniSiniri_EsitlikKabul_BirTickIleriReddedilir(long farki, bool kabul)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation, teslimatsiz: true);
        f.TeslimatKaydi(id, GonulluId, TestData.T0.AddHours(1), TestData.T0.AddHours(2), Simdi.AddTicks(farki));

        var sonuc = f.Teslimat.ConfirmDelivery(AsevId, id);

        Assert.Equal(kabul, sonuc.IsSuccess);
        if (!kabul)
        {
            Reddedildi(f, sonuc.Error, BusinessErrorCode.InvalidState);
            Assert.Equal(AllocationStatus.AwaitingConfirmation, f.Durum(id));
            Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.ConfirmedAt);
        }
    }

    [Fact]
    public void P8_SaatGeriGidince_YeniOlayOncekindenErkenYazilmaz_ZamanSirasiHerAdimdaKorunur()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);
        Assert.True(f.Teslimat.ClaimTask(GonulluId, id).IsSuccess);

        f.Duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddMinutes(-30)));
        var geri = f.Teslimat.ReportPickedUp(GonulluId, id);
        f.Duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi));
        var esit = f.Teslimat.ReportPickedUp(GonulluId, id);

        Assert.Equal(BusinessErrorCode.InvalidState, geri.Error!.Code);
        Assert.True(esit.IsSuccess);
        var teslimat = f.Duzen.Anlik().Deliveries.Single().Value;
        Assert.True(teslimat.AssignedAt <= teslimat.PickedUpAt);
        Assert.Equal(2, f.Duzen.Olaylar().Count);
    }

    // ---- R-11 karakterizasyonu (DD-40, DD-42) ----

    [Fact]
    public void R11_SureDolmadanBirTickOncesiGecerliTeslimAlma_PickedUpOlur_ArtikExpiredOlmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned, reservedUntilUtc: Simdi.AddTicks(1));

        Assert.True(f.Teslimat.ReportPickedUp(GonulluId, id).IsSuccess);

        Assert.Equal(AllocationStatus.PickedUp, f.Durum(id));
        f.Duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddDays(10)));
        Assert.Empty(f.Sure.ExpireOverdueAllocations(YoneticiId, Simdi.AddDays(10)).Value.Expired);   // PickedUp sonrası süre aşımı yok
        Assert.Equal(AllocationStatus.PickedUp, f.Durum(id));
    }

    [Fact]
    public void R11_SureDoldugundaTeslimAlmaGirisimi_TahsisExpiredOlur_PickedUpYazilmaz_OlayAciklamasiGonulluAtandigiBelirtir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned, reservedUntilUtc: Simdi);

        var sonuc = f.Teslimat.ReportPickedUp(GonulluId, id);

        Assert.Equal(BusinessErrorCode.Expired, sonuc.Error!.Code);
        Assert.Equal(AllocationStatus.Expired, f.Durum(id));
        Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.PickedUpAt);
        var olay = Assert.Single(f.Duzen.Olaylar());
        Assert.Equal(AuditActions.Expire, olay.Action);
        Assert.EndsWith("Gönüllü atanmıştı; teslim alma kaydı yoktu.", olay.Description);
    }

    [Fact]
    public void R11_ExpiredSonrasiTeslimAlmaGirisimi_Reddedilir_KayitDegismez()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned, reservedUntilUtc: Simdi.AddHours(-1));
        f.Teslimat.ReportPickedUp(GonulluId, id);
        var once = f.Duzen.Anlik();
        f.Duzen.SayaclariSifirla();

        var tekrar = f.Teslimat.ReportPickedUp(GonulluId, id);

        Assert.Equal(BusinessErrorCode.Expired, tekrar.Error!.Code);
        Assert.Empty(f.Duzen.Yazimlar);
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), f.Duzen.Anlik().Allocations.OrderBy(k => k.Key));
        Assert.Equal(once.Deliveries.OrderBy(k => k.Key), f.Duzen.Anlik().Deliveries.OrderBy(k => k.Key));
    }

    [Fact]
    public void R11_BaskaIslemTahsisiExpiredYaptiysa_AsilIsBirimiGuncelDurumuGorurTeslimAlmaYazilmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned);
        f.Kur(new BeforeOpenFactory(f.Duzen.Fabrika, openIndex: 3, () =>
        {
            using var uow = f.Duzen.IcFabrika.Begin(UnitOfWorkMode.Write);
            var tahsis = uow.Allocations.GetById(id)!;
            tahsis.Expire();
            Assert.True(uow.Allocations.TryUpdate(tahsis, AllocationStatus.Assigned));
            uow.Commit();
        }));

        var sonuc = f.Teslimat.ReportPickedUp(GonulluId, id);

        Assert.Equal(BusinessErrorCode.Expired, sonuc.Error!.Code);
        Assert.Equal(AllocationStatus.Expired, f.Durum(id));
        Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.PickedUpAt);
        Assert.Empty(f.Duzen.Olaylar());
    }

    [Fact]
    public void R11_KosulluGuncellemeReddedilirse_TeslimAlmaBasariOlarakRaporlanmaz_KayitDegismez()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned);
        f.Kur(new LostUpdateFactory(f.Duzen.Fabrika, id));

        var sonuc = f.Teslimat.ReportPickedUp(GonulluId, id);

        Assert.Equal(BusinessErrorCode.Conflict, sonuc.Error!.Code);
        Assert.Equal(AllocationStatus.Assigned, f.Durum(id));
        Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.PickedUpAt);
        Assert.Empty(f.Duzen.Olaylar());
    }

    [Fact]
    public void R11_FizikselAlimKaydedilmedenSureDolarsa_Expired_MiktarStogaDoner_BilinenIlkSurumSinirlamasi()
    {
        // Gönüllü gıdayı fiziksel olarak almıştır ama PickedUp kaydı girilmemiştir: sistem bunu bilemez (R-11).
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned, reservedUntilUtc: Simdi.AddHours(2));
        Assert.Equal(10m, f.Bagis.GetDonation(FirinId, 1).Value.Items[0].AvailableQuantity);

        f.Duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddHours(3)));
        var gecKayit = f.Teslimat.ReportPickedUp(GonulluId, id);

        Assert.Equal(BusinessErrorCode.Expired, gecKayit.Error!.Code);
        Assert.Equal(AllocationStatus.Expired, f.Durum(id));
        Assert.Equal(30m, f.Bagis.GetDonation(FirinId, 1).Value.Items[0].AvailableQuantity);   // fiziksel gıda başka talebe önerilebilir hâle geldi
        Assert.DoesNotContain(f.Duzen.Anlik().Allocations.Values, a => a.Status == AllocationStatus.DeliveryFailed);
    }

    [Fact]
    public void TeslimAlma_YazmaHatasi_HicbirSeyKaliciOlmaz_StoreBusySonucaCevrilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned);
        var once = f.Duzen.Anlik();

        foreach (var nokta in new[] { "Allocations.TryUpdate", "Deliveries.Update", "AuditEvents.Add", "Commit" })
        {
            f.Duzen.HataNoktasi = (nokta, new IOException("disk"));
            Assert.Throws<IOException>(() => f.Teslimat.ReportPickedUp(GonulluId, id));
            f.Duzen.HataNoktasi = (nokta, new StoreBusyException("teknik"));
            Assert.Equal(BusinessErrorCode.StoreBusy, f.Teslimat.ReportPickedUp(GonulluId, id).Error!.Code);
        }

        Assert.Equal(once.Allocations.OrderBy(k => k.Key), f.Duzen.Anlik().Allocations.OrderBy(k => k.Key));
        Assert.Equal(once.Deliveries.OrderBy(k => k.Key), f.Duzen.Anlik().Deliveries.OrderBy(k => k.Key));
        Assert.Empty(f.Duzen.Olaylar());
    }

    // ====================== Bırakma (FR-21) ======================

    [Fact]
    public void Birakma_Basarili_TahsisAwaitingConfirmationOlur_ZamanYazilir_SureAsimiAdimiYok()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp, reservedUntilUtc: Simdi.AddDays(-5));

        var sonuc = f.Teslimat.ReportDroppedOff(GonulluId, id);

        Assert.True(sonuc.IsSuccess);                                     // PickedUp sonrası süre aşımı yoktur (DD-40)
        Assert.Equal(AllocationStatus.AwaitingConfirmation, f.Durum(id));
        Assert.Equal(Simdi, f.Duzen.Anlik().Deliveries.Single().Value.DropOffAt);
        var olay = Assert.Single(f.Duzen.Olaylar());
        Assert.Equal((AuditEntityTypes.Allocation, id, AuditActions.DropOff, GonulluId, Simdi), (olay.EntityType, olay.EntityId, olay.Action, olay.ActorId, olay.Timestamp));
        Assert.Equal($"Teslim etme kaydedildi (tahsis: {id}, kalem: 1, talep: 1, teslimat: 1).", olay.Description);
        var (mod, uow) = Assert.Single(f.Duzen.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Write, mod);
        ServiceHarness.IsBirimiKapali(uow);
    }

    [Theory]
    [MemberData(nameof(GonulluOlmayanRoller))]
    public void Birakma_GonulluOlmayanAktif_PermissionDenied(UserRole rol)
    {
        var f = new FulfillmentFixture(TestData.NewUser(rol, 20, isActive: true));
        var id = f.Tahsisle(AllocationStatus.PickedUp);

        Reddedildi(f, f.Teslimat.ReportDroppedOff(20, id).Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Birakma_BaskaGonulluPasifVeBulunamayan_Reddedilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp, gonulluId: GonulluId);

        Reddedildi(f, f.Teslimat.ReportDroppedOff(DigerGonulluId, id).Error, BusinessErrorCode.NotOwner);
        Reddedildi(f, f.Teslimat.ReportDroppedOff(PasifGonulluId, id).Error, BusinessErrorCode.InactiveUser);
        Reddedildi(f, f.Teslimat.ReportDroppedOff(99, id).Error, BusinessErrorCode.PermissionDenied);
        Reddedildi(f, f.Teslimat.ReportDroppedOff(GonulluId, 99).Error, BusinessErrorCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(PickedUpOlmayanDurumlar))]
    public void Birakma_PickedUpOlmayanDurum_Reddedilir_TeslimAlmadanBirakmaYapilamaz(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum, teslimatsiz: true);
        f.Duzen.SeedDelivery(id, stage: durum == AllocationStatus.Accepted ? 1 : 3, volunteerId: GonulluId);   // Accepted: atanmış ama uyumsuz kayıt

        var sonuc = f.Teslimat.ReportDroppedOff(GonulluId, id);

        Reddedildi(f, sonuc.Error, durum == AllocationStatus.Expired ? BusinessErrorCode.Expired : BusinessErrorCode.InvalidState);
    }

    [Fact]
    public void Birakma_PickedUpAmaTeslimAlmaKaydiYokVeyaZatenBirakilmis_UyumsuzKayit_InvalidState()
    {
        var yok = new FulfillmentFixture();
        var a = yok.Tahsisle(AllocationStatus.PickedUp, teslimatsiz: true);
        yok.TeslimatKaydi(a, GonulluId, atama: TestData.T0.AddHours(1));
        Reddedildi(yok, yok.Teslimat.ReportDroppedOff(GonulluId, a).Error, BusinessErrorCode.InvalidState);

        var birakilmis = new FulfillmentFixture();
        var b = birakilmis.Tahsisle(AllocationStatus.PickedUp, teslimatsiz: true);
        birakilmis.TeslimatKaydi(b, GonulluId, TestData.T0.AddHours(1), TestData.T0.AddHours(2), TestData.T0.AddHours(3));
        Reddedildi(birakilmis, birakilmis.Teslimat.ReportDroppedOff(GonulluId, b).Error, BusinessErrorCode.InvalidState);
    }

    [Fact]
    public void Birakma_IkinciKez_InvalidState_CiftOlayYok()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);
        Assert.True(f.Teslimat.ReportDroppedOff(GonulluId, id).IsSuccess);

        Assert.Equal(BusinessErrorCode.InvalidState, f.Teslimat.ReportDroppedOff(GonulluId, id).Error!.Code);
        Assert.Single(f.Duzen.Olaylar());
    }

    [Fact]
    public void Birakma_KosulluGuncelleme_YazmaHatasiVeStoreBusy_HicbirSeyKaliciOlmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);
        var once = f.Duzen.Anlik();

        f.Kur(new LostUpdateFactory(f.Duzen.Fabrika, id));
        Assert.Equal(BusinessErrorCode.Conflict, f.Teslimat.ReportDroppedOff(GonulluId, id).Error!.Code);
        f.Kur(f.Duzen.Fabrika);

        foreach (var nokta in new[] { "Allocations.TryUpdate", "Deliveries.Update", "AuditEvents.Add", "Commit" })
        {
            f.Duzen.HataNoktasi = (nokta, new IOException("disk"));
            Assert.Throws<IOException>(() => f.Teslimat.ReportDroppedOff(GonulluId, id));
            f.Duzen.HataNoktasi = (nokta, new StoreBusyException("teknik"));
            Assert.Equal(BusinessErrorCode.StoreBusy, f.Teslimat.ReportDroppedOff(GonulluId, id).Error!.Code);
        }

        Assert.Equal(once.Deliveries.OrderBy(k => k.Key), f.Duzen.Anlik().Deliveries.OrderBy(k => k.Key));
        Assert.Equal(AllocationStatus.PickedUp, f.Durum(id));
        Assert.Empty(f.Duzen.Olaylar());
    }

    // ====================== Teslim onayı (FR-22, DD-14, DD-15) ======================

    [Fact]
    public void Onay_Basarili_TahsisDeliveredOlur_OnayZamaniYazilir_TalepTamKarsilandiysaKapanir_AyriOlayYazilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation, miktar: 20m);

        var sonuc = f.Teslimat.ConfirmDelivery(AsevId, id);

        Assert.True(sonuc.IsSuccess);
        Assert.True(sonuc.Value.NeedRequestClosed);
        Assert.Equal(AllocationStatus.Delivered, f.Durum(id));
        Assert.Equal(Simdi, f.Duzen.Anlik().Deliveries.Single().Value.ConfirmedAt);
        Assert.Equal(NeedRequestStatus.Closed, f.Duzen.Anlik().NeedRequests[1].Status);

        var olaylar = f.Duzen.Olaylar();
        Assert.Equal([AuditActions.Confirm, AuditActions.CloseNeedRequest], olaylar.Select(o => o.Action));
        Assert.Equal([AuditEntityTypes.Allocation, AuditEntityTypes.NeedRequest], olaylar.Select(o => o.EntityType));
        Assert.Equal([id, 1], olaylar.Select(o => o.EntityId));
        Assert.All(olaylar, o => Assert.Equal((AsevId, Simdi), (o.ActorId, o.Timestamp)));
        Assert.Equal($"Teslim onaylandı (tahsis: {id}, kalem: 1, talep: 1, teslimat: 1).", olaylar[0].Description);
        Assert.Equal($"Talep teslim onayıyla tamamen karşılandı ve kapandı (talep: 1, tahsis: {id}).", olaylar[1].Description);
        Assert.Equal(
            ["Allocations.TryUpdate", "Deliveries.Update", "AuditEvents.Add", "NeedRequests.Update", "AuditEvents.Add", "Commit"],
            f.Duzen.Yazimlar);
        Assert.Equal(1, f.Duzen.Commits);
    }

    [Fact]
    public void Onay_KismiTeslim_TalepAcikKalirKapanisOlayiYazilmaz_KarsilanmamisMiktarKalir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation, miktar: 12m);

        var sonuc = f.Teslimat.ConfirmDelivery(AsevId, id);

        Assert.False(sonuc.Value.NeedRequestClosed);
        Assert.Equal(NeedRequestStatus.Open, f.Duzen.Anlik().NeedRequests[1].Status);
        Assert.Equal([AuditActions.Confirm], f.Duzen.Olaylar().Select(o => o.Action));
        Assert.Equal((8m, 8m), (f.Talep.GetNeedRequest(AsevId, 1).Value.UnmetQuantity, f.Talep.GetNeedRequest(AsevId, 1).Value.OpenCapacity));
        Assert.DoesNotContain("NeedRequests.Update", f.Duzen.Yazimlar);
    }

    [Fact]
    public void Onay_IkiTeslimatTalebiTamamlar_IlkOnayTalebiKapatmaz_IkincisiKapatir()
    {
        var f = new FulfillmentFixture();
        var ilk = f.Tahsisle(AllocationStatus.AwaitingConfirmation, miktar: 12m);
        var ikinci = f.Tahsisle(AllocationStatus.AwaitingConfirmation, miktar: 8m);

        var birinci = f.Teslimat.ConfirmDelivery(AsevId, ilk);
        var sonraki = f.Teslimat.ConfirmDelivery(AsevId, ikinci);

        Assert.False(birinci.Value.NeedRequestClosed);
        Assert.True(sonraki.Value.NeedRequestClosed);
        Assert.Equal(NeedRequestStatus.Closed, f.Duzen.Anlik().NeedRequests[1].Status);
        Assert.Single(f.Duzen.Olaylar(), o => o.Action == AuditActions.CloseNeedRequest);
    }

    [Fact]
    public void Onay_DeliveryFailedKardesTahsis_TalebiKarsilanmisSaymaz_TalepAcikKalir()
    {
        var f = new FulfillmentFixture();
        f.Tahsisle(AllocationStatus.DeliveryFailed, miktar: 10m);
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation, miktar: 10m);

        var sonuc = f.Teslimat.ConfirmDelivery(AsevId, id);

        Assert.False(sonuc.Value.NeedRequestClosed);
        var talep = f.Talep.GetNeedRequest(AsevId, 1).Value;
        Assert.Equal((10m, 10m, NeedRequestStatus.Open), (talep.UnmetQuantity, talep.OpenCapacity, talep.Status));
    }

    [Fact]
    public void Onay_DeliveredIleDeliveryFailedFarki_StokAyniAmaTalepKarsilanirVeKapanirKarsiligindaAcikKalir()
    {
        var onayli = new FulfillmentFixture();
        var a = onayli.Tahsisle(AllocationStatus.AwaitingConfirmation, miktar: 20m);
        onayli.Teslimat.ConfirmDelivery(AsevId, a);

        var basarisiz = new FulfillmentFixture();
        var b = basarisiz.Tahsisle(AllocationStatus.AwaitingConfirmation, miktar: 20m);
        basarisiz.Tahsis.CloseFailedDelivery(YoneticiId, b, "Kurum teslim almadı", true, "Kurum telefonla bildirdi");

        var kalemD = onayli.Bagis.GetDonation(FirinId, 1).Value.Items[0];
        var kalemF = basarisiz.Bagis.GetDonation(FirinId, 1).Value.Items[0];
        Assert.Equal(kalemD.AvailableQuantity, kalemF.AvailableQuantity);                 // ikisi de kalemde tüketilmiş sayılır
        Assert.Equal((20m, 0m), (kalemD.Quantities.Delivered, kalemD.Quantities.DeliveryFailed));
        Assert.Equal((0m, 20m), (kalemF.Quantities.Delivered, kalemF.Quantities.DeliveryFailed));

        var talepD = onayli.Talep.GetNeedRequest(AsevId, 1).Value;
        var talepF = basarisiz.Talep.GetNeedRequest(AsevId, 1).Value;
        Assert.Equal((0m, 0m, NeedRequestStatus.Closed), (talepD.UnmetQuantity, talepD.OpenCapacity, talepD.Status));
        Assert.Equal((20m, 20m, NeedRequestStatus.Open), (talepF.UnmetQuantity, talepF.OpenCapacity, talepF.Status));
        Assert.Null(basarisiz.Duzen.Anlik().Deliveries.Single().Value.ConfirmedAt);        // başarısız teslimat onaylanmış gibi görünmez
    }

    [Theory]
    [MemberData(nameof(AliciOlmayanRoller))]
    public void Onay_AliciOlmayanAktif_PermissionDenied_AdminRecipientAdinaOnaylayamaz_DD15(UserRole rol)
    {
        var f = new FulfillmentFixture(TestData.NewUser(rol, 20, isActive: true));
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation);

        Reddedildi(f, f.Teslimat.ConfirmDelivery(20, id).Error, BusinessErrorCode.PermissionDenied);
        Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.ConfirmedAt);
    }

    [Fact]
    public void Onay_YanlisAlici_NotOwner_PasifAliciVeBulunamayanAktorReddedilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation);

        var baskaKurum = f.Teslimat.ConfirmDelivery(OgrenciMerkeziId, id).Error;
        Reddedildi(f, baskaKurum, BusinessErrorCode.NotOwner);
        Assert.Equal("Bu teslimat sizin kurumunuzun talebine ait değil.", baskaKurum!.Message);
        Reddedildi(f, f.Teslimat.ConfirmDelivery(PasifAliciId, id).Error, BusinessErrorCode.InactiveUser);
        Reddedildi(f, f.Teslimat.ConfirmDelivery(99, id).Error, BusinessErrorCode.PermissionDenied);
        Reddedildi(f, f.Teslimat.ConfirmDelivery(AsevId, 99).Error, BusinessErrorCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(AwaitingOlmayanDurumlar))]
    public void Onay_AwaitingConfirmationOlmayanDurum_Reddedilir_BirakmadanOnayYapilamaz(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum);

        Reddedildi(f, f.Teslimat.ConfirmDelivery(AsevId, id).Error, durum == AllocationStatus.Expired ? BusinessErrorCode.Expired : BusinessErrorCode.InvalidState);
    }

    [Fact]
    public void Onay_IkinciOnay_InvalidState_TerminalDurumBozulmaz_CiftKapanisOlayiYok()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation);
        Assert.True(f.Teslimat.ConfirmDelivery(AsevId, id).IsSuccess);

        var ikinci = f.Teslimat.ConfirmDelivery(AsevId, id);

        Assert.Equal(BusinessErrorCode.InvalidState, ikinci.Error!.Code);
        Assert.Equal(AllocationStatus.Delivered, f.Durum(id));
        Assert.Equal(2, f.Duzen.Olaylar().Count);
    }

    [Fact]
    public void Onay_AwaitingAmaBirakmaKaydiYokVeyaOnayliKayit_UyumsuzKayit_InvalidState()
    {
        var yok = new FulfillmentFixture();
        var a = yok.Tahsisle(AllocationStatus.AwaitingConfirmation, teslimatsiz: true);
        yok.TeslimatKaydi(a, GonulluId, TestData.T0.AddHours(1), TestData.T0.AddHours(2));
        Reddedildi(yok, yok.Teslimat.ConfirmDelivery(AsevId, a).Error, BusinessErrorCode.InvalidState);

        var onayli = new FulfillmentFixture();
        var b = onayli.Tahsisle(AllocationStatus.AwaitingConfirmation, teslimatsiz: true);
        onayli.TeslimatKaydi(b, GonulluId, TestData.T0.AddHours(1), TestData.T0.AddHours(2), TestData.T0.AddHours(3), TestData.T0.AddHours(4));
        Reddedildi(onayli, onayli.Teslimat.ConfirmDelivery(AsevId, b).Error, BusinessErrorCode.InvalidState);
    }

    [Fact]
    public void Onay_TalepKapanisiDahilTumYazimlarTekAtomikSinirdaDir_HerNoktadaHataTumunuGeriAlir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation);
        var once = f.Duzen.Anlik();

        foreach (var nokta in new[] { "Allocations.TryUpdate", "Deliveries.Update", "AuditEvents.Add", "NeedRequests.Update", "Commit" })
        {
            f.Duzen.HataNoktasi = (nokta, new IOException("disk"));
            Assert.Throws<IOException>(() => f.Teslimat.ConfirmDelivery(AsevId, id));
            f.Duzen.HataNoktasi = (nokta, new StoreBusyException("teknik"));
            Assert.Equal(BusinessErrorCode.StoreBusy, f.Teslimat.ConfirmDelivery(AsevId, id).Error!.Code);

            var sonra = f.Duzen.Anlik();
            Assert.Equal(once.Allocations.OrderBy(k => k.Key), sonra.Allocations.OrderBy(k => k.Key));
            Assert.Equal(once.Deliveries.OrderBy(k => k.Key), sonra.Deliveries.OrderBy(k => k.Key));
            Assert.Equal(once.NeedRequests.OrderBy(k => k.Key), sonra.NeedRequests.OrderBy(k => k.Key));
            Assert.Empty(f.Duzen.Olaylar());
        }

        f.Duzen.HataNoktasi = null;
        Assert.True(f.Teslimat.ConfirmDelivery(AsevId, id).IsSuccess);
    }

    [Fact]
    public void Onay_DurumKosulluGuncellemeReddedilirse_Conflict_TalepKapanmaz_OlayYazilmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation);
        f.Kur(new LostUpdateFactory(f.Duzen.Fabrika, id));

        var sonuc = f.Teslimat.ConfirmDelivery(AsevId, id);

        Assert.Equal(BusinessErrorCode.Conflict, sonuc.Error!.Code);
        Assert.Equal(AllocationStatus.AwaitingConfirmation, f.Durum(id));
        Assert.Equal(NeedRequestStatus.Open, f.Duzen.Anlik().NeedRequests[1].Status);
        Assert.Empty(f.Duzen.Olaylar());
    }

    [Fact]
    public void Onay_TutarsizTalepVerisi_TeslimTalebiAsiyorsa_QuantityInvariantException_HicbirSeyYazilmaz()
    {
        var f = new FulfillmentFixture();
        f.Tahsisle(AllocationStatus.Delivered, miktar: 15m);
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation, miktar: 10m);   // 15 + 10 > 20: veri bütünlüğü bozuk

        Assert.Throws<FoodCycle.Business.Accounting.QuantityInvariantException>(() => f.Teslimat.ConfirmDelivery(AsevId, id));

        Assert.Equal(AllocationStatus.AwaitingConfirmation, f.Durum(id));
        Assert.Empty(f.Duzen.Olaylar());
        Assert.Equal(0, f.Duzen.Commits);
    }

    // ====================== Bütün akış ve genel ======================

    [Fact]
    public void Akis_OnayliGecislerinTamZinciri_ZamanlarKronolojik_HerAdimBirOlay_KapanisOlayiDahil()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);

        Assert.True(f.Tahsis.AcceptProposal(AsevId, id).IsSuccess);
        f.Duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddMinutes(10)));
        Assert.True(f.Teslimat.ClaimTask(GonulluId, id).IsSuccess);
        f.Duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddMinutes(20)));
        Assert.True(f.Teslimat.ReportPickedUp(GonulluId, id).IsSuccess);
        f.Duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddMinutes(30)));
        Assert.True(f.Teslimat.ReportDroppedOff(GonulluId, id).IsSuccess);
        f.Duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddMinutes(40)));
        var onay = f.Teslimat.ConfirmDelivery(AsevId, id);

        Assert.True(onay.IsSuccess);
        Assert.Equal(AllocationStatus.Delivered, f.Durum(id));
        var teslimat = f.Duzen.Anlik().Deliveries.Single().Value;
        Assert.Equal(
            [Simdi.AddMinutes(10), Simdi.AddMinutes(20), Simdi.AddMinutes(30), Simdi.AddMinutes(40)],
            [teslimat.AssignedAt!.Value, teslimat.PickedUpAt!.Value, teslimat.DropOffAt!.Value, teslimat.ConfirmedAt!.Value]);
        Assert.Equal(
            [AuditActions.Accept, AuditActions.Assign, AuditActions.PickUp, AuditActions.DropOff, AuditActions.Confirm, AuditActions.CloseNeedRequest],
            f.Duzen.Olaylar().Select(o => o.Action));
        Assert.Equal([1, 2, 3, 4, 5, 6], f.Duzen.Olaylar().Select(o => o.Id));
    }

    [Fact]
    public void Servis_APIYuzeyi_ZamanKullaniciGirdisiOlarakAlinmaz_ElleTalepKapatmaIslemiYok()
    {
        var yontemler = typeof(DeliveryService)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .ToArray();

        Assert.Equal(["ClaimTask", "ConfirmDelivery", "ReportDroppedOff", "ReportPickedUp"], yontemler.Select(m => m.Name).Order());
        Assert.DoesNotContain(yontemler.SelectMany(m => m.GetParameters()), p => p.ParameterType == typeof(DateTime) || p.ParameterType == typeof(DateTimeOffset));
        Assert.DoesNotContain(
            typeof(DeliveryService).Assembly.GetTypes().Where(t => t.IsPublic).SelectMany(t => t.GetMethods()),
            m => m.Name.Contains("CloseNeedRequest", StringComparison.OrdinalIgnoreCase) || m.Name.Equals("CloseNeed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Yapici_NullBagimliliklarReddedilir_BeklenmeyenIstisnaYutulmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);

        Assert.Throws<ArgumentNullException>(() => new DeliveryService(null!, f.Duzen.Saat, f.Sure));
        Assert.Throws<ArgumentNullException>(() => new DeliveryService(f.Duzen.Fabrika, null!, f.Sure));
        Assert.Throws<ArgumentNullException>(() => new DeliveryService(f.Duzen.Fabrika, f.Duzen.Saat, null!));

        var hata = new IOException("disk hatası");
        f.Duzen.Fabrika.BeginHatasi = hata;
        Assert.Same(hata, Assert.Throws<IOException>(() => f.Teslimat.ClaimTask(GonulluId, id)));
    }

    [Fact]
    public void Hatalar_ParolaOzetiVeEpostaIcermez()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Assigned);
        var hatalar = new[]
        {
            f.Teslimat.ReportPickedUp(DigerGonulluId, id).Error,
            f.Teslimat.ReportPickedUp(AsevId, id).Error,
            f.Teslimat.ReportPickedUp(99, id).Error,
            f.Teslimat.ConfirmDelivery(YoneticiId, id).Error,
            f.Teslimat.ReportDroppedOff(GonulluId, id).Error
        };

        Assert.All(hatalar, hata =>
        {
            Assert.DoesNotContain("hash-", hata!.Message);
            Assert.DoesNotContain("@", hata.Message);
        });
    }

    // ---------- Yardımcılar ----------

    private static TheoryData<UserRole> Rollerden(Func<UserRole, bool> kosul)
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>().Where(kosul))
        {
            veri.Add(rol);
        }

        return veri;
    }

    private static TheoryData<AllocationStatus> Durumlar(IEnumerable<AllocationStatus> durumlar)
    {
        var veri = new TheoryData<AllocationStatus>();
        foreach (var durum in durumlar)
        {
            veri.Add(durum);
        }

        return veri;
    }

    private static void Reddedildi(FulfillmentFixture f, BusinessError? hata, BusinessErrorCode kod)
    {
        Assert.NotNull(hata);
        Assert.Equal(kod, hata.Code);
        Assert.False(string.IsNullOrWhiteSpace(hata.Message));
        Assert.Equal(0, f.Duzen.Commits);
        Assert.Empty(f.Duzen.Yazimlar);
        Assert.Empty(f.Duzen.Olaylar());
    }
}
