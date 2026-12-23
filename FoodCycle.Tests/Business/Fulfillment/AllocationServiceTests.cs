using System.Reflection;
using FoodCycle.Business.Accounting;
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
/// FR-15…FR-17, FR-23, FR-25, FR-28, BR-10…BR-12, BR-15, BR-16, DD-02, DD-13, DD-15, DD-24, DD-39, DD-40, DD-42 (P-5, P-6), DD-44, DD-45:
/// önerinin kabulü ve reddi, Admin iptali, teslimat sorunu kaydı ve başarısız teslimatın kapatılması. Geri alma ve eş zamanlılık testleri
/// sahte deponun iş birimi davranışını kullanır; gerçek SQLite transaction ve eşzamanlılık güvencesinin kanıtı değildir (Faz 4).
/// </summary>
[Trait("Depo", "Sahte")]
public class AllocationServiceTests
{
    public static TheoryData<UserRole> Roller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            veri.Add(rol);
        }

        return veri;
    }

    public static TheoryData<UserRole> AliciOlmayanRoller() => Rollerden(r => r != UserRole.Recipient);

    public static TheoryData<UserRole> AdminOlmayanRoller() => Rollerden(r => r != UserRole.Admin);

    public static TheoryData<AllocationStatus> ProposedOlmayanDurumlar() => Durumlar(Disinda(AllocationStatus.Proposed));

    public static TheoryData<AllocationStatus> IptalEdilemeyenDurumlar() =>
        Durumlar(Disinda(AllocationStatus.Proposed, AllocationStatus.Accepted, AllocationStatus.Assigned));

    public static TheoryData<AllocationStatus> TakilmaDisiDurumlar() =>
        Durumlar(Disinda(AllocationStatus.PickedUp, AllocationStatus.AwaitingConfirmation));

    // ====================== Kabul (FR-15) ======================

    [Fact]
    public void Kabul_Basarili_TahsisAcceptedOlur_GonullusuzTeslimatOlusur_TekOlayYazilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);

        var sonuc = f.Tahsis.AcceptProposal(AsevId, id);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(AllocationStatus.Accepted, f.Durum(id));
        var teslimat = Assert.Single(f.Duzen.Anlik().Deliveries.Values);
        Assert.Equal((1, id, (int?)null), (teslimat.Id, teslimat.AllocationId, teslimat.VolunteerId));
        Assert.Null(teslimat.AssignedAt);
        var olay = Assert.Single(f.Duzen.Olaylar());
        Assert.Equal((AuditEntityTypes.Allocation, id, AuditActions.Accept, AsevId, Simdi), (olay.EntityType, olay.EntityId, olay.Action, olay.ActorId, olay.Timestamp));
        Assert.Equal($"Öneri kabul edildi (tahsis: {id}, kalem: 1, talep: 1, teslimat: 1).", olay.Description);
    }

    [Fact]
    public void Kabul_UowSirasi_YetkiOkumaSureAsimiYazmaAsilYazma_TekCommit_SiraliYazimlar()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);

        f.Tahsis.AcceptProposal(AsevId, id);

        Assert.Equal(
            [UnitOfWorkMode.Read, UnitOfWorkMode.Write, UnitOfWorkMode.Write],
            f.Duzen.Fabrika.Acilanlar.Select(a => a.Mod));
        Assert.All(f.Duzen.Fabrika.Acilanlar, a => ServiceHarness.IsBirimiKapali(a.IsBirimi));
        Assert.Equal(["Allocations.TryUpdate", "Deliveries.Add", "AuditEvents.Add", "Commit"], f.Duzen.Yazimlar);
        Assert.Equal(1, f.Duzen.Commits);
    }

    [Theory]
    [MemberData(nameof(AliciOlmayanRoller))]
    public void Kabul_AliciOlmayanAktif_PermissionDenied_HicbirSeyYazilmaz(UserRole rol)
    {
        var f = new FulfillmentFixture(TestData.NewUser(rol, 20, isActive: true));
        var id = f.Tahsisle(AllocationStatus.Proposed);

        Reddedildi(f, f.Tahsis.AcceptProposal(20, id).Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Kabul_PasifAlici_InactiveUser_BulunamayanAktor_PermissionDenied()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed, talepId: 1);
        f.Duzen.SeedNeed(PasifAliciId, 5m);

        Reddedildi(f, f.Tahsis.AcceptProposal(PasifAliciId, id).Error, BusinessErrorCode.InactiveUser);
        Reddedildi(f, f.Tahsis.AcceptProposal(99, id).Error, BusinessErrorCode.PermissionDenied);
        Reddedildi(f, f.Tahsis.AcceptProposal(0, id).Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Kabul_BaskaAlicininOnerisi_NotOwner_AdminVeBagisciKabulEdemez_DD15()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);

        var baskaKurum = f.Tahsis.AcceptProposal(OgrenciMerkeziId, id).Error;
        Reddedildi(f, baskaKurum, BusinessErrorCode.NotOwner);
        Assert.Equal("Bu öneri sizin kurumunuzun talebine ait değil.", baskaKurum!.Message);
        Reddedildi(f, f.Tahsis.AcceptProposal(YoneticiId, id).Error, BusinessErrorCode.PermissionDenied);
        Reddedildi(f, f.Tahsis.AcceptProposal(FirinId, id).Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Kabul_BulunamayanTahsis_NotFound()
    {
        var f = new FulfillmentFixture();

        Reddedildi(f, f.Tahsis.AcceptProposal(AsevId, 99).Error, BusinessErrorCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(ProposedOlmayanDurumlar))]
    public void Kabul_ProposedOlmayanDurum_Reddedilir_YineleneKabulCiftTeslimatVeOlayUretmez(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum);
        var once = f.Duzen.Anlik();

        var sonuc = f.Tahsis.AcceptProposal(AsevId, id);

        var beklenen = durum == AllocationStatus.Expired ? BusinessErrorCode.Expired : BusinessErrorCode.InvalidState;
        Reddedildi(f, sonuc.Error, beklenen);
        Assert.Equal(once.Deliveries.OrderBy(k => k.Key), f.Duzen.Anlik().Deliveries.OrderBy(k => k.Key));
    }

    [Fact]
    public void Kabul_IkinciKabul_InvalidState_TekTeslimatVeTekOlay()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        Assert.True(f.Tahsis.AcceptProposal(AsevId, id).IsSuccess);

        var ikinci = f.Tahsis.AcceptProposal(AsevId, id);

        Assert.Equal(BusinessErrorCode.InvalidState, ikinci.Error!.Code);
        Assert.Single(f.Duzen.Anlik().Deliveries);
        Assert.Single(f.Duzen.Olaylar());
    }

    [Fact]
    public void Kabul_ProposedTahsisinZatenTeslimatiVarsa_VeriButunluguHatasiOlarakReddedilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        f.Duzen.SeedDelivery(id, stage: 0);

        Reddedildi(f, f.Tahsis.AcceptProposal(AsevId, id).Error, BusinessErrorCode.InvalidState);
        Assert.Single(f.Duzen.Anlik().Deliveries);
    }

    // ---- Kabul: süre aşımı entegrasyonu (DD-24, DD-40, AT-09, AT-40, AT-42) ----

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public void Kabul_ReservedUntilSiniri_BirTickOncesiKabulEdilir_TamAndaVeSonrasiExpiredOlurKabulReddedilir(long tickFarki, bool kabulEdilir)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed, reservedUntilUtc: Simdi.AddTicks(tickFarki));

        var sonuc = f.Tahsis.AcceptProposal(AsevId, id);

        if (kabulEdilir)
        {
            Assert.True(sonuc.IsSuccess);
            Assert.Equal(AllocationStatus.Accepted, f.Durum(id));
            return;
        }

        Assert.Equal(BusinessErrorCode.Expired, sonuc.Error!.Code);
        Assert.Equal(2, f.Duzen.Fabrika.Acilanlar.Count);          // yetki okuması ve süre aşımı; asıl iş birimi açılmadı
        Assert.Equal(AllocationStatus.Expired, f.Durum(id));       // kabulün reddi Expired geçişini geri almaz
        Assert.Empty(f.Duzen.Anlik().Deliveries);
        Assert.Equal([AuditActions.Expire], f.Duzen.Olaylar().Select(o => o.Action));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void Kabul_KalemSonTarihiRezervasyondanErkenseOnunlaDolar(long tickFarki, bool kabulEdilir)
    {
        var f = new FulfillmentFixture();
        f.Duzen.SeedDonation(FirinId, Kalem(10m, sonKullanma: Simdi.AddDays(9), teslim: Simdi.AddTicks(tickFarki)));
        f.Duzen.SeedAllocation(AllocationStatus.Proposed, donationItemId: 2, needRequestId: 1, quantity: 5m);

        var sonuc = f.Tahsis.AcceptProposal(AsevId, 1);

        Assert.Equal(kabulEdilir, sonuc.IsSuccess);
        Assert.Equal(kabulEdilir ? AllocationStatus.Accepted : AllocationStatus.Expired, f.Durum(1));
    }

    [Fact]
    public void Kabul_TekNowUtc_SureAsimiVeKabulAyniDegeriKullanir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        f.Duzen.Saat.AutoAdvanceAmount = TimeSpan.FromMinutes(7);

        f.Tahsis.AcceptProposal(AsevId, id);

        Assert.Equal(1, f.Duzen.Saat.GetUtcNowCallCount);
        Assert.All(f.Duzen.Olaylar(), o => Assert.Equal(Simdi, o.Timestamp));
    }

    [Fact]
    public void Kabul_YetkisizKullanici_SuresiDolmusTahsisinSureAsimiIsleminiTetikleyemez()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed, reservedUntilUtc: Simdi.AddHours(-1));

        Reddedildi(f, f.Tahsis.AcceptProposal(FirinId, id).Error, BusinessErrorCode.PermissionDenied);
        Reddedildi(f, f.Tahsis.AcceptProposal(OgrenciMerkeziId, id).Error, BusinessErrorCode.NotOwner);

        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));
        Assert.All(f.Duzen.Fabrika.Acilanlar, a => Assert.Equal(UnitOfWorkMode.Read, a.Mod));   // süre aşımı için yazma iş birimi açılmadı
    }

    [Fact]
    public void Kabul_SureAsimiIstisnaylaBasarisizOlursa_KabulBaslamaz_TahsisProposedKalir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed, reservedUntilUtc: Simdi.AddHours(-1));
        var hata = new IOException("disk hatası");
        f.Duzen.HataNoktasi = ("Allocations.TryUpdate", hata);

        Assert.Same(hata, Assert.Throws<IOException>(() => f.Tahsis.AcceptProposal(AsevId, id)));

        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));
        Assert.Empty(f.Duzen.Anlik().Deliveries);
        Assert.Empty(f.Duzen.Olaylar());
    }

    [Fact]
    public void Kabul_SureAsimiStoreBusyDonerse_SonucaYansir_KabulBaslamaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed, reservedUntilUtc: Simdi.AddHours(-1));
        f.Duzen.HataNoktasi = ("Allocations.TryUpdate", new StoreBusyException("teknik-ayrinti"));

        var sonuc = f.Tahsis.AcceptProposal(AsevId, id);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain("teknik-ayrinti", sonuc.Error.Message);
        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));
    }

    [Fact]
    public void Kabul_SureAsimiIleAsilIsBirimiArasindaBaskaIslemTahsisiIlerletirse_GuncelDurumYenidenDogrulanir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        var araya = new BeforeOpenFactory(f.Duzen.Fabrika, openIndex: 3, () =>
        {
            using var uow = f.Duzen.IcFabrika.Begin(UnitOfWorkMode.Write);
            var tahsis = uow.Allocations.GetById(id)!;
            tahsis.Reject();
            Assert.True(uow.Allocations.TryUpdate(tahsis, AllocationStatus.Proposed));
            uow.Commit();
        });
        f.Kur(araya);

        var sonuc = f.Tahsis.AcceptProposal(AsevId, id);

        Assert.Equal(BusinessErrorCode.InvalidState, sonuc.Error!.Code);
        Assert.Equal(AllocationStatus.Rejected, f.Durum(id));
        Assert.Empty(f.Duzen.Anlik().Deliveries);
        Assert.Empty(f.Duzen.Olaylar());
    }

    // ---- Kabul: atomiklik ----

    [Fact]
    public void Kabul_DurumKosulluGuncellemeReddedilirse_Conflict_TeslimatVeOlayYazilmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        f.Kur(new LostUpdateFactory(f.Duzen.Fabrika, id));

        var sonuc = f.Tahsis.AcceptProposal(AsevId, id);

        Assert.Equal(BusinessErrorCode.Conflict, sonuc.Error!.Code);
        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));
        Assert.Empty(f.Duzen.Anlik().Deliveries);
        Assert.Empty(f.Duzen.Olaylar());
        Assert.Equal(0, f.Duzen.Commits);
    }

    [Theory]
    [InlineData("Allocations.TryUpdate")]
    [InlineData("Deliveries.Add")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void Kabul_YazmaHatasi_IstisnaYayilir_TahsisTeslimatVeOlayKaliciOlmaz_TekrarDenemeBasarili(string nokta)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        var hata = new IOException("disk hatası");
        f.Duzen.HataNoktasi = (nokta, hata);

        Assert.Same(hata, Assert.Throws<IOException>(() => f.Tahsis.AcceptProposal(AsevId, id)));

        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));
        Assert.Empty(f.Duzen.Anlik().Deliveries);
        Assert.Empty(f.Duzen.Olaylar());
        Assert.Equal(0, f.Duzen.Commits);

        f.Duzen.HataNoktasi = null;
        Assert.True(f.Tahsis.AcceptProposal(AsevId, id).IsSuccess);
        Assert.Single(f.Duzen.Anlik().Deliveries);
        Assert.Single(f.Duzen.Olaylar());
    }

    [Theory]
    [InlineData("Allocations.TryUpdate")]
    [InlineData("Deliveries.Add")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void Kabul_YazmaSirasindaStoreBusy_SonucaCevrilir_TeknikMetinSizmaz_HicbirSeyKaliciOlmaz(string nokta)
    {
        const string teknikMetin = "teknik-ayrinti: database is locked";
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        f.Duzen.HataNoktasi = (nokta, new StoreBusyException(teknikMetin));

        var sonuc = f.Tahsis.AcceptProposal(AsevId, id);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain(teknikMetin, sonuc.Error.Message);
        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));
        Assert.Empty(f.Duzen.Anlik().Deliveries);
        Assert.Empty(f.Duzen.Olaylar());
    }

    [Fact]
    public void Kabul_YazmaKilidiAlinamazsa_StoreBusy_HicbirSeyYazilmaz_BeklenmeyenIstisnaYutulmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        using (f.Duzen.IcFabrika.Begin(UnitOfWorkMode.Write))
        {
            Assert.Equal(BusinessErrorCode.StoreBusy, f.Tahsis.AcceptProposal(AsevId, id).Error!.Code);
        }

        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));

        var hata = new IOException("disk hatası");
        f.Duzen.Fabrika.BeginHatasi = hata;
        Assert.Same(hata, Assert.Throws<IOException>(() => f.Tahsis.AcceptProposal(AsevId, id)));
    }

    // ====================== Ret (FR-16) ======================

    [Fact]
    public void Ret_Basarili_TahsisRejectedOlur_TeslimatOlusmaz_TekOlay_SureAsimiAdimiYok()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);

        var sonuc = f.Tahsis.RejectProposal(AsevId, id);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(AllocationStatus.Rejected, f.Durum(id));
        Assert.Empty(f.Duzen.Anlik().Deliveries);
        var olay = Assert.Single(f.Duzen.Olaylar());
        Assert.Equal((AuditEntityTypes.Allocation, id, AuditActions.Reject, AsevId, Simdi), (olay.EntityType, olay.EntityId, olay.Action, olay.ActorId, olay.Timestamp));
        Assert.Equal($"Öneri reddedildi (tahsis: {id}, kalem: 1, talep: 1).", olay.Description);
        Assert.Equal(["Allocations.TryUpdate", "AuditEvents.Add", "Commit"], f.Duzen.Yazimlar);
        var (mod, uow) = Assert.Single(f.Duzen.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Write, mod);
        ServiceHarness.IsBirimiKapali(uow);
    }

    [Theory]
    [MemberData(nameof(AliciOlmayanRoller))]
    public void Ret_AliciOlmayanAktif_PermissionDenied(UserRole rol)
    {
        var f = new FulfillmentFixture(TestData.NewUser(rol, 20, isActive: true));
        var id = f.Tahsisle(AllocationStatus.Proposed);

        Reddedildi(f, f.Tahsis.RejectProposal(20, id).Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Ret_PasifBulunamayanVeBaskasininOnerisi_Reddedilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);

        Reddedildi(f, f.Tahsis.RejectProposal(PasifAliciId, id).Error, BusinessErrorCode.InactiveUser);
        Reddedildi(f, f.Tahsis.RejectProposal(99, id).Error, BusinessErrorCode.PermissionDenied);
        Reddedildi(f, f.Tahsis.RejectProposal(OgrenciMerkeziId, id).Error, BusinessErrorCode.NotOwner);
        Reddedildi(f, f.Tahsis.RejectProposal(AsevId, 99).Error, BusinessErrorCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(ProposedOlmayanDurumlar))]
    public void Ret_ProposedOlmayanDurum_Reddedilir(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum);

        var beklenen = durum == AllocationStatus.Expired ? BusinessErrorCode.Expired : BusinessErrorCode.InvalidState;
        Reddedildi(f, f.Tahsis.RejectProposal(AsevId, id).Error, beklenen);
    }

    [Fact]
    public void Ret_RezervasyonuDusurur_StokYenidenKullanilabilir_TalepKapasitesiAcilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        Assert.Equal(10m, f.Bagis.GetDonation(FirinId, 1).Value.Items[0].AvailableQuantity);

        f.Tahsis.RejectProposal(AsevId, id);

        Assert.Equal(30m, f.Bagis.GetDonation(FirinId, 1).Value.Items[0].AvailableQuantity);
        Assert.Equal(20m, f.Talep.GetNeedRequest(AsevId, 1).Value.OpenCapacity);
    }

    [Fact]
    public void Ret_P4_ReddedilenIkiliSonrakiEslestirmedeYenidenOnerilmez()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        f.Tahsis.RejectProposal(AsevId, id);
        var eslestirme = new FoodCycle.Business.Matching.MatchingService(f.Duzen.Fabrika, f.Duzen.Saat, f.Sure);

        // Yönetici konumu gerektirmeyen kayıtlarla eşleştirme: TestData kullanıcıları konumludur.
        var sonuc = eslestirme.RunMatching(YoneticiId);

        Assert.True(sonuc.IsSuccess);
        Assert.Empty(sonuc.Value.Proposals);
    }

    [Fact]
    public void Ret_SuresiDolmusAmaIslenmemisOneri_ReddedilebilirVeRejectedOlur_KarakterizasyonDD24CagriNoktalarindaDegil()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed, reservedUntilUtc: Simdi.AddHours(-1));

        var sonuc = f.Tahsis.RejectProposal(AsevId, id);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(AllocationStatus.Rejected, f.Durum(id));
        Assert.DoesNotContain(f.Duzen.Olaylar(), o => o.Action == AuditActions.Expire);
    }

    [Fact]
    public void Ret_DurumKosulluGuncellemeReddedilirse_Conflict_OlayYazilmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        f.Kur(new LostUpdateFactory(f.Duzen.Fabrika, id));

        Assert.Equal(BusinessErrorCode.Conflict, f.Tahsis.RejectProposal(AsevId, id).Error!.Code);

        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));
        Assert.Empty(f.Duzen.Olaylar());
    }

    [Theory]
    [InlineData("Allocations.TryUpdate")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void Ret_YazmaHatasi_HicbirSeyKaliciOlmaz_VeStoreBusySonucaCevrilir(string nokta)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        f.Duzen.HataNoktasi = (nokta, new IOException("disk hatası"));

        Assert.Throws<IOException>(() => f.Tahsis.RejectProposal(AsevId, id));
        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));
        Assert.Empty(f.Duzen.Olaylar());

        f.Duzen.HataNoktasi = (nokta, new StoreBusyException("teknik"));
        Assert.Equal(BusinessErrorCode.StoreBusy, f.Tahsis.RejectProposal(AsevId, id).Error!.Code);
        Assert.Equal(AllocationStatus.Proposed, f.Durum(id));
        Assert.Empty(f.Duzen.Olaylar());
    }

    // ====================== İptal (FR-17, DD-02) ======================

    [Theory]
    [InlineData(AllocationStatus.Proposed)]
    [InlineData(AllocationStatus.Accepted)]
    [InlineData(AllocationStatus.Assigned)]
    public void Iptal_Admin_ProposedAcceptedVeAssignedTahsisiGerekceyleIptalEder_GerekceVeOncekiDurumOlayaYazilir(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum);
        var teslimatOnce = f.Duzen.Anlik().Deliveries.OrderBy(k => k.Key).ToList();

        var sonuc = f.Tahsis.CancelAllocation(YoneticiId, id, "  Bağışçı ürünü geri çekti  ");

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(AllocationStatus.Cancelled, f.Durum(id));
        var olay = Assert.Single(f.Duzen.Olaylar());
        Assert.Equal((AuditEntityTypes.Allocation, id, AuditActions.Cancel, YoneticiId, Simdi), (olay.EntityType, olay.EntityId, olay.Action, olay.ActorId, olay.Timestamp));
        Assert.Equal($"Tahsis iptal edildi (tahsis: {id}, kalem: 1, talep: 1, önceki durum: {durum}). Gerekçe: Bağışçı ürünü geri çekti", olay.Description);
        Assert.Equal(teslimatOnce, f.Duzen.Anlik().Deliveries.OrderBy(k => k.Key).ToList());   // teslimat kaydına dokunulmaz (DD-13)
        Assert.Equal(["Allocations.TryUpdate", "AuditEvents.Add", "Commit"], f.Duzen.Yazimlar);
    }

    [Theory]
    [MemberData(nameof(IptalEdilemeyenDurumlar))]
    public void Iptal_PickedUpVeSonrasiVeTerminalDurumlar_Reddedilir(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum);

        var beklenen = durum == AllocationStatus.Expired ? BusinessErrorCode.Expired : BusinessErrorCode.InvalidState;
        Reddedildi(f, f.Tahsis.CancelAllocation(YoneticiId, id, "gerekçe").Error, beklenen);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t ")]
    public void Iptal_BosGerekce_Validation_HicbirSeyYazilmaz(string? gerekce)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);

        var sonuc = f.Tahsis.CancelAllocation(YoneticiId, id, gerekce);

        Reddedildi(f, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Equal("Reason", Assert.Single(sonuc.Error!.FieldErrors).Field);
    }

    [Fact]
    public void Iptal_GerekceUzunlukSiniri_200KarakterKabulEdilir_201Reddedilir()
    {
        var f = new FulfillmentFixture();
        var a = f.Tahsisle(AllocationStatus.Proposed, miktar: 5m);
        var b = f.Tahsisle(AllocationStatus.Proposed, miktar: 5m);

        Assert.True(f.Tahsis.CancelAllocation(YoneticiId, a, new string('g', 200)).IsSuccess);
        var uzun = f.Tahsis.CancelAllocation(YoneticiId, b, new string('g', 201));

        Assert.Equal(BusinessErrorCode.Validation, uzun.Error!.Code);
        Assert.Equal(AllocationStatus.Proposed, f.Durum(b));
        Assert.True(f.Duzen.Olaylar().All(o => o.Description.Length <= AuditEventFactory.MaxDescriptionLength));
    }

    [Theory]
    [MemberData(nameof(AdminOlmayanRoller))]
    public void Iptal_AdminOlmayanAktif_PermissionDenied(UserRole rol)
    {
        var f = new FulfillmentFixture(TestData.NewUser(rol, 20, isActive: true));
        var id = f.Tahsisle(AllocationStatus.Proposed);

        Reddedildi(f, f.Tahsis.CancelAllocation(20, id, "gerekçe").Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Iptal_PasifBulunamayanAktorVeTahsis_Reddedilir_YetkisizAktorGecersizGerekceyleValidationAlmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);

        Reddedildi(f, f.Tahsis.CancelAllocation(PasifYoneticiId, id, "g").Error, BusinessErrorCode.InactiveUser);
        Reddedildi(f, f.Tahsis.CancelAllocation(99, id, "g").Error, BusinessErrorCode.PermissionDenied);
        Reddedildi(f, f.Tahsis.CancelAllocation(YoneticiId, 99, "g").Error, BusinessErrorCode.NotFound);
        Reddedildi(f, f.Tahsis.CancelAllocation(AsevId, id, "").Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Iptal_RezervasyonuDusurur_StokVeKapasiteDurumdanYenidenHesaplanir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);

        f.Tahsis.CancelAllocation(YoneticiId, id, "gerekçe");

        Assert.Equal(30m, f.Bagis.GetDonation(FirinId, 1).Value.Items[0].AvailableQuantity);
        Assert.Equal(20m, f.Talep.GetNeedRequest(AsevId, 1).Value.OpenCapacity);
    }

    [Fact]
    public void Iptal_DurumKosulluGuncellemeReddedilirse_Conflict_RollbackVeStoreBusy()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Accepted);

        f.Kur(new LostUpdateFactory(f.Duzen.Fabrika, id));
        Assert.Equal(BusinessErrorCode.Conflict, f.Tahsis.CancelAllocation(YoneticiId, id, "g").Error!.Code);
        f.Kur(f.Duzen.Fabrika);

        foreach (var nokta in new[] { "Allocations.TryUpdate", "AuditEvents.Add", "Commit" })
        {
            f.Duzen.HataNoktasi = (nokta, new IOException("disk"));
            Assert.Throws<IOException>(() => f.Tahsis.CancelAllocation(YoneticiId, id, "g"));
            f.Duzen.HataNoktasi = (nokta, new StoreBusyException("teknik"));
            Assert.Equal(BusinessErrorCode.StoreBusy, f.Tahsis.CancelAllocation(YoneticiId, id, "g").Error!.Code);
        }

        Assert.Equal(AllocationStatus.Accepted, f.Durum(id));
        Assert.Empty(f.Duzen.Olaylar());
    }

    // ====================== Sorun kaydı (UC-19, P-5) ======================

    [Theory]
    [InlineData(AllocationStatus.PickedUp)]
    [InlineData(AllocationStatus.AwaitingConfirmation)]
    public void Sorun_Admin_YalnizcaDenetimKaydiYazar_TahsisMiktarVeTeslimatDegismez(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum);
        var once = f.Duzen.Anlik();

        var sonuc = f.Tahsis.ReportDeliveryProblem(YoneticiId, id, " Koli ıslanmış ");

        Assert.True(sonuc.IsSuccess);
        var sonra = f.Duzen.Anlik();
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), sonra.Allocations.OrderBy(k => k.Key));
        Assert.Equal(once.Deliveries.OrderBy(k => k.Key), sonra.Deliveries.OrderBy(k => k.Key));
        Assert.Equal(once.NeedRequests.OrderBy(k => k.Key), sonra.NeedRequests.OrderBy(k => k.Key));
        Assert.Equal(once.Donations.OrderBy(k => k.Key), sonra.Donations.OrderBy(k => k.Key));
        var olay = Assert.Single(f.Duzen.Olaylar());
        Assert.Equal((AuditEntityTypes.Allocation, id, AuditActions.ReportDeliveryProblem, YoneticiId, Simdi), (olay.EntityType, olay.EntityId, olay.Action, olay.ActorId, olay.Timestamp));
        Assert.Equal($"Teslimat sorunu kaydedildi (tahsis: {id}, kalem: 1, talep: 1, durum: {durum}). Açıklama: Koli ıslanmış", olay.Description);
        Assert.Equal(["AuditEvents.Add", "Commit"], f.Duzen.Yazimlar);
    }

    [Theory]
    [MemberData(nameof(TakilmaDisiDurumlar))]
    public void Sorun_PickedUpVeAwaitingDisindaki_Reddedilir(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum);

        var beklenen = durum == AllocationStatus.Expired ? BusinessErrorCode.Expired : BusinessErrorCode.InvalidState;
        Reddedildi(f, f.Tahsis.ReportDeliveryProblem(YoneticiId, id, "açıklama").Error, beklenen);
    }

    [Theory]
    [MemberData(nameof(AdminOlmayanRoller))]
    public void Sorun_AdminOlmayanAktif_PermissionDenied_YeniIzinAcilmaz(UserRole rol)
    {
        var f = new FulfillmentFixture(TestData.NewUser(rol, 20, isActive: true));
        var id = f.Tahsisle(AllocationStatus.PickedUp);

        Reddedildi(f, f.Tahsis.ReportDeliveryProblem(20, id, "açıklama").Error, BusinessErrorCode.PermissionDenied);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Sorun_BosAciklama_Validation(string? aciklama)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);

        var sonuc = f.Tahsis.ReportDeliveryProblem(YoneticiId, id, aciklama);

        Reddedildi(f, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Equal("Description", Assert.Single(sonuc.Error!.FieldErrors).Field);
    }

    [Fact]
    public void Sorun_PasifBulunamayanVeTekrarKayit_TekrarKayitlaraIzinVerilirHerBiriAyriOlay()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation);

        Reddedildi(f, f.Tahsis.ReportDeliveryProblem(PasifYoneticiId, id, "a").Error, BusinessErrorCode.InactiveUser);
        Reddedildi(f, f.Tahsis.ReportDeliveryProblem(YoneticiId, 99, "a").Error, BusinessErrorCode.NotFound);
        Assert.True(f.Tahsis.ReportDeliveryProblem(YoneticiId, id, "birinci").IsSuccess);
        Assert.True(f.Tahsis.ReportDeliveryProblem(YoneticiId, id, "ikinci").IsSuccess);

        Assert.Equal(2, f.Duzen.Olaylar().Count);
        Assert.Equal(AllocationStatus.AwaitingConfirmation, f.Durum(id));
    }

    [Fact]
    public void Sorun_YazmaHatasiVeStoreBusy_OlayKaliciOlmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);

        foreach (var nokta in new[] { "AuditEvents.Add", "Commit" })
        {
            f.Duzen.HataNoktasi = (nokta, new IOException("disk"));
            Assert.Throws<IOException>(() => f.Tahsis.ReportDeliveryProblem(YoneticiId, id, "a"));
            f.Duzen.HataNoktasi = (nokta, new StoreBusyException("teknik"));
            Assert.Equal(BusinessErrorCode.StoreBusy, f.Tahsis.ReportDeliveryProblem(YoneticiId, id, "a").Error!.Code);
        }

        Assert.Empty(f.Duzen.Olaylar());
    }

    // ====================== Başarısız teslimatın kapatılması (UC-18, DD-39, P-6) ======================

    [Fact]
    public void Kapatma_PickedUp_GerekceYeterli_DeliveryFailedOlur_TeslimatDegismez_TalepKapanmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);
        var teslimatOnce = f.Duzen.Anlik().Deliveries.Single().Value;

        var sonuc = f.Tahsis.CloseFailedDelivery(YoneticiId, id, " Araç arızası, ürün bozuldu ");

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(AllocationStatus.DeliveryFailed, f.Durum(id));
        var teslimat = f.Duzen.Anlik().Deliveries.Single().Value;
        Assert.Equal(teslimatOnce, teslimat);
        Assert.Null(teslimat.ConfirmedAt);
        Assert.Equal(NeedRequestStatus.Open, f.Duzen.Anlik().NeedRequests[1].Status);
        var olay = Assert.Single(f.Duzen.Olaylar());
        Assert.Equal((AuditEntityTypes.Allocation, id, AuditActions.CloseFailedDelivery, YoneticiId, Simdi), (olay.EntityType, olay.EntityId, olay.Action, olay.ActorId, olay.Timestamp));
        Assert.Equal(
            $"Teslimat tamamlanamadı olarak kapatıldı (tahsis: {id}, kalem: 1, talep: 1, önceki durum: PickedUp). Gerekçe: Araç arızası, ürün bozuldu",
            olay.Description);
        Assert.Equal(["Allocations.TryUpdate", "AuditEvents.Add", "Commit"], f.Duzen.Yazimlar);
    }

    [Fact]
    public void Kapatma_PickedUp_BilgiKaynagiIsteBagliVeVerilirseYazilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);

        f.Tahsis.CloseFailedDelivery(YoneticiId, id, "gerekçe", informationSource: "Gönüllü ile telefon görüşmesi");

        Assert.EndsWith("Bilgi kaynağı: Gönüllü ile telefon görüşmesi", Assert.Single(f.Duzen.Olaylar()).Description);
    }

    [Fact]
    public void Kapatma_AwaitingConfirmation_GerekceOnayVeKaynakVarsa_KapanirVeUcuDeOlayaYazilir_P6()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation);

        var sonuc = f.Tahsis.CloseFailedDelivery(
            YoneticiId, id, "Kurum teslim almadı", recipientReportedNotReceived: true, informationSource: "Kurum yetkilisi telefonla bildirdi");

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(AllocationStatus.DeliveryFailed, f.Durum(id));
        Assert.Null(f.Duzen.Anlik().Deliveries.Single().Value.ConfirmedAt);   // Admin Recipient adına onay vermez (DD-15)
        Assert.Equal(
            $"Teslimat tamamlanamadı olarak kapatıldı (tahsis: {id}, kalem: 1, talep: 1, önceki durum: AwaitingConfirmation). " +
            "Gerekçe: Kurum teslim almadı Kurum teslim almadığını bildirdi: evet. Bilgi kaynağı: Kurum yetkilisi telefonla bildirdi",
            Assert.Single(f.Duzen.Olaylar()).Description);
    }

    [Theory]
    [InlineData("", true, "kaynak", "Reason")]
    [InlineData("gerekçe", false, "kaynak", "RecipientReportedNotReceived")]
    [InlineData("gerekçe", true, "", "InformationSource")]
    [InlineData("gerekçe", true, null, "InformationSource")]
    public void Kapatma_AwaitingConfirmation_EksikZorunluBilgi_ValidationVeAlanAdi_HicbirSeyYazilmaz(
        string gerekce,
        bool onay,
        string? kaynak,
        string alan)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation);

        var sonuc = f.Tahsis.CloseFailedDelivery(YoneticiId, id, gerekce, onay, kaynak);

        Reddedildi(f, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Equal(alan, Assert.Single(sonuc.Error!.FieldErrors).Field);
        Assert.Equal(AllocationStatus.AwaitingConfirmation, f.Durum(id));
    }

    [Fact]
    public void Kapatma_AwaitingConfirmation_UcuDeEksikse_ButunAlanHatalariToplanir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.AwaitingConfirmation);

        var sonuc = f.Tahsis.CloseFailedDelivery(YoneticiId, id, null);

        Assert.Equal(["Reason", "InformationSource", "RecipientReportedNotReceived"], sonuc.Error!.FieldErrors.Select(h => h.Field));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Kapatma_PickedUp_GerekcesizReddedilir_OnayVeKaynakZorunluDegil(string? gerekce)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);

        var sonuc = f.Tahsis.CloseFailedDelivery(YoneticiId, id, gerekce);

        Reddedildi(f, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Equal("Reason", Assert.Single(sonuc.Error!.FieldErrors).Field);
    }

    [Fact]
    public void Kapatma_KaynakUzunlukSiniri_100KarakterKabul_101Reddedilir()
    {
        var f = new FulfillmentFixture();
        var a = f.Tahsisle(AllocationStatus.PickedUp, miktar: 5m);
        var b = f.Tahsisle(AllocationStatus.PickedUp, miktar: 5m);

        Assert.True(f.Tahsis.CloseFailedDelivery(YoneticiId, a, "g", informationSource: new string('k', 100)).IsSuccess);
        var uzun = f.Tahsis.CloseFailedDelivery(YoneticiId, b, "g", informationSource: new string('k', 101));

        Assert.Equal("InformationSource", Assert.Single(uzun.Error!.FieldErrors).Field);
        Assert.Equal(AllocationStatus.PickedUp, f.Durum(b));
        Assert.All(f.Duzen.Olaylar(), o => Assert.True(o.Description.Length <= AuditEventFactory.MaxDescriptionLength));
    }

    [Theory]
    [MemberData(nameof(TakilmaDisiDurumlar))]
    public void Kapatma_PickedUpVeAwaitingDisindakiDurumlar_Reddedilir_DeliveredKapatilamaz(AllocationStatus durum)
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(durum);

        var beklenen = durum == AllocationStatus.Expired ? BusinessErrorCode.Expired : BusinessErrorCode.InvalidState;
        Reddedildi(f, f.Tahsis.CloseFailedDelivery(YoneticiId, id, "g", true, "k").Error, beklenen);
    }

    [Theory]
    [MemberData(nameof(AdminOlmayanRoller))]
    public void Kapatma_AdminOlmayanAktif_PermissionDenied(UserRole rol)
    {
        var f = new FulfillmentFixture(TestData.NewUser(rol, 20, isActive: true));
        var id = f.Tahsisle(AllocationStatus.PickedUp);

        Reddedildi(f, f.Tahsis.CloseFailedDelivery(20, id, "g").Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Kapatma_PasifBulunamayanAktorVeTahsis_Reddedilir()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);

        Reddedildi(f, f.Tahsis.CloseFailedDelivery(PasifYoneticiId, id, "g").Error, BusinessErrorCode.InactiveUser);
        Reddedildi(f, f.Tahsis.CloseFailedDelivery(99, id, "g").Error, BusinessErrorCode.PermissionDenied);
        Reddedildi(f, f.Tahsis.CloseFailedDelivery(YoneticiId, 99, "g").Error, BusinessErrorCode.NotFound);
    }

    [Fact]
    public void Kapatma_IkinciKapatma_InvalidState_DeliveryFailedTerminaldirYenidenAcilmaz()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);
        Assert.True(f.Tahsis.CloseFailedDelivery(YoneticiId, id, "g").IsSuccess);

        var ikinci = f.Tahsis.CloseFailedDelivery(YoneticiId, id, "g");

        Assert.Equal(BusinessErrorCode.InvalidState, ikinci.Error!.Code);
        Assert.Single(f.Duzen.Olaylar());
    }

    [Fact]
    public void Kapatma_DD39_KalemdeTuketilmisKalirStogaDonmez_TalepKarsilanmisSayilmazKapasiteyiYenidenAcar()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);
        var kalemOnce = f.Bagis.GetDonation(FirinId, 1).Value.Items[0];
        var talepOnce = f.Talep.GetNeedRequest(AsevId, 1).Value;
        Assert.Equal((20m, 0m, 0m, 10m), (kalemOnce.Quantities.Active, kalemOnce.Quantities.Delivered, kalemOnce.Quantities.DeliveryFailed, kalemOnce.AvailableQuantity));
        Assert.Equal((20m, 0m), (talepOnce.UnmetQuantity, talepOnce.OpenCapacity));

        f.Tahsis.CloseFailedDelivery(YoneticiId, id, "gerekçe");

        var kalem = f.Bagis.GetDonation(FirinId, 1).Value.Items[0];
        var talep = f.Talep.GetNeedRequest(AsevId, 1).Value;
        Assert.Equal((0m, 0m, 20m, 10m), (kalem.Quantities.Active, kalem.Quantities.Delivered, kalem.Quantities.DeliveryFailed, kalem.AvailableQuantity));  // stok iadesi yok
        Assert.Equal((20m, 20m, NeedRequestStatus.Open), (talep.UnmetQuantity, talep.OpenCapacity, talep.Status));                                            // karşılanmış sayılmaz
    }

    [Fact]
    public void Kapatma_DurumKosulluGuncellemeReddedilirse_Conflict_RollbackVeStoreBusy()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.PickedUp);

        f.Kur(new LostUpdateFactory(f.Duzen.Fabrika, id));
        Assert.Equal(BusinessErrorCode.Conflict, f.Tahsis.CloseFailedDelivery(YoneticiId, id, "g").Error!.Code);
        f.Kur(f.Duzen.Fabrika);

        foreach (var nokta in new[] { "Allocations.TryUpdate", "AuditEvents.Add", "Commit" })
        {
            f.Duzen.HataNoktasi = (nokta, new IOException("disk"));
            Assert.Throws<IOException>(() => f.Tahsis.CloseFailedDelivery(YoneticiId, id, "g"));
            f.Duzen.HataNoktasi = (nokta, new StoreBusyException("teknik"));
            Assert.Equal(BusinessErrorCode.StoreBusy, f.Tahsis.CloseFailedDelivery(YoneticiId, id, "g").Error!.Code);
        }

        Assert.Equal(AllocationStatus.PickedUp, f.Durum(id));
        Assert.Empty(f.Duzen.Olaylar());
    }

    // ====================== Genel ======================

    [Fact]
    public void Servis_APIYuzeyi_ZamanKullaniciGirdisiOlarakAlinmaz_YeniKapatmaIslemiYok()
    {
        var yontemler = typeof(AllocationService)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .ToArray();

        Assert.Equal(
            ["AcceptProposal", "CancelAllocation", "CloseFailedDelivery", "RejectProposal", "ReportDeliveryProblem"],
            yontemler.Select(m => m.Name).Order());
        Assert.DoesNotContain(yontemler.SelectMany(m => m.GetParameters()), p => p.ParameterType == typeof(DateTime) || p.ParameterType == typeof(DateTimeOffset));
        Assert.DoesNotContain(typeof(AllocationService).GetMethods(), m => m.Name.Contains("CloseNeed", StringComparison.Ordinal));
    }

    [Fact]
    public void Yapici_NullBagimliliklarReddedilir()
    {
        var f = new FulfillmentFixture();

        Assert.Throws<ArgumentNullException>(() => new AllocationService(null!, f.Duzen.Saat, f.Sure));
        Assert.Throws<ArgumentNullException>(() => new AllocationService(f.Duzen.Fabrika, null!, f.Sure));
        Assert.Throws<ArgumentNullException>(() => new AllocationService(f.Duzen.Fabrika, f.Duzen.Saat, null!));
    }

    [Fact]
    public void Hatalar_ParolaOzetiVeEpostaIcermez()
    {
        var f = new FulfillmentFixture();
        var id = f.Tahsisle(AllocationStatus.Proposed);
        var hatalar = new[]
        {
            f.Tahsis.AcceptProposal(FirinId, id).Error,
            f.Tahsis.AcceptProposal(99, id).Error,
            f.Tahsis.AcceptProposal(OgrenciMerkeziId, id).Error,
            f.Tahsis.CancelAllocation(YoneticiId, id, "").Error,
            f.Tahsis.CloseFailedDelivery(YoneticiId, id, "g").Error
        };

        Assert.All(hatalar, hata =>
        {
            Assert.DoesNotContain("hash-", hata!.Message);
            Assert.DoesNotContain("@", hata.Message);
            Assert.All(hata.FieldErrors, h => Assert.DoesNotContain("@", h.Message));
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

    /// <summary>Reddedilen işlemin hata kodunu ve hiçbir kalıcı değişiklik (yazım, commit, olay) bırakmadığını doğrular.</summary>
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
