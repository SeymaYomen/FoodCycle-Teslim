using System.Reflection;
using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.DonationManagement;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.DonationManagement;

/// <summary>
/// FR-05…FR-08, BR-01…BR-03, BR-14, BR-15, DD-23, DD-28, DD-30, DD-34, DD-39, DD-42 (P-3): bağış oluşturma, listeleme ve ayrıntı.
/// Geri alma testleri sahte deponun iş birimi davranışını kullanır; gerçek SQLite atomikliğinin kanıtı değildir (Faz 4).
/// </summary>
[Trait("Depo", "Sahte")]
public class DonationServiceTests
{
    private const int BagisciId = 1;
    private const int DigerBagisciId = 5;
    private const int AliciId = 2;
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
        SaklamaYok,
        ZamanlarYok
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

    public static TheoryData<UserRole> BagisOlusturamayanRoller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>().Where(r => r != UserRole.Donor))
        {
            veri.Add(rol);
        }

        return veri;
    }

    public static TheoryData<UserRole> BagisGoremeyenRoller()
    {
        var veri = new TheoryData<UserRole>();
        veri.Add(UserRole.Recipient);
        veri.Add(UserRole.Volunteer);
        return veri;
    }

    // Aktif/tamamlanmış/teslim/başarısız/kalan değerleri DD-39 (Kalan = Toplam − A − D − F) ve DD-23 karar tablosuna göre elle hesaplanmıştır.
    // Kalem: 30 Adet, tarihleri gelecekte. Tahsis durumları ve miktarları aynı sırayla verilir.
    public static TheoryData<string, AllocationStatus[], decimal[], decimal, decimal, decimal, decimal, DonationDisplayStatus> StokSenaryolari() => new()
    {
        { "tahsis yok", [], [], 0m, 0m, 0m, 30m, DonationDisplayStatus.Open },
        { "yalnız Proposed 10", [AllocationStatus.Proposed], [10m], 10m, 0m, 0m, 20m, DonationDisplayStatus.InProgress },
        { "beş aktif durum 6'şar", [AllocationStatus.Proposed, AllocationStatus.Accepted, AllocationStatus.Assigned, AllocationStatus.PickedUp, AllocationStatus.AwaitingConfirmation], [6m, 6m, 6m, 6m, 6m], 30m, 0m, 0m, 0m, DonationDisplayStatus.InProgress },
        { "Delivered 10 (kısmi teslim)", [AllocationStatus.Delivered], [10m], 0m, 10m, 0m, 20m, DonationDisplayStatus.PartiallyDelivered },
        { "Delivered 30 (tamamı)", [AllocationStatus.Delivered], [30m], 0m, 30m, 0m, 0m, DonationDisplayStatus.Completed },
        { "Delivered 20 + DeliveryFailed 10", [AllocationStatus.Delivered, AllocationStatus.DeliveryFailed], [20m, 10m], 0m, 20m, 10m, 0m, DonationDisplayStatus.Closed },
        { "yalnız DeliveryFailed 10 (stok iadesi yok)", [AllocationStatus.DeliveryFailed], [10m], 0m, 0m, 10m, 20m, DonationDisplayStatus.Open },
        { "yalnız DeliveryFailed 30", [AllocationStatus.DeliveryFailed], [30m], 0m, 0m, 30m, 0m, DonationDisplayStatus.Closed },
        { "serbest bırakan durumlar 10'ar", [AllocationStatus.Rejected, AllocationStatus.Cancelled, AllocationStatus.Expired], [10m, 10m, 10m], 0m, 0m, 0m, 30m, DonationDisplayStatus.Open },
        { "Delivered 10 + Proposed 20 (aktif önceliklidir)", [AllocationStatus.Delivered, AllocationStatus.Proposed], [10m, 20m], 20m, 10m, 0m, 0m, DonationDisplayStatus.InProgress },
        { "Delivered 10 + DeliveryFailed 20", [AllocationStatus.Delivered, AllocationStatus.DeliveryFailed], [10m, 20m], 0m, 10m, 20m, 0m, DonationDisplayStatus.Closed },
        { "Delivered 10 + Rejected 20", [AllocationStatus.Delivered, AllocationStatus.Rejected], [10m, 20m], 0m, 10m, 0m, 20m, DonationDisplayStatus.PartiallyDelivered }
    };

    // ---------- Oluşturma: başarı ----------

    [Fact]
    public void CreateDonation_GecerliTekKalem_BagisKalemVeTekOlayKaliciOlur()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli()]);

        Assert.True(sonuc.IsSuccess);
        var gorunum = sonuc.Value;
        Assert.Equal(1, gorunum.Id);
        Assert.Equal(BagisciId, gorunum.DonorId);
        Assert.Equal(Simdi, gorunum.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, gorunum.CreatedAt.Kind);
        Assert.Equal(DonationDisplayStatus.Open, gorunum.DisplayStatus);
        var kalem = Assert.Single(gorunum.Items);
        Assert.Equal(1, kalem.Id);
        Assert.Equal(("Ekmek", FoodCategory.BakeryGoods, Unit.Adet, StorageCondition.Ambient), (kalem.ProductName, kalem.Category, kalem.Unit, kalem.StorageCondition));
        Assert.Equal(30m, kalem.TotalQuantity);
        Assert.Equal(new ItemQuantities(30m, 0m, 0m, 0m, 0m), kalem.Quantities);
        Assert.Equal(30m, kalem.AvailableQuantity);

        var kayit = Assert.Single(ortam.Duzen.Anlik().Donations.Values);
        Assert.Equal((1, BagisciId, Simdi), (kayit.Id, kayit.DonorId, kayit.CreatedAt));
        Assert.Equal(1, Assert.Single(kayit.Items).DonationId);
    }

    [Fact]
    public void CreateDonation_AuditEventi_GercekKimliklerVeSabitSablonlaYazilir()
    {
        var ortam = new Ortam();

        ortam.Servis.CreateDonation(BagisciId, [Gecerli(), Gecerli()]);

        var olay = Assert.Single(ortam.Duzen.Olaylar());
        Assert.Equal(AuditEntityTypes.Donation, olay.EntityType);
        Assert.Equal(1, olay.EntityId);
        Assert.Equal(AuditActions.Create, olay.Action);
        Assert.Equal(BagisciId, olay.ActorId);
        Assert.Equal(Simdi, olay.Timestamp);
        Assert.Equal(DateTimeKind.Utc, olay.Timestamp.Kind);
        Assert.Equal("Bağış oluşturuldu (kalem sayısı: 2).", olay.Description);
    }

    [Fact]
    public void CreateDonation_TekWriteUow_BagisOlayVeTekCommitSirasiyla_UowKapanir()
    {
        var ortam = new Ortam();

        ortam.Servis.CreateDonation(BagisciId, [Gecerli()]);

        Assert.Equal(["Donations.Add", "AuditEvents.Add", "Commit"], ortam.Duzen.Yazimlar);
        var (mod, isBirimi) = Assert.Single(ortam.Duzen.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Write, mod);
        Assert.Equal(1, ortam.Duzen.Commits);
        ServiceHarness.IsBirimiKapali(isBirimi);
    }

    [Fact]
    public void CreateDonation_CokKalemli_FarkliBirimVeKategoriler_HepsiAyniBagisaBagli()
    {
        var ortam = new Ortam();
        var sut = Gecerli() with
        {
            Category = FoodCategory.DairyProducts,
            ProductName = "Süt",
            TotalQuantity = 12.5m,
            Unit = Unit.Kg,
            StorageCondition = StorageCondition.Chilled,
            IsShelfStable = false
        };
        var paket = Gecerli() with { Category = FoodCategory.PackagedGoods, ProductName = "Makarna", TotalQuantity = 8m, Unit = Unit.Paket, ExpiryAt = Simdi.AddDays(90), DeliveryDeadline = null };

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli(), sut, paket]);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal([1, 2, 3], sonuc.Value.Items.Select(k => k.Id));
        Assert.Equal([30m, 12.5m, 8m], sonuc.Value.Items.Select(k => k.TotalQuantity));
        Assert.Equal([Unit.Adet, Unit.Kg, Unit.Paket], sonuc.Value.Items.Select(k => k.Unit));
        var kayit = Assert.Single(ortam.Duzen.Anlik().Donations.Values);
        Assert.All(kayit.Items, kalem => Assert.Equal(kayit.Id, kalem.DonationId));
        Assert.Equal("Bağış oluşturuldu (kalem sayısı: 3).", Assert.Single(ortam.Duzen.Olaylar()).Description);
    }

    [Fact]
    public void CreateDonation_AyniIcerikliKalemlerVeAyniBagisTekrari_AyriKayitlarOlarakKabulEdilir()
    {
        // Ürün eşitliği eşleştirmede değerlendirilir (DD-22, DD-34); oluşturma yinelemeyi engellemez ve tekrar deneme çift kayıt üretir.
        var ortam = new Ortam();

        var birinci = ortam.Servis.CreateDonation(BagisciId, [Gecerli(), Gecerli()]);
        var ikinci = ortam.Servis.CreateDonation(BagisciId, [Gecerli(), Gecerli()]);

        Assert.Equal([1, 2], birinci.Value.Items.Select(k => k.Id));
        Assert.Equal([3, 4], ikinci.Value.Items.Select(k => k.Id));
        Assert.Equal([1, 2], ortam.Duzen.Anlik().Donations.Keys.Order());
        Assert.Equal(2, ortam.Duzen.Olaylar().Count);
    }

    [Fact]
    public void CreateDonation_ButunKaliciKimliklerPozitiftir_OlayKimligiYeniBagisinKimligidir()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(DigerBagisciId, 2);

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli()]);

        Assert.Equal(2, sonuc.Value.Id);
        Assert.Equal(3, Assert.Single(sonuc.Value.Items).Id);
        Assert.Equal(2, Assert.Single(ortam.Duzen.Olaylar()).EntityId);
    }

    [Fact]
    public void CreateDonation_BuyukMiktar_DecimalSinirindaKabulEdilirVeKalanNegatifOlmaz()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli() with { Unit = Unit.Kg, TotalQuantity = decimal.MaxValue }]);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(decimal.MaxValue, Assert.Single(sonuc.Value.Items).AvailableQuantity);
    }

    // ---------- Oluşturma: yetki ----------

    [Theory]
    [MemberData(nameof(BagisOlusturamayanRoller))]
    public void CreateDonation_DonorOlmayanAktif_PermissionDenied_HicbirSeyYazilmaz(UserRole rol)
    {
        var ortam = new Ortam(TestData.NewUser(rol, 7, isActive: true));

        var sonuc = ortam.Servis.CreateDonation(7, [Gecerli()]);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void CreateDonation_PasifBagisci_InactiveUser_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam(TestData.NewDonor(7, isActive: false));

        var sonuc = ortam.Servis.CreateDonation(7, [Gecerli()]);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.InactiveUser);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(0)]
    [InlineData(-1)]
    public void CreateDonation_BulunamayanAktor_PermissionDenied(int aktorId)
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateDonation(aktorId, [Gecerli()]);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void CreateDonation_YetkisizAktorunGecersizGirdisi_DogrulamaHatasiDegilYetkiHatasiAlir()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateDonation(AliciId, []);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.PermissionDenied);
        Assert.Empty(sonuc.Error!.FieldErrors);
    }

    [Fact]
    public void CreateDonation_Aktor_GirisKumesiyleDegilDepodanYenidenYuklenir()
    {
        var ortam = new Ortam();
        Assert.True(ortam.Servis.CreateDonation(BagisciId, [Gecerli()]).IsSuccess);
        ortam.Duzen.Hazirla(uow =>
        {
            var bagisci = uow.Users.GetById(BagisciId)!;
            bagisci.Deactivate();
            uow.Users.Update(bagisci);
        });

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli()]);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.InactiveUser, yazimBeklenmez: false);
        Assert.Single(ortam.Duzen.Anlik().Donations);
        Assert.Single(ortam.Duzen.Olaylar());
        Assert.Equal(0, ortam.Duzen.Commits); // sayaç, pasifleştirme hazırlığından sonra sıfırlanmıştı
    }

    // ---------- Oluşturma: doğrulama ----------

    [Theory]
    [InlineData(Bozulma.KategoriYok, "Category")]
    [InlineData(Bozulma.AdBos, "ProductName")]
    [InlineData(Bozulma.AdBosluk, "ProductName")]
    [InlineData(Bozulma.MiktarSifir, "TotalQuantity")]
    [InlineData(Bozulma.MiktarNegatif, "TotalQuantity")]
    [InlineData(Bozulma.AdetKesirli, "TotalQuantity")]
    [InlineData(Bozulma.PaketKesirli, "TotalQuantity")]
    [InlineData(Bozulma.BirimYok, "Unit")]
    [InlineData(Bozulma.SaklamaYok, "StorageCondition")]
    [InlineData(Bozulma.ZamanlarYok, "ExpiryAt")]
    public void CreateDonation_GecersizKalem_Validation_AlanHatasiKalemSirasiylaGelir_HicbirSeyYazilmaz(Bozulma bozulma, string alan)
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli(), Bozuk(bozulma)]);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        Assert.All(sonuc.Error!.FieldErrors, hata => Assert.StartsWith("Items[1].", hata.Field));
        Assert.Contains(sonuc.Error.FieldErrors, hata => hata.Field == $"Items[1].{alan}");
        Assert.All(sonuc.Error.FieldErrors, hata => Assert.False(string.IsNullOrWhiteSpace(hata.Message)));
    }

    [Fact]
    public void CreateDonation_KalemYok_Validation_ItemsAlani()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateDonation(BagisciId, []);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        var hata = Assert.Single(sonuc.Error!.FieldErrors);
        Assert.Equal("Items", hata.Field);
    }

    [Fact]
    public void CreateDonation_BirdenCokGecersizKalem_ButunHatalarToplanir()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateDonation(
            BagisciId,
            [Bozuk(Bozulma.AdBos), Gecerli(), Bozuk(Bozulma.MiktarSifir) with { Unit = null }, Bozuk(Bozulma.ZamanlarYok)]);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        var alanlar = sonuc.Error!.FieldErrors.Select(h => h.Field).ToList();
        Assert.Contains("Items[0].ProductName", alanlar);
        Assert.DoesNotContain(alanlar, a => a.StartsWith("Items[1].", StringComparison.Ordinal));
        Assert.Contains("Items[2].TotalQuantity", alanlar);
        Assert.Contains("Items[2].Unit", alanlar);
        Assert.Contains("Items[3].ExpiryAt", alanlar);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void CreateDonation_SonKullanmaSiniri_TamAnVeBirTickOncesiGecersiz_BirTickSonrasiGecerli(long tickFarki, bool gecerli)
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateDonation(
            BagisciId,
            [Gecerli() with { ExpiryAt = Simdi.AddTicks(tickFarki), DeliveryDeadline = null }]);

        ZamanSonucu(ortam, sonuc, gecerli, "Items[0].ExpiryAt");
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void CreateDonation_TeslimSonTarihiSiniri_TamAnVeBirTickOncesiGecersiz_BirTickSonrasiGecerli(long tickFarki, bool gecerli)
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.CreateDonation(
            BagisciId,
            [Gecerli() with { ExpiryAt = null, DeliveryDeadline = Simdi.AddTicks(tickFarki) }]);

        ZamanSonucu(ortam, sonuc, gecerli, "Items[0].DeliveryDeadline");
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void CreateDonation_UtcOlmayanTarih_Validation_DonusturulmedenReddedilir(DateTimeKind tur)
    {
        var ortam = new Ortam();
        var yerel = DateTime.SpecifyKind(Simdi.AddDays(3), tur);

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli() with { ExpiryAt = yerel }]);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Contains(sonuc.Error!.FieldErrors, h => h.Field == "Items[0].ExpiryAt");
    }

    [Fact]
    public void CreateDonation_SutUrunuOdaSicakligindaRafOmursuz_Validation_PolimorfikSaklamaKurali()
    {
        var ortam = new Ortam();
        var sut = Gecerli() with { Category = FoodCategory.DairyProducts, ProductName = "Süt", StorageCondition = StorageCondition.Ambient, IsShelfStable = false };

        var reddedilen = ortam.Servis.CreateDonation(BagisciId, [sut]);
        var kabul = ortam.Servis.CreateDonation(BagisciId, [sut with { IsShelfStable = true }, sut with { StorageCondition = StorageCondition.Chilled }]);

        Reddedildi(ortam, reddedilen.Error, BusinessErrorCode.Validation, yazimBeklenmez: false);
        Assert.Contains(reddedilen.Error!.FieldErrors, h => h.Field == "Items[0].IsShelfStable");
        Assert.True(kabul.IsSuccess);
    }

    [Fact]
    public void CreateDonation_NullGirdi_ProgramlamaHatasiOlarakIstisna()
    {
        var ortam = new Ortam();

        Assert.Throws<ArgumentNullException>(() => ortam.Servis.CreateDonation(BagisciId, null!));
        Assert.Throws<ArgumentException>(() => ortam.Servis.CreateDonation(BagisciId, [Gecerli(), null!]));
        Assert.Empty(ortam.Duzen.Anlik().Donations);
        Assert.Equal(0, ortam.Duzen.Commits);
    }

    [Fact]
    public void CreateDonation_SaatiTekKezOkur()
    {
        var ortam = new Ortam();
        ortam.Duzen.Saat.AutoAdvanceAmount = TimeSpan.FromMinutes(1);

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli(), Gecerli()]);

        Assert.Equal(1, ortam.Duzen.Saat.GetUtcNowCallCount);
        Assert.Equal(Simdi, sonuc.Value.CreatedAt);
        Assert.Equal(Simdi, Assert.Single(ortam.Duzen.Olaylar()).Timestamp);
    }

    // ---------- Oluşturma: atomiklik, StoreBusy, istisnalar ----------

    [Theory]
    [InlineData("Donations.Add")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void CreateDonation_YazmaHatasi_IstisnaYayilir_BagisKalemVeOlayKaliciOlmaz_KilitBirakilir(string nokta)
    {
        var ortam = new Ortam();
        var hata = new IOException("disk hatası");
        ortam.Duzen.HataNoktasi = (nokta, hata);

        var yakalanan = Assert.Throws<IOException>(() => ortam.Servis.CreateDonation(BagisciId, [Gecerli()]));

        Assert.Same(hata, yakalanan);
        Assert.Empty(ortam.Duzen.Anlik().Donations);
        Assert.Empty(ortam.Duzen.Olaylar());
        Assert.Equal(0, ortam.Duzen.Commits);
        ServiceHarness.IsBirimiKapali(Assert.Single(ortam.Duzen.Fabrika.Acilanlar).IsBirimi);

        // Kilit bırakıldı ve hiçbir kimlik tüketilmedi: yeniden deneme tek bağış ve tek olay üretir.
        ortam.Duzen.HataNoktasi = null;
        var tekrar = ortam.Servis.CreateDonation(BagisciId, [Gecerli()]);
        Assert.Equal(1, tekrar.Value.Id);
        Assert.Single(ortam.Duzen.Anlik().Donations);
        Assert.Single(ortam.Duzen.Olaylar());
    }

    [Fact]
    public void CreateDonation_YazmaKilidiAlinamazsa_StoreBusy_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam();
        using var mesgulEden = ortam.Duzen.IcFabrika.Begin(UnitOfWorkMode.Write);

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli()]);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Empty(ortam.Duzen.Anlik().Donations);
    }

    [Theory]
    [InlineData("Donations.Add")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void CreateDonation_YazmaSirasindaStoreBusy_SonucaCevrilir_TeknikMetinSizmaz_HicbirSeyKaliciOlmaz(string nokta)
    {
        const string teknikMetin = "teknik-ayrinti: database is locked";
        var ortam = new Ortam();
        ortam.Duzen.HataNoktasi = (nokta, new StoreBusyException(teknikMetin));

        var sonuc = ortam.Servis.CreateDonation(BagisciId, [Gecerli()]);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain(teknikMetin, sonuc.Error.Message);
        Assert.Empty(ortam.Duzen.Anlik().Donations);
        Assert.Empty(ortam.Duzen.Olaylar());
    }

    [Fact]
    public void CreateDonation_BeklenmeyenDepoIstisnasi_Yutulmaz()
    {
        var ortam = new Ortam();
        var hata = new IOException("disk hatası");
        ortam.Duzen.Fabrika.BeginHatasi = hata;

        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.CreateDonation(BagisciId, [Gecerli()])));
    }

    // ---------- Listeleme ve ayrıntı: yetki ve kapsam ----------

    [Fact]
    public void ListDonations_DonorYalnizcaKendiBagislariniGorur_AdminHepsini_KimlikSirasiyla()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(BagisciId, 2);
        ortam.Duzen.SeedDonation(DigerBagisciId, 1);
        ortam.Duzen.SeedDonation(BagisciId, 1);

        var bagisci = ortam.Servis.ListDonations(BagisciId).Value;
        var diger = ortam.Servis.ListDonations(DigerBagisciId).Value;
        var yonetici = ortam.Servis.ListDonations(YoneticiId).Value;

        Assert.Equal([1, 3], bagisci.Select(b => b.Id));
        Assert.Equal([2], diger.Select(b => b.Id));
        Assert.Equal([1, 2, 3], yonetici.Select(b => b.Id));
        Assert.Equal([2, 1, 1], yonetici.Select(b => b.Items.Count));
        Assert.All(bagisci, b => Assert.Equal(BagisciId, b.DonorId));
    }

    [Fact]
    public void ListDonations_BagisiOlmayanBagisci_BosListe()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.ListDonations(BagisciId);

        Assert.True(sonuc.IsSuccess);
        Assert.Empty(sonuc.Value);
    }

    [Theory]
    [MemberData(nameof(BagisGoremeyenRoller))]
    public void ListVeGet_BagisGoruntulemeIzniOlmayanRol_PermissionDenied(UserRole rol)
    {
        var ortam = new Ortam(TestData.NewUser(rol, 7, isActive: true));
        ortam.Duzen.SeedDonation(BagisciId, 1);

        Reddedildi(ortam, ortam.Servis.ListDonations(7).Error, BusinessErrorCode.PermissionDenied, yazimBeklenmez: false);
        Reddedildi(ortam, ortam.Servis.GetDonation(7, 1).Error, BusinessErrorCode.PermissionDenied, yazimBeklenmez: false);
    }

    [Theory]
    [MemberData(nameof(Roller))]
    public void ListVeGet_PasifAktor_InactiveUser(UserRole rol)
    {
        var ortam = new Ortam(TestData.NewUser(rol, 7, isActive: false));
        ortam.Duzen.SeedDonation(BagisciId, 1);

        Assert.Equal(BusinessErrorCode.InactiveUser, ortam.Servis.ListDonations(7).Error!.Code);
        Assert.Equal(BusinessErrorCode.InactiveUser, ortam.Servis.GetDonation(7, 1).Error!.Code);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(0)]
    public void ListVeGet_BulunamayanAktor_PermissionDenied(int aktorId)
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(BagisciId, 1);

        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Servis.ListDonations(aktorId).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Servis.GetDonation(aktorId, 1).Error!.Code);
    }

    [Fact]
    public void GetDonation_KendiBagisi_KalemleriVeMiktarlariylaGorunur()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(BagisciId, 2);

        var sonuc = ortam.Servis.GetDonation(BagisciId, 1);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal([1, 2], sonuc.Value.Items.Select(k => k.Id));
        Assert.All(sonuc.Value.Items, k => Assert.Equal(new ItemQuantities(30m, 0m, 0m, 0m, 0m), k.Quantities));
        Assert.Equal(DonationDisplayStatus.Open, sonuc.Value.DisplayStatus);
    }

    [Fact]
    public void GetDonation_BaskasininBagisi_NotOwner_AdminHerBagisiGorur()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(DigerBagisciId, 1);

        var bagisci = ortam.Servis.GetDonation(BagisciId, 1);
        var yonetici = ortam.Servis.GetDonation(YoneticiId, 1);

        Assert.Equal(BusinessErrorCode.NotOwner, bagisci.Error!.Code);
        Assert.True(yonetici.IsSuccess);
        Assert.Equal(DigerBagisciId, yonetici.Value.DonorId);
    }

    [Theory]
    [InlineData(BagisciId)]
    [InlineData(YoneticiId)]
    public void GetDonation_BulunamayanBagis_NotFound(int aktorId)
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.GetDonation(aktorId, 99);

        Assert.Equal(BusinessErrorCode.NotFound, sonuc.Error!.Code);
    }

    [Fact]
    public void ListeVeAyrinti_SalitOkunurdur_ReadUowKullanir_HicbirSeyYazmaz_VeriDegismez()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(BagisciId, 2);
        ortam.Duzen.SeedNeed();
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 1, 10m);
        var once = ortam.Duzen.Anlik();
        ortam.Duzen.Saat.AutoAdvanceAmount = TimeSpan.FromMinutes(1);

        ortam.Servis.ListDonations(BagisciId);
        ortam.Servis.ListDonations(YoneticiId);
        ortam.Servis.GetDonation(BagisciId, 1);
        ortam.Servis.GetDonation(BagisciId, 99);

        Assert.All(ortam.Duzen.Fabrika.Acilanlar, a =>
        {
            Assert.Equal(UnitOfWorkMode.Read, a.Mod);
            ServiceHarness.IsBirimiKapali(a.IsBirimi);
        });
        Assert.Equal(4, ortam.Duzen.Fabrika.Acilanlar.Count);
        Assert.Empty(ortam.Duzen.Yazimlar);
        Assert.Equal(0, ortam.Duzen.Commits);
        var sonra = ortam.Duzen.Anlik();
        Assert.Equal(once.Donations.OrderBy(k => k.Key), sonra.Donations.OrderBy(k => k.Key));
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), sonra.Allocations.OrderBy(k => k.Key));
        Assert.Empty(sonra.AuditEvents);
        Assert.Equal(4, ortam.Duzen.Saat.GetUtcNowCallCount);
    }

    [Fact]
    public void ListVeGet_StoreBusy_SonucaCevrilir_BeklenmeyenIstisnaYutulmaz()
    {
        var ortam = new Ortam();
        ortam.Duzen.Fabrika.BeginHatasi = new StoreBusyException("teknik-ayrinti");

        var liste = ortam.Servis.ListDonations(BagisciId);
        var ayrinti = ortam.Servis.GetDonation(BagisciId, 1);

        Assert.Equal(BusinessErrorCode.StoreBusy, liste.Error!.Code);
        Assert.Equal(BusinessErrorCode.StoreBusy, ayrinti.Error!.Code);
        Assert.DoesNotContain("teknik-ayrinti", liste.Error.Message + ayrinti.Error.Message);

        var hata = new IOException("disk hatası");
        ortam.Duzen.Fabrika.BeginHatasi = hata;
        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.ListDonations(BagisciId)));
        Assert.Same(hata, Assert.Throws<IOException>(() => ortam.Servis.GetDonation(BagisciId, 1)));
    }

    // ---------- Stok ve görünüm durumu (QuantityLedger, DD-23, DD-39) ----------

    [Theory]
    [MemberData(nameof(StokSenaryolari))]
    public void Stok_ListeVeAyrinti_AyniDegerleriVerir_QuantityLedgerVeDD23ile(
        string ad,
        AllocationStatus[] durumlar,
        decimal[] miktarlar,
        decimal aktif,
        decimal teslim,
        decimal basarisiz,
        decimal kalan,
        DonationDisplayStatus beklenenDurum)
    {
        Assert.False(string.IsNullOrEmpty(ad));
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(BagisciId, 1);
        for (var i = 0; i < durumlar.Length; i++)
        {
            ortam.Duzen.SeedAllocation(durumlar[i], donationItemId: 1, needRequestId: 1, miktarlar[i]);
        }

        var ayrinti = ortam.Servis.GetDonation(BagisciId, 1).Value;
        var liste = Assert.Single(ortam.Servis.ListDonations(BagisciId).Value);

        foreach (var gorunum in new[] { ayrinti, liste })
        {
            var kalem = Assert.Single(gorunum.Items);
            Assert.Equal(new ItemQuantities(30m, aktif, teslim, basarisiz, 0m), kalem.Quantities);
            Assert.Equal(kalan, kalem.AvailableQuantity);
            Assert.True(kalem.AvailableQuantity >= 0);
            Assert.Equal(beklenenDurum, gorunum.DisplayStatus);
        }
    }

    [Fact]
    public void Stok_FarkliKalemlerinAllocationlariKarismaz_BirimlerHicToplanmaz()
    {
        var ortam = new Ortam();
        var olusan = ortam.Servis.CreateDonation(
            BagisciId,
            [Gecerli(), Gecerli() with { Unit = Unit.Kg, TotalQuantity = 12.5m, ProductName = "Un" }]).Value;
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, olusan.Items[0].Id, 1, 30m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, olusan.Items[1].Id, 1, 2.5m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, donationItemId: 77, needRequestId: 1, 99m);

        var gorunum = ortam.Servis.GetDonation(BagisciId, olusan.Id).Value;

        Assert.Equal(new ItemQuantities(30m, 0m, 30m, 0m, 0m), gorunum.Items[0].Quantities);
        Assert.Equal(new ItemQuantities(12.5m, 2.5m, 0m, 0m, 0m), gorunum.Items[1].Quantities);
        Assert.Equal(10m, gorunum.Items[1].AvailableQuantity);
        Assert.Equal(DonationDisplayStatus.InProgress, gorunum.DisplayStatus);
    }

    [Fact]
    public void DurumDD23_BirKalemTamamlanmisDigeriAcik_PartiallyDelivered()
    {
        var ortam = new Ortam();
        var olusan = ortam.Servis.CreateDonation(BagisciId, [Gecerli(), Gecerli() with { ProductName = "Simit" }]).Value;
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, olusan.Items[0].Id, 1, 30m);

        var gorunum = ortam.Servis.GetDonation(BagisciId, olusan.Id).Value;

        Assert.Equal(DonationDisplayStatus.PartiallyDelivered, gorunum.DisplayStatus);
        Assert.Equal(0m, gorunum.Items[0].AvailableQuantity);
        Assert.Equal(30m, gorunum.Items[1].AvailableQuantity);
    }

    [Fact]
    public void DurumDD23_TarihiGecenAcikKalem_Closed_AktifTahsisVarsaInProgress()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(BagisciId, 1);
        ortam.Duzen.SeedDonation(BagisciId, 1);
        ortam.Duzen.SeedAllocation(AllocationStatus.Accepted, 2, 1, 10m);

        // Kalemlerin teslim son tarihi T0 + 1 gün; saat bundan sonraya alınır. Tahsis tek başına süreyi düşürmez (DD-05).
        ortam.Duzen.Saat.SetUtcNow(new DateTimeOffset(TestData.T0.AddDays(1)));

        Assert.Equal(DonationDisplayStatus.Closed, ortam.Servis.GetDonation(BagisciId, 1).Value.DisplayStatus);
        Assert.Equal(DonationDisplayStatus.InProgress, ortam.Servis.GetDonation(BagisciId, 2).Value.DisplayStatus);
    }

    [Fact]
    public void Stok_TutarsizVeri_BR06Ihlali_IstisnaVerir_NegatifKalanGosterilmez()
    {
        var ortam = new Ortam();
        ortam.Duzen.SeedDonation(BagisciId, 1);
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 1, 25m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, 1, 2, 10m);

        Assert.Throws<QuantityInvariantException>(() => ortam.Servis.ListDonations(BagisciId));
        Assert.Throws<QuantityInvariantException>(() => ortam.Servis.GetDonation(BagisciId, 1));
        Assert.Empty(ortam.Duzen.Yazimlar);
    }

    [Fact]
    public void Stok_DecimalTasmasi_SessizceYutulmaz()
    {
        var ortam = new Ortam();
        ortam.Servis.CreateDonation(BagisciId, [Gecerli() with { Unit = Unit.Kg, TotalQuantity = decimal.MaxValue }]);
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, 1, 1, decimal.MaxValue);
        ortam.Duzen.SeedAllocation(AllocationStatus.Accepted, 1, 2, decimal.MaxValue);

        Assert.Throws<OverflowException>(() => ortam.Servis.GetDonation(BagisciId, 1));
    }

    // ---------- Sızıntı ve sınırlar ----------

    [Fact]
    public void Gorunumler_EntitiesNesnesiVeParolaOzetiDisariVermez_ListeDegistirilemez()
    {
        var ortam = new Ortam();
        var olusan = ortam.Servis.CreateDonation(BagisciId, [Gecerli()]).Value;
        var liste = ortam.Servis.ListDonations(BagisciId).Value;

        var tipler = new[] { typeof(DonationView), typeof(DonationItemView) }
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Select(p => p.PropertyType)
            .ToArray();

        Assert.DoesNotContain(tipler, t => typeof(User).IsAssignableFrom(t) || t == typeof(Donation) || t == typeof(DonationItem) || t == typeof(Allocation));
        Assert.True(Assert.IsAssignableFrom<ICollection<DonationItemView>>(olusan.Items).IsReadOnly);
        Assert.True(Assert.IsAssignableFrom<ICollection<DonationView>>(liste).IsReadOnly);
    }

    [Fact]
    public void Hatalar_ParolaOzetiVeEpostaIcermez()
    {
        var ortam = new Ortam();
        var sonuclar = new List<BusinessError?>
        {
            ortam.Servis.CreateDonation(AliciId, [Gecerli()]).Error,
            ortam.Servis.CreateDonation(99, [Gecerli()]).Error,
            ortam.Servis.CreateDonation(BagisciId, []).Error,
            ortam.Servis.GetDonation(BagisciId, 99).Error,
            ortam.Servis.ListDonations(AliciId).Error
        };

        Assert.All(sonuclar, hata =>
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

    private static DonationItemInput Gecerli() => new(
        FoodCategory.BakeryGoods,
        "Ekmek",
        30m,
        Unit.Adet,
        Simdi.AddDays(2),
        Simdi.AddDays(1),
        StorageCondition.Ambient,
        true,
        "Kağıt torba");

    private static DonationItemInput Bozuk(Bozulma bozulma) => bozulma switch
    {
        Bozulma.KategoriYok => Gecerli() with { Category = null },
        Bozulma.AdBos => Gecerli() with { ProductName = "" },
        Bozulma.AdBosluk => Gecerli() with { ProductName = "   " },
        Bozulma.MiktarSifir => Gecerli() with { TotalQuantity = 0m },
        Bozulma.MiktarNegatif => Gecerli() with { TotalQuantity = -5m },
        Bozulma.AdetKesirli => Gecerli() with { Unit = Unit.Adet, TotalQuantity = 2.5m },
        Bozulma.PaketKesirli => Gecerli() with { Unit = Unit.Paket, TotalQuantity = 0.5m },
        Bozulma.BirimYok => Gecerli() with { Unit = null },
        Bozulma.SaklamaYok => Gecerli() with { StorageCondition = null },
        Bozulma.ZamanlarYok => Gecerli() with { ExpiryAt = null, DeliveryDeadline = null },
        _ => throw new ArgumentOutOfRangeException(nameof(bozulma))
    };

    private static void ZamanSonucu(Ortam ortam, OperationResult<DonationView> sonuc, bool gecerli, string alan)
    {
        if (gecerli)
        {
            Assert.True(sonuc.IsSuccess);
            return;
        }

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Contains(sonuc.Error!.FieldErrors, h => h.Field == alan);
    }

    private static void Reddedildi(Ortam ortam, BusinessError? hata, BusinessErrorCode kod, bool yazimBeklenmez = true)
    {
        Assert.NotNull(hata);
        Assert.Equal(kod, hata.Code);
        Assert.False(string.IsNullOrWhiteSpace(hata.Message));
        if (yazimBeklenmez)
        {
            Assert.Empty(ortam.Duzen.Yazimlar);
            Assert.Equal(0, ortam.Duzen.Commits);
            Assert.Empty(ortam.Duzen.Olaylar());
        }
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
                    TestData.NewDonor(DigerBagisciId),
                    TestData.NewRecipient(AliciId),
                    TestData.NewVolunteer(3),
                    TestData.NewAdmin(YoneticiId)
                ];
            Duzen = new ServiceHarness(kullanicilar);
            Servis = new DonationService(Duzen.Fabrika, Duzen.Saat);
        }

        public ServiceHarness Duzen { get; }

        public DonationService Servis { get; }
    }
}
