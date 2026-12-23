using System.Reflection;
using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.NeedManagement;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.NeedManagement;

/// <summary>
/// FR-09, FR-10, BR-01, BR-08, BR-15, DD-06, DD-35, DD-39, DD-42 (P-2, P-3): ihtiyaç talebi oluşturma, listeleme ve ayrıntı.
/// Geri alma testleri sahte deponun iş birimi davranışını kullanır; gerçek SQLite atomikliğinin kanıtı değildir (Faz 4).
/// </summary>
[Trait("Depo", "Sahte")]
public class NeedRequestServiceTests
{
    private const int BagisciId = 1;
    private const int AliciId = 2;
    private const int DigerAliciId = 6;
    private const int YoneticiId = 4;

    private static readonly DateTime Simdi = ServiceHarness.Simdi;

    public enum Bozulma
    {
        KategoriYok,
        AdBos,
        AdBosluk,
        MiktarSifir,
        MiktarNegatif,
        AdetKesirli,
        PaketKesirli,
        BirimYok,
        OncelikYok,
        TarihYok,
        SaklamaYok
    }

    public static TheoryData<UserRole> Roller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            veri.Add(rol);
        }

        return veri;
    }

    public static TheoryData<UserRole> TalepOlusturamayanRoller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>().Where(r => r != UserRole.Recipient))
        {
            veri.Add(rol);
        }

        return veri;
    }

    public static TheoryData<UserRole> TalepGoremeyenRoller()
    {
        var veri = new TheoryData<UserRole>();
        veri.Add(UserRole.Donor);
        veri.Add(UserRole.Volunteer);
        return veri;
    }

    // Talep: 20 Adet. Karşılanmamış = Talep − D; açık kapasite = Karşılanmamış − A; F ne karşılanmış sayılır ne kapasiteden düşülür (DD-39).
    public static TheoryData<string, AllocationStatus[], decimal[], decimal, decimal, decimal, decimal, decimal> MiktarSenaryolari() => new()
    {
        { "tahsis yok", [], [], 0m, 0m, 0m, 20m, 20m },
        { "yalnız Proposed 10", [AllocationStatus.Proposed], [10m], 10m, 0m, 0m, 20m, 10m },
        { "yalnız Delivered 5", [AllocationStatus.Delivered], [5m], 0m, 5m, 0m, 15m, 15m },
        { "Delivered 5 + Proposed 10", [AllocationStatus.Delivered, AllocationStatus.Proposed], [5m, 10m], 10m, 5m, 0m, 15m, 5m },
        { "yalnız DeliveryFailed 8 (karşılanmış sayılmaz, kapasiteyi yeniden açar)", [AllocationStatus.DeliveryFailed], [8m], 0m, 0m, 8m, 20m, 20m },
        { "Delivered 12 + DeliveryFailed 8", [AllocationStatus.Delivered, AllocationStatus.DeliveryFailed], [12m, 8m], 0m, 12m, 8m, 8m, 8m },
        { "Delivered 20 (tamamen karşılandı)", [AllocationStatus.Delivered], [20m], 0m, 20m, 0m, 0m, 0m },
        { "serbest bırakan durumlar 5'er", [AllocationStatus.Rejected, AllocationStatus.Cancelled, AllocationStatus.Expired], [5m, 5m, 5m], 0m, 0m, 0m, 20m, 20m },
        { "beş aktif durum 4'er", [AllocationStatus.Proposed, AllocationStatus.Accepted, AllocationStatus.Assigned, AllocationStatus.PickedUp, AllocationStatus.AwaitingConfirmation], [4m, 4m, 4m, 4m, 4m], 20m, 0m, 0m, 20m, 0m },
        { "Delivered 5 + DeliveryFailed 5 + Accepted 10", [AllocationStatus.Delivered, AllocationStatus.DeliveryFailed, AllocationStatus.Accepted], [5m, 5m, 10m], 10m, 5m, 5m, 15m, 5m }
    };

    // ---------- Oluşturma: başarı ----------

    [Fact]
    public void CreateNeedRequest_Gecerli_TalepVeTekOlayKaliciOlur_GorunumHesaplanir()
    {
        var ortam = new Ortam();
        var once = ortam.Duzen.Anlik();

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, Gecerli());

        Assert.True(sonuc.IsSuccess);
        var gorunum = sonuc.Value;
        Assert.Equal((1, AliciId, Simdi), (gorunum.Id, gorunum.RecipientId, gorunum.CreatedAt));
        Assert.Equal(DateTimeKind.Utc, gorunum.CreatedAt.Kind);
        Assert.Equal(NeedRequestStatus.Open, gorunum.Status);
        Assert.Equal(("Ekmek", FoodCategory.BakeryGoods, Unit.Adet, Priority.High, StorageCondition.Ambient),
            (gorunum.ProductName, gorunum.Category, gorunum.Unit, gorunum.Priority, gorunum.AcceptedStorageCondition));
        Assert.Equal(Simdi.AddDays(3), gorunum.RequiredBy);
        Assert.Equal(new NeedQuantities(20m, 0m, 0m, 0m, 0m), gorunum.Quantities);
        Assert.Equal((20m, 20m), (gorunum.UnmetQuantity, gorunum.OpenCapacity));

        var kayit = Assert.Single(ortam.Duzen.Anlik().NeedRequests.Values);
        Assert.Equal((1, AliciId, NeedRequestStatus.Open), (kayit.Id, kayit.RecipientId, kayit.Status));
        Assert.Equal(once.Users.OrderBy(k => k.Key), ortam.Duzen.Anlik().Users.OrderBy(k => k.Key));
    }

    [Fact]
    public void CreateNeedRequest_AuditEventi_GercekKimliklerVeSabitSablonlaYazilir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(DigerAliciId);

        ortam.Servis.CreateNeedRequest(AliciId, Gecerli());

        var olay = Assert.Single(ortam.Duzen.Olaylar());
        Assert.Equal(AuditEntityTypes.NeedRequest, olay.EntityType);
        Assert.Equal(2, olay.EntityId);
        Assert.Equal(AuditActions.Create, olay.Action);
        Assert.Equal(AliciId, olay.ActorId);
        Assert.Equal(Simdi, olay.Timestamp);
        Assert.Equal(DateTimeKind.Utc, olay.Timestamp.Kind);
        Assert.Equal("İhtiyaç talebi oluşturuldu.", olay.Description);
    }

    [Fact]
    public void CreateNeedRequest_TekWriteUow_TalepOlayVeTekCommitSirasiyla_UowKapanir()
    {
        var ortam = new Ortam();

        ortam.Servis.CreateNeedRequest(AliciId, Gecerli());

        Assert.Equal(["NeedRequests.Add", "AuditEvents.Add", "Commit"], ortam.Duzen.Yazimlar);
        var (mod, isBirimi) = Assert.Single(ortam.Duzen.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Write, mod);
        Assert.Equal(1, ortam.Duzen.Commits);
        ServiceHarness.IsBirimiKapali(isBirimi);
    }

    [Fact]
    public void CreateNeedRequest_KgOndalikliMiktarVeFarkliOncelikler_KabulEdilir_TekrarEdenTalepAyriKayitOlur()
    {
        var ortam = new Ortam();

        var birinci = ortam.Servis.CreateNeedRequest(AliciId, Gecerli() with { Unit = Unit.Kg, RequestedQuantity = 2.5m, Priority = Priority.Low });
        var ikinci = ortam.Servis.CreateNeedRequest(AliciId, Gecerli() with { Unit = Unit.Kg, RequestedQuantity = 2.5m, Priority = Priority.Low });

        Assert.Equal((1, 2), (birinci.Value.Id, ikinci.Value.Id));
        Assert.Equal(2.5m, birinci.Value.UnmetQuantity);
        Assert.Equal(2, ortam.Duzen.Olaylar().Count);
        Assert.Equal([1, 2], ortam.Duzen.Olaylar().Select(o => o.EntityId));
    }

    [Fact]
    public void CreateNeedRequest_DecimalSinirindakiMiktar_KabulEdilirVeNegatifDegerUretilmez()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, Gecerli() with { Unit = Unit.Kg, RequestedQuantity = decimal.MaxValue });

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(decimal.MaxValue, sonuc.Value.OpenCapacity);
    }

    // ---------- Oluşturma: yetki ----------

    [Theory]
    [MemberData(nameof(TalepOlusturamayanRoller))]
    public void CreateNeedRequest_AliciOlmayanAktif_PermissionDenied_HicbirSeyYazilmaz(UserRole rol)
    {
        var ortam = new Ortam(TestData.NewUser(rol, 7, isActive: true));

        var sonuc = ortam.Servis.CreateNeedRequest(7, Gecerli());

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void CreateNeedRequest_PasifAlici_InactiveUser_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam(TestData.NewRecipient(7, isActive: false));

        var sonuc = ortam.Servis.CreateNeedRequest(7, Gecerli());

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.InactiveUser);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(0)]
    [InlineData(-1)]
    public void CreateNeedRequest_BulunamayanAktor_PermissionDenied(int aktorId)
    {
        var ortam = new Ortam();

        Reddedildi(ortam, ortam.Servis.CreateNeedRequest(aktorId, Gecerli()).Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void CreateNeedRequest_YetkisizAktorunGecersizGirdisi_DogrulamaHatasiDegilYetkiHatasiAlir()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateNeedRequest(BagisciId, Gecerli() with { Category = null });

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.PermissionDenied);
        Assert.Empty(sonuc.Error!.FieldErrors);
    }

    [Fact]
    public void CreateNeedRequest_Aktor_GirisKumesiyleDegilDepodanYenidenYuklenir()
    {
        var ortam = new Ortam();
        Assert.True(ortam.Servis.CreateNeedRequest(AliciId, Gecerli()).IsSuccess);
        ortam.Duzen.Hazirla(uow =>
        {
            var alici = uow.Users.GetById(AliciId)!;
            alici.Deactivate();
            uow.Users.Update(alici);
        });

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, Gecerli());

        Assert.Equal(BusinessErrorCode.InactiveUser, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Single(ortam.Duzen.Anlik().NeedRequests);
        Assert.Single(ortam.Duzen.Olaylar());
    }

    // ---------- Oluşturma: doğrulama ----------

    [Theory]
    [InlineData(Bozulma.KategoriYok, "Category")]
    [InlineData(Bozulma.AdBos, "ProductName")]
    [InlineData(Bozulma.AdBosluk, "ProductName")]
    [InlineData(Bozulma.MiktarSifir, "RequestedQuantity")]
    [InlineData(Bozulma.MiktarNegatif, "RequestedQuantity")]
    [InlineData(Bozulma.AdetKesirli, "RequestedQuantity")]
    [InlineData(Bozulma.PaketKesirli, "RequestedQuantity")]
    [InlineData(Bozulma.BirimYok, "Unit")]
    [InlineData(Bozulma.OncelikYok, "Priority")]
    [InlineData(Bozulma.TarihYok, "RequiredBy")]
    [InlineData(Bozulma.SaklamaYok, "AcceptedStorageCondition")]
    public void CreateNeedRequest_GecersizAlan_Validation_AlanHatasiGelir_HicbirSeyYazilmaz(Bozulma bozulma, string alan)
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, Bozuk(bozulma));

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Contains(sonuc.Error!.FieldErrors, h => h.Field == alan);
        Assert.All(sonuc.Error.FieldErrors, h => Assert.False(string.IsNullOrWhiteSpace(h.Message)));
    }

    [Fact]
    public void CreateNeedRequest_BirdenCokHata_ButunAlanHatalariToplanir()
    {
        var ortam = new Ortam();
        var girdi = new NeedRequestInput(null, " ", 0m, null, null, null, null);

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, girdi);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Equal(
            ["Category", "ProductName", "RequestedQuantity", "Unit", "Priority", "RequiredBy", "AcceptedStorageCondition"],
            sonuc.Error!.FieldErrors.Select(h => h.Field));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void CreateNeedRequest_RequiredBySiniri_P2_TamAnVeBirTickOncesiReddedilir_BirTickSonrasiKabulEdilir(long tickFarki, bool gecerli)
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, Gecerli() with { RequiredBy = Simdi.AddTicks(tickFarki) });

        if (gecerli)
        {
            Assert.True(sonuc.IsSuccess);
            return;
        }

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        var hata = Assert.Single(sonuc.Error!.FieldErrors);
        Assert.Equal("RequiredBy", hata.Field);
    }

    [Theory]
    [InlineData(DateTimeKind.Local, 3)]
    [InlineData(DateTimeKind.Unspecified, 3)]
    [InlineData(DateTimeKind.Local, -1)]
    [InlineData(DateTimeKind.Unspecified, -1)]
    public void CreateNeedRequest_UtcOlmayanRequiredBy_DonusturulmedenVeGecmisKuraliUygulanmadanTekHataIleReddedilir(DateTimeKind tur, int gunFarki)
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, Gecerli() with { RequiredBy = DateTime.SpecifyKind(Simdi.AddDays(gunFarki), tur) });

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        var hata = Assert.Single(sonuc.Error!.FieldErrors);
        Assert.Equal("RequiredBy", hata.Field);
    }

    [Fact]
    public void CreateNeedRequest_NullGirdi_ProgramlamaHatasiOlarakIstisna()
    {
        var ortam = new Ortam();

        Assert.Throws<ArgumentNullException>(() => ortam.Servis.CreateNeedRequest(AliciId, null!));
        Assert.Empty(ortam.Duzen.Anlik().NeedRequests);
    }

    [Fact]
    public void CreateNeedRequest_SaatiTekKezOkur()
    {
        var ortam = new Ortam();
        ortam.Duzen.Saat.AutoAdvanceAmount = TimeSpan.FromMinutes(1);

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, Gecerli());

        Assert.Equal(1, ortam.Duzen.Saat.GetUtcNowCallCount);
        Assert.Equal(Simdi, sonuc.Value.CreatedAt);
        Assert.Equal(Simdi, Assert.Single(ortam.Duzen.Olaylar()).Timestamp);
    }

    // ---------- Oluşturma: atomiklik, StoreBusy, istisnalar ----------

    [Theory]
    [InlineData("NeedRequests.Add")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void CreateNeedRequest_YazmaHatasi_IstisnaYayilir_TalepVeOlayKaliciOlmaz_KilitBirakilir(string nokta)
    {
        var ortam = new Ortam();
        var hata = new IOException("disk hatası");
        ortam.Duzen.HataNoktasi = (nokta, hata);

        var yakalanan = Assert.Throws<IOException>(() => ortam.Servis.CreateNeedRequest(AliciId, Gecerli()));

        Assert.Same(hata, yakalanan);
        Assert.Empty(ortam.Duzen.Anlik().NeedRequests);
        Assert.Empty(ortam.Duzen.Olaylar());
        Assert.Equal(0, ortam.Duzen.Commits);
        ServiceHarness.IsBirimiKapali(Assert.Single(ortam.Duzen.Fabrika.Acilanlar).IsBirimi);

        ortam.Duzen.HataNoktasi = null;
        Assert.Equal(1, ortam.Servis.CreateNeedRequest(AliciId, Gecerli()).Value.Id);
        Assert.Single(ortam.Duzen.Anlik().NeedRequests);
        Assert.Single(ortam.Duzen.Olaylar());
    }

    [Fact]
    public void CreateNeedRequest_YazmaKilidiAlinamazsa_StoreBusy_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam();
        using var mesgulEden = ortam.Duzen.IcFabrika.Begin(UnitOfWorkMode.Write);

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, Gecerli());

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Empty(ortam.Duzen.Anlik().NeedRequests);
    }

    [Theory]
    [InlineData("NeedRequests.Add")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void CreateNeedRequest_YazmaSirasindaStoreBusy_SonucaCevrilir_TeknikMetinSizmaz_HicbirSeyKaliciOlmaz(string nokta)
    {
        const string teknikMetin = "teknik-ayrinti: database is locked";
        var ortam = new Ortam();
        ortam.Duzen.HataNoktasi = (nokta, new StoreBusyException(teknikMetin));

        var sonuc = ortam.Servis.CreateNeedRequest(AliciId, Gecerli());

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain(teknikMetin, sonuc.Error.Message);
        Assert.Empty(ortam.Duzen.Anlik().NeedRequests);
        Assert.Empty(ortam.Duzen.Olaylar());
    }

    [Fact]
    public void CreateNeedRequest_BeklenmeyenDepoIstisnasi_Yutulmaz()
    {
        var ortam = new Ortam();
        var hata = new IOException("disk hatası");
        ortam.Duzen.Fabrika.BeginHatasi = hata;

        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.CreateNeedRequest(AliciId, Gecerli())));
    }

    // ---------- Listeleme ve ayrıntı: yetki ve kapsam ----------

    [Fact]
    public void ListNeedRequests_AliciYalnizcaKendiTaleplerini_AdminHepsini_KimlikSirasiylaGorur_KapaliTalepDahil()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId);
        ortam.Duzen.SeedNeed(DigerAliciId);
        ortam.Duzen.SeedNeed(AliciId, closed: true);

        var alici = ortam.Servis.ListNeedRequests(AliciId).Value;
        var diger = ortam.Servis.ListNeedRequests(DigerAliciId).Value;
        var yonetici = ortam.Servis.ListNeedRequests(YoneticiId).Value;

        Assert.Equal([1, 3], alici.Select(t => t.Id));
        Assert.Equal([NeedRequestStatus.Open, NeedRequestStatus.Closed], alici.Select(t => t.Status));
        Assert.Equal([2], diger.Select(t => t.Id));
        Assert.Equal([1, 2, 3], yonetici.Select(t => t.Id));
        Assert.All(alici, t => Assert.Equal(AliciId, t.RecipientId));
    }

    [Fact]
    public void ListNeedRequests_TalebiOlmayanAlici_BosListe()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.ListNeedRequests(AliciId);

        Assert.True(sonuc.IsSuccess);
        Assert.Empty(sonuc.Value);
    }

    [Theory]
    [MemberData(nameof(TalepGoremeyenRoller))]
    public void ListVeGet_TalepGoruntulemeIzniOlmayanRol_PermissionDenied(UserRole rol)
    {
        var ortam = new Ortam(TestData.NewUser(rol, 7, isActive: true));
        ortam.Duzen.SeedNeed(AliciId);

        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Servis.ListNeedRequests(7).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Servis.GetNeedRequest(7, 1).Error!.Code);
    }

    [Theory]
    [MemberData(nameof(Roller))]
    public void ListVeGet_PasifAktor_InactiveUser(UserRole rol)
    {
        var ortam = new Ortam(TestData.NewUser(rol, 7, isActive: false));
        ortam.Duzen.SeedNeed(AliciId);

        Assert.Equal(BusinessErrorCode.InactiveUser, ortam.Servis.ListNeedRequests(7).Error!.Code);
        Assert.Equal(BusinessErrorCode.InactiveUser, ortam.Servis.GetNeedRequest(7, 1).Error!.Code);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(0)]
    public void ListVeGet_BulunamayanAktor_PermissionDenied(int aktorId)
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId);

        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Servis.ListNeedRequests(aktorId).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Servis.GetNeedRequest(aktorId, 1).Error!.Code);
    }

    [Fact]
    public void GetNeedRequest_KendiTalebi_Gorunur_BaskasininTalebiNotOwner_AdminHerTalebiGorur()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(DigerAliciId);

        var sahip = ortam.Servis.GetNeedRequest(DigerAliciId, 1);
        var baska = ortam.Servis.GetNeedRequest(AliciId, 1);
        var yonetici = ortam.Servis.GetNeedRequest(YoneticiId, 1);

        Assert.True(sahip.IsSuccess);
        Assert.Equal(BusinessErrorCode.NotOwner, baska.Error!.Code);
        Assert.True(yonetici.IsSuccess);
        Assert.Equal(DigerAliciId, yonetici.Value.RecipientId);
    }

    [Theory]
    [InlineData(AliciId)]
    [InlineData(YoneticiId)]
    public void GetNeedRequest_BulunamayanTalep_NotFound(int aktorId)
    {
        var ortam = new Ortam();

        Assert.Equal(BusinessErrorCode.NotFound, ortam.Servis.GetNeedRequest(aktorId, 99).Error!.Code);
    }

    [Fact]
    public void GetNeedRequest_KapaliTalep_DurumuVeMiktarlariylaGorunur()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId, closed: true);
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, 1, 1, 20m);

        var gorunum = ortam.Servis.GetNeedRequest(AliciId, 1).Value;

        Assert.Equal(NeedRequestStatus.Closed, gorunum.Status);
        Assert.Equal((0m, 0m), (gorunum.UnmetQuantity, gorunum.OpenCapacity));
    }

    [Fact]
    public void ListeVeAyrinti_SalitOkunurdur_ReadUowKullanir_HicbirSeyYazmaz_VeriDegismez()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId);
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 1, 10m);
        var once = ortam.Duzen.Anlik();
        ortam.Duzen.Saat.AutoAdvanceAmount = TimeSpan.FromMinutes(1);

        ortam.Servis.ListNeedRequests(AliciId);
        ortam.Servis.ListNeedRequests(YoneticiId);
        ortam.Servis.GetNeedRequest(AliciId, 1);
        ortam.Servis.GetNeedRequest(AliciId, 99);

        Assert.Equal(4, ortam.Duzen.Fabrika.Acilanlar.Count);
        Assert.All(ortam.Duzen.Fabrika.Acilanlar, a =>
        {
            Assert.Equal(UnitOfWorkMode.Read, a.Mod);
            ServiceHarness.IsBirimiKapali(a.IsBirimi);
        });
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Equal(0, ortam.Duzen.Commits);
        var sonra = ortam.Duzen.Anlik();
        Assert.Equal(once.NeedRequests.OrderBy(k => k.Key), sonra.NeedRequests.OrderBy(k => k.Key));
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), sonra.Allocations.OrderBy(k => k.Key));
        Assert.Empty(sonra.AuditEvents);
    }

    [Fact]
    public void ListVeGet_StoreBusy_SonucaCevrilir_BeklenmeyenIstisnaYutulmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.Fabrika.BeginHatasi = new StoreBusyException("teknik-ayrinti");

        var liste = ortam.Servis.ListNeedRequests(AliciId);
        var ayrinti = ortam.Servis.GetNeedRequest(AliciId, 1);

        Assert.Equal(BusinessErrorCode.StoreBusy, liste.Error!.Code);
        Assert.Equal(BusinessErrorCode.StoreBusy, ayrinti.Error!.Code);
        Assert.DoesNotContain("teknik-ayrinti", liste.Error.Message + ayrinti.Error.Message);

        var hata = new IOException("disk hatası");
        ortam.Duzen.Fabrika.BeginHatasi = hata;
        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.ListNeedRequests(AliciId)));
        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.GetNeedRequest(AliciId, 1)));
    }

    // ---------- Miktar hesapları (QuantityLedger, DD-06, DD-39) ----------

    [Theory]
    [MemberData(nameof(MiktarSenaryolari))]
    public void Miktar_ListeVeAyrinti_AyniDegerleriVerir_QuantityLedgerVeDD39ile(
        string ad,
        AllocationStatus[] durumlar,
        decimal[] miktarlar,
        decimal aktif,
        decimal teslim,
        decimal basarisiz,
        decimal karsilanmamis,
        decimal acikKapasite)
    {
        Assert.False(string.IsNullOrEmpty(ad));
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId, 20m);
        for (var i = 0; i < durumlar.Length; i++)
        {
            ortam.Duzen.SeedAllocation(durumlar[i], donationItemId: 1, needRequestId: 1, miktarlar[i]);
        }

        var ayrinti = ortam.Servis.GetNeedRequest(AliciId, 1).Value;
        var liste = Assert.Single(ortam.Servis.ListNeedRequests(AliciId).Value);

        foreach (var gorunum in new[] { ayrinti, liste })
        {
            Assert.Equal(new NeedQuantities(20m, aktif, teslim, basarisiz, 0m), gorunum.Quantities);
            Assert.Equal(karsilanmamis, gorunum.UnmetQuantity);
            Assert.Equal(acikKapasite, gorunum.OpenCapacity);
            Assert.True(gorunum.UnmetQuantity >= 0 && gorunum.OpenCapacity >= 0);
        }
    }

    [Fact]
    public void Miktar_BaskaTalebeAitTahsisler_Sayilmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId, 20m);
        ortam.Duzen.SeedNeed(DigerAliciId, 50m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, 1, 2, 40m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 1, 5m);

        var birinci = ortam.Servis.GetNeedRequest(AliciId, 1).Value;
        var ikinci = ortam.Servis.GetNeedRequest(DigerAliciId, 2).Value;

        Assert.Equal(new NeedQuantities(20m, 5m, 0m, 0m, 0m), birinci.Quantities);
        Assert.Equal(new NeedQuantities(50m, 0m, 40m, 0m, 0m), ikinci.Quantities);
    }

    [Fact]
    public void Miktar_TeslimTalebiAsiyor_IstisnaVerir_NegatifKarsilanmamisGosterilmez()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId, 20m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, 1, 1, 25m);

        Assert.Throws<QuantityInvariantException>(() => ortam.Servis.ListNeedRequests(AliciId));
        Assert.Throws<QuantityInvariantException>(() => ortam.Servis.GetNeedRequest(AliciId, 1));
        Assert.Empty(ortam.Duzen.Yazimlar);
    }

    [Fact]
    public void Miktar_RezervasyonAcikKapasiteyiAsiyor_BR08Ihlali_IstisnaVerir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId, 20m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, 1, 1, 15m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 2, 1, 10m);

        Assert.Throws<QuantityInvariantException>(() => ortam.Servis.GetNeedRequest(AliciId, 1));
    }

    [Fact]
    public void Miktar_DecimalTasmasi_SessizceYutulmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId, decimal.MaxValue);
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 1, decimal.MaxValue);
        ortam.Duzen.SeedAllocation(AllocationStatus.Accepted, 2, 1, decimal.MaxValue);

        Assert.Throws<OverflowException>(() => ortam.Servis.GetNeedRequest(AliciId, 1));
    }

    // ---------- Sınırlar ----------

    [Fact]
    public void Servis_DD14Geregi_KullaniciyaAcikElleKapatmaIslevi_Sunmaz()
    {
        // DD-14, DD-35, FR-10: talep, teslim onayıyla birlikte otomatik kapanır (F3-7); elle kapatma tanımlanmamıştır
        // ve talebi kapatmaya yetkilendiren bir Permission yoktur.
        var yontemler = typeof(NeedRequestService)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(m => m.Name)
            .Order();

        Assert.Equal(["CreateNeedRequest", "GetNeedRequest", "ListNeedRequests"], yontemler);
    }

    [Fact]
    public void Gorunumler_EntitiesNesnesiVeParolaOzetiDisariVermez_ListeDegistirilemez()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedNeed(AliciId);
        var liste = ortam.Servis.ListNeedRequests(AliciId).Value;

        var tipler = typeof(NeedRequestView).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.PropertyType);

        Assert.DoesNotContain(tipler, t => typeof(User).IsAssignableFrom(t) || t == typeof(NeedRequest) || t == typeof(Allocation));
        Assert.True(Assert.IsAssignableFrom<ICollection<NeedRequestView>>(liste).IsReadOnly);
    }

    [Fact]
    public void Hatalar_ParolaOzetiVeEpostaIcermez()
    {
        var ortam = new Ortam();
        var hatalar = new List<BusinessError?>
        {
            ortam.Servis.CreateNeedRequest(BagisciId, Gecerli()).Error,
            ortam.Servis.CreateNeedRequest(99, Gecerli()).Error,
            ortam.Servis.CreateNeedRequest(AliciId, Bozuk(Bozulma.AdBos)).Error,
            ortam.Servis.GetNeedRequest(AliciId, 99).Error,
            ortam.Servis.ListNeedRequests(BagisciId).Error
        };

        Assert.All(hatalar, hata =>
        {
            var metinler = hata!.FieldErrors.Select(a => a.Message).Append(hata.Message);
            Assert.All(metinler, metin =>
            {
                Assert.DoesNotContain("hash-", metin);
                Assert.DoesNotContain("@", metin);
                Assert.DoesNotContain("example.com", metin);
            });
        });
    }

    // ---------- Yardımcılar ----------

    private static NeedRequestInput Gecerli() => new(
        FoodCategory.BakeryGoods,
        "Ekmek",
        20m,
        Unit.Adet,
        Priority.High,
        Simdi.AddDays(3),
        StorageCondition.Ambient);

    private static NeedRequestInput Bozuk(Bozulma bozulma) => bozulma switch
    {
        Bozulma.KategoriYok => Gecerli() with { Category = null },
        Bozulma.AdBos => Gecerli() with { ProductName = "" },
        Bozulma.AdBosluk => Gecerli() with { ProductName = "   " },
        Bozulma.MiktarSifir => Gecerli() with { RequestedQuantity = 0m },
        Bozulma.MiktarNegatif => Gecerli() with { RequestedQuantity = -5m },
        Bozulma.AdetKesirli => Gecerli() with { Unit = Unit.Adet, RequestedQuantity = 2.5m },
        Bozulma.PaketKesirli => Gecerli() with { Unit = Unit.Paket, RequestedQuantity = 0.5m },
        Bozulma.BirimYok => Gecerli() with { Unit = null },
        Bozulma.OncelikYok => Gecerli() with { Priority = null },
        Bozulma.TarihYok => Gecerli() with { RequiredBy = null },
        Bozulma.SaklamaYok => Gecerli() with { AcceptedStorageCondition = null },
        _ => throw new ArgumentOutOfRangeException(nameof(bozulma))
    };

    private static void Reddedildi(Ortam ortam, BusinessError? hata, BusinessErrorCode kod)
    {
        Assert.NotNull(hata);
        Assert.Equal(kod, hata.Code);
        Assert.False(string.IsNullOrWhiteSpace(hata.Message));
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Equal(0, ortam.Duzen.Commits);
        Assert.Empty(ortam.Duzen.Anlik().NeedRequests);
        Assert.Empty(ortam.Duzen.Olaylar());
    }

    private sealed class Ortam
    {
        public Ortam(params User[] ekKullanicilar)
        {
            User[] kullanicilar = ekKullanicilar.Length > 0
                ? ekKullanicilar
                :
                [
                    TestData.NewDonor(BagisciId),
                    TestData.NewRecipient(AliciId),
                    TestData.NewRecipient(DigerAliciId),
                    TestData.NewVolunteer(3),
                    TestData.NewAdmin(YoneticiId)
                ];
            Duzen = new ServiceHarness(kullanicilar);

            // Tahsislerin kalemleri (kimlik 1 ve 2) kayıtlı bir bağışta bulunur; gerçek veri tabanında yabancı anahtar bunu zorunlu kılar.
            Duzen.SeedDonation(BagisciId, 2);
            Servis = new NeedRequestService(Duzen.Fabrika, Duzen.Saat);
        }

        public ServiceHarness Duzen { get; }

        public NeedRequestService Servis { get; }
    }
}
