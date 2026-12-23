using System.Reflection;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.UserManagement;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.InMemory;

namespace FoodCycle.Tests.Business.UserManagement;

/// <summary>
/// FR-02…FR-04, FR-25, BR-15, BR-18, DD-11, DD-43 (P-11, P-12, P-13, P-15, P-16): kullanıcı yönetimi. Geri alma
/// testleri sahte deponun iş birimi davranışını kullanır; gerçek SQLite atomikliğinin kanıtı değildir (Faz 4).
/// </summary>
[Trait("Depo", "Sahte")]
public class UserManagementServiceTests
{
    private const int YoneticiId = 4;
    private const int IkinciYoneticiId = 14;

    private static readonly DateTime Simdi = TestData.T0.AddHours(5);

    public enum Islem
    {
        Activate,
        Deactivate,
        ListUsers
    }

    public static TheoryData<UserRole, Islem> YoneticiOlmayanAktorler()
    {
        var veri = new TheoryData<UserRole, Islem>();
        foreach (var rol in Enum.GetValues<UserRole>().Where(r => r != UserRole.Admin))
        {
            foreach (var islem in Enum.GetValues<Islem>())
            {
                veri.Add(rol, islem);
            }
        }

        return veri;
    }

    public static TheoryData<UserRole, Islem> PasifAktorler()
    {
        var veri = new TheoryData<UserRole, Islem>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            foreach (var islem in Enum.GetValues<Islem>())
            {
                veri.Add(rol, islem);
            }
        }

        return veri;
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

    [Fact]
    public void Yapici_NullBagimlilik_ArgumentNullException()
    {
        var ortam = new Ortam();

        Assert.Throws<ArgumentNullException>(() => new UserManagementService(null!, ortam.Saat));
        Assert.Throws<ArgumentNullException>(() => new UserManagementService(ortam.Fabrika, null!));
    }

    // ---------- Başarılı durum değişikliği ve denetim olayı ----------

    [Theory]
    [MemberData(nameof(Roller))]
    public void Deactivate_HerRoldekiHedef_PasiflesirVeOlayYazilir(UserRole hedefRol)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewUser(hedefRol, 20, isActive: true));

        var sonuc = ortam.Servis.Deactivate(YoneticiId, 20);

        Assert.True(sonuc.IsSuccess);
        Assert.False(ortam.AktifMi(20));
        DenetimOlayi(ortam, AuditActions.Deactivate, hedefId: 20, hedefRol);
    }

    [Theory]
    [MemberData(nameof(Roller))]
    public void Activate_HerRoldekiHedef_AktiflesirVeOlayYazilir(UserRole hedefRol)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewUser(hedefRol, 20, isActive: false));

        var sonuc = ortam.Servis.Activate(YoneticiId, 20);

        Assert.True(sonuc.IsSuccess);
        Assert.True(ortam.AktifMi(20));
        DenetimOlayi(ortam, AuditActions.Activate, hedefId: 20, hedefRol);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DurumDegisikligi_TekWriteUow_UpdateOlayVeTekCommitSirasiyla(bool etkinlestir)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewDonor(20, isActive: !etkinlestir));

        var sonuc = ortam.Calistir(etkinlestir ? Islem.Activate : Islem.Deactivate, YoneticiId, 20);

        Assert.Null(sonuc);
        Assert.Equal(["Users.Update", "AuditEvents.Add", "Commit"], ortam.Yazimlar);
        var (mod, isBirimi) = Assert.Single(ortam.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Write, mod);
        Assert.Equal(1, ortam.Depo.CommitCount);
        IsBirimiKapali(isBirimi);
    }

    [Fact]
    public void DurumDegisikligi_HedefinDigerBilgileriVeBaskaKullanicilarDegismez()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewRecipient(20), TestData.NewDonor(21));
        var once = ortam.Depo.Snapshot().Users;

        ortam.Servis.Deactivate(YoneticiId, 20);

        var sonra = ortam.Depo.Snapshot().Users;
        Assert.Equal(once[20] with { IsActive = false }, sonra[20]);
        Assert.Equal(once[21], sonra[21]);
        Assert.Equal(once[YoneticiId], sonra[YoneticiId]);
    }

    [Fact]
    public void Deactivate_MevcutTahsisleriIptalEtmezVeDegistirmez()
    {
        // P-13: pasifleştirme tahsis politikası oluşturmaz.
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewRecipient(20));
        using (var uow = ortam.IcFabrika.Begin(UnitOfWorkMode.Write))
        {
            uow.Allocations.Add(TestData.NewAllocationIn(AllocationStatus.Proposed));
            uow.Allocations.Add(TestData.NewAllocationIn(AllocationStatus.Assigned));
            uow.Commit();
        }

        var once = ortam.Depo.Snapshot().Allocations;
        ortam.Yazimlar.Clear();

        ortam.Servis.Deactivate(YoneticiId, 20);

        Assert.Equal(once.OrderBy(k => k.Key), ortam.Depo.Snapshot().Allocations.OrderBy(k => k.Key));
        Assert.DoesNotContain(ortam.Yazimlar, y => y.StartsWith("Allocations.", StringComparison.Ordinal));
    }

    [Fact]
    public void DenetimAciklamasi_AdEpostaVeOzetIcermez()
    {
        var hedef = new Volunteer(20, "Zeynep Gizliad", "gizli.adres@example.com", "gizli-ozet-degeri");
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), hedef);

        ortam.Servis.Deactivate(YoneticiId, 20);
        ortam.Servis.Activate(YoneticiId, 20);

        var olaylar = ortam.Olaylar();
        Assert.Equal(2, olaylar.Count);
        Assert.All(olaylar, olay =>
        {
            Assert.DoesNotContain("Zeynep", olay.Description);
            Assert.DoesNotContain("Gizliad", olay.Description);
            Assert.DoesNotContain("gizli.adres", olay.Description);
            Assert.DoesNotContain("@", olay.Description);
            Assert.DoesNotContain("gizli-ozet-degeri", olay.Description);
        });
    }

    [Fact]
    public void Islem_SaatiBirKezOkur_UtcZamanOlayaYazilir()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewDonor(20));
        ortam.Saat.AutoAdvanceAmount = TimeSpan.FromMinutes(1);

        ortam.Servis.Deactivate(YoneticiId, 20);

        Assert.Equal(1, ortam.Saat.GetUtcNowCallCount);
        var olay = Assert.Single(ortam.Olaylar());
        Assert.Equal(Simdi, olay.Timestamp);
        Assert.Equal(DateTimeKind.Utc, olay.Timestamp.Kind);
    }

    [Fact]
    public void Islem_YerelSaatDilimliSaglayicidaDaUtcKullanir()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewDonor(20));
        ortam.Saat.SetUtcNow(new DateTimeOffset(2026, 12, 9, 20, 0, 0, TimeSpan.FromHours(3)));

        ortam.Servis.Deactivate(YoneticiId, 20);

        var olay = Assert.Single(ortam.Olaylar());
        Assert.Equal(new DateTime(2026, 12, 9, 17, 0, 0, DateTimeKind.Utc), olay.Timestamp);
        Assert.Equal(DateTimeKind.Utc, olay.Timestamp.Kind);
    }

    // ---------- Yetki ----------

    [Theory]
    [MemberData(nameof(YoneticiOlmayanAktorler))]
    public void YoneticiOlmayanAktor_PermissionDenied_HicbirSeyYazilmaz(UserRole rol, Islem islem)
    {
        var ortam = new Ortam(TestData.NewUser(rol, 7, isActive: true), HedefIcin(islem));

        var hata = ortam.Calistir(islem, 7, 20);

        Reddedildi(ortam, hata, BusinessErrorCode.PermissionDenied);
    }

    [Theory]
    [MemberData(nameof(PasifAktorler))]
    public void PasifAktor_InactiveUser_HicbirSeyYazilmaz(UserRole rol, Islem islem)
    {
        var ortam = new Ortam(TestData.NewUser(rol, 7, isActive: false), HedefIcin(islem));

        var hata = ortam.Calistir(islem, 7, 20);

        Reddedildi(ortam, hata, BusinessErrorCode.InactiveUser);
    }

    [Theory]
    [InlineData(Islem.Activate, 99)]
    [InlineData(Islem.Deactivate, 99)]
    [InlineData(Islem.ListUsers, 99)]
    [InlineData(Islem.Deactivate, 0)]
    [InlineData(Islem.Deactivate, -1)]
    public void BulunamayanAktor_PermissionDenied(Islem islem, int aktorId)
    {
        var ortam = new Ortam(HedefIcin(islem));

        var hata = ortam.Calistir(islem, aktorId, 20);

        Reddedildi(ortam, hata, BusinessErrorCode.PermissionDenied);
    }

    [Theory]
    [InlineData(Islem.Activate)]
    [InlineData(Islem.Deactivate)]
    public void BulunamayanHedef_NotFound(Islem islem)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));

        var hata = ortam.Calistir(islem, YoneticiId, 99);

        Reddedildi(ortam, hata, BusinessErrorCode.NotFound);
    }

    [Fact]
    public void YetkisizAktor_BulunamayanHedefteBileNotFoundDegilPermissionDeniedAlir()
    {
        var ortam = new Ortam(TestData.NewDonor(7));

        var hata = ortam.Calistir(Islem.Deactivate, 7, 99);

        Reddedildi(ortam, hata, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void Aktor_HerIslemdeDepodanYenidenYuklenir()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewAdmin(IkinciYoneticiId), TestData.NewDonor(20));

        Assert.True(ortam.Servis.ListUsers(IkinciYoneticiId).IsSuccess);
        Assert.True(ortam.Servis.Deactivate(YoneticiId, IkinciYoneticiId).IsSuccess);

        Assert.Equal(BusinessErrorCode.InactiveUser, ortam.Servis.ListUsers(IkinciYoneticiId).Error!.Code);
        Assert.Equal(BusinessErrorCode.InactiveUser, ortam.Servis.Deactivate(IkinciYoneticiId, 20).Error!.Code);
        Assert.True(ortam.AktifMi(20));
    }

    // ---------- Yönetici kuralları ----------

    [Fact]
    public void Deactivate_YoneticiKendisini_InvalidState()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewAdmin(IkinciYoneticiId));

        var hata = ortam.Calistir(Islem.Deactivate, YoneticiId, YoneticiId);

        Reddedildi(ortam, hata, BusinessErrorCode.InvalidState);
        Assert.True(ortam.AktifMi(YoneticiId));
    }

    [Fact]
    public void Deactivate_BaskaYoneticiyiPasiflestirebilir_PasiflesenGeriPasiflestiremez()
    {
        // P-12: işlemler sırayla yapıldığında en az bir aktif Admin kalır.
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewAdmin(IkinciYoneticiId));

        Assert.True(ortam.Servis.Deactivate(YoneticiId, IkinciYoneticiId).IsSuccess);
        var karsi = ortam.Servis.Deactivate(IkinciYoneticiId, YoneticiId);

        Assert.Equal(BusinessErrorCode.InactiveUser, karsi.Error!.Code);
        Assert.True(ortam.AktifMi(YoneticiId));
        Assert.False(ortam.AktifMi(IkinciYoneticiId));
        Assert.Single(ortam.Olaylar());
    }

    [Theory]
    [InlineData(Islem.Activate, true)]
    [InlineData(Islem.Deactivate, false)]
    public void AyniDurumaGecis_InvalidState_OlayYazilmaz(Islem islem, bool hedefAktif)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewDonor(20, hedefAktif));

        var hata = ortam.Calistir(islem, YoneticiId, 20);

        Reddedildi(ortam, hata, BusinessErrorCode.InvalidState);
        Assert.Equal(hedefAktif, ortam.AktifMi(20));
    }

    [Fact]
    public void Activate_YoneticiKendisini_ZatenAktifOlduguIcinInvalidState()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));

        var hata = ortam.Calistir(Islem.Activate, YoneticiId, YoneticiId);

        Reddedildi(ortam, hata, BusinessErrorCode.InvalidState);
    }

    // ---------- ListUsers ----------

    [Fact]
    public void ListUsers_PasiflerDahilButunKullanicilariKimlikSirasiylaDondurur()
    {
        var ortam = new Ortam(
            TestData.NewRecipient(21, isActive: false),
            TestData.NewAdmin(YoneticiId),
            TestData.NewVolunteer(30),
            TestData.NewDonor(20));

        var sonuc = ortam.Servis.ListUsers(YoneticiId);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(
            [
                new UserSummary(YoneticiId, "Yönetici", "yonetici4@example.com", UserRole.Admin, true),
                new UserSummary(20, "Fırın Yetkilisi", "donor20@example.com", UserRole.Donor, true),
                new UserSummary(21, "Aşevi Yetkilisi", "alici21@example.com", UserRole.Recipient, false),
                new UserSummary(30, "Gönüllü Ayşe", "gonullu30@example.com", UserRole.Volunteer, true)
            ],
            sonuc.Value);
    }

    [Fact]
    public void ListUsers_ReadUowKullanir_HicbirSeyYazmaz_ListeDegistirilemez()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewDonor(20));

        var liste = ortam.Servis.ListUsers(YoneticiId).Value;

        var (mod, isBirimi) = Assert.Single(ortam.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Read, mod);
        IsBirimiKapali(isBirimi);
        Assert.Empty(ortam.Yazimlar);
        Assert.Equal(0, ortam.Depo.CommitCount);
        Assert.Equal(0, ortam.Saat.GetUtcNowCallCount);
        var koleksiyon = Assert.IsAssignableFrom<ICollection<UserSummary>>(liste);
        Assert.True(koleksiyon.IsReadOnly);
        Assert.Throws<NotSupportedException>(koleksiyon.Clear);
    }

    [Fact]
    public void UserSummary_YalnizcaBesAlanTasir_UserVeyaPasswordHashYoktur()
    {
        var ozellikler = typeof(UserSummary).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        Assert.Equal(["Email", "Id", "IsActive", "Name", "Role"], ozellikler.Select(p => p.Name).Order());
        Assert.DoesNotContain(ozellikler, p => typeof(User).IsAssignableFrom(p.PropertyType));
        Assert.True(typeof(UserSummary).IsSealed);
        Assert.DoesNotContain("hash-admin", new Ortam(TestData.NewAdmin(YoneticiId))
            .Servis.ListUsers(YoneticiId).Value.Single().ToString());
    }

    // ---------- Atomiklik: sahte depoda geri alma ----------

    [Theory]
    [InlineData("Users.Update", true)]
    [InlineData("Users.Update", false)]
    [InlineData("AuditEvents.Add", true)]
    [InlineData("AuditEvents.Add", false)]
    [InlineData("Commit", true)]
    [InlineData("Commit", false)]
    public void YazmaHatasi_IstisnaYayilir_KullaniciVeOlayKaliciOlmaz_KilitBirakilir(string nokta, bool etkinlestir)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewDonor(20, isActive: !etkinlestir));
        var hata = new IOException("disk hatası");
        ortam.HataNoktasi = (nokta, hata);
        var islem = etkinlestir ? Islem.Activate : Islem.Deactivate;

        var yakalanan = Assert.Throws<IOException>(() => ortam.Calistir(islem, YoneticiId, 20));

        Assert.Same(hata, yakalanan);
        DegisiklikYok(ortam, 20, beklenenAktif: !etkinlestir);
        IsBirimiKapali(Assert.Single(ortam.Fabrika.Acilanlar).IsBirimi);

        // Kilit bırakıldığı için aynı işlem hata giderilince başarıyla yapılabilir ve tek olay yazılır.
        ortam.HataNoktasi = null;
        Assert.Null(ortam.Calistir(islem, YoneticiId, 20));
        Assert.Equal(etkinlestir, ortam.AktifMi(20));
        Assert.Single(ortam.Olaylar());
    }

    // ---------- StoreBusy ve beklenmeyen istisnalar ----------

    [Theory]
    [InlineData(Islem.Activate)]
    [InlineData(Islem.Deactivate)]
    public void YazmaKilidiAlinamazsa_StoreBusy(Islem islem)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), HedefIcin(islem));
        using var mesgulEden = ortam.IcFabrika.Begin(UnitOfWorkMode.Write);

        var hata = ortam.Calistir(islem, YoneticiId, 20);

        Assert.Equal(BusinessErrorCode.StoreBusy, hata!.Code);
        Assert.Empty(ortam.Yazimlar);
        Assert.Equal(0, ortam.Depo.CommitCount);
    }

    [Theory]
    [InlineData("Users.Update")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void YazmaSirasindaStoreBusy_SonucaCevrilir_HicbirSeyKaliciOlmaz(string nokta)
    {
        const string teknikMetin = "teknik-ayrinti: database is locked";
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewDonor(20));
        ortam.HataNoktasi = (nokta, new StoreBusyException(teknikMetin));

        var hata = ortam.Calistir(Islem.Deactivate, YoneticiId, 20);

        Assert.Equal(BusinessErrorCode.StoreBusy, hata!.Code);
        Assert.DoesNotContain(teknikMetin, hata.Message);
        DegisiklikYok(ortam, 20, beklenenAktif: true);
    }

    [Fact]
    public void ListUsers_StoreBusy_SonucaCevrilir()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));
        ortam.Fabrika.BeginHatasi = new StoreBusyException("teknik-ayrinti");

        var sonuc = ortam.Servis.ListUsers(YoneticiId);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain("teknik-ayrinti", sonuc.Error.Message);
    }

    [Theory]
    [InlineData(Islem.Activate)]
    [InlineData(Islem.Deactivate)]
    [InlineData(Islem.ListUsers)]
    public void BeklenmeyenDepoIstisnasi_Yutulmaz(Islem islem)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), HedefIcin(islem));
        var hata = new IOException("disk hatası");
        ortam.Fabrika.BeginHatasi = hata;

        var yakalanan = Assert.Throws<IOException>(() => ortam.Calistir(islem, YoneticiId, 20));

        Assert.Same(hata, yakalanan);
    }

    // ---------- Yardımcılar ----------

    /// <summary>İşlemin başarılı olabileceği durumdaki hedef (kimlik 20); böylece ret yalnızca aktörden kaynaklanır.</summary>
    private static Donor HedefIcin(Islem islem) => TestData.NewDonor(20, isActive: islem != Islem.Activate);

    private static void Reddedildi(Ortam ortam, BusinessError? hata, BusinessErrorCode kod)
    {
        Assert.NotNull(hata);
        Assert.Equal(kod, hata.Code);
        Assert.False(string.IsNullOrWhiteSpace(hata.Message));
        Assert.DoesNotContain("hash-", hata.Message);
        Assert.DoesNotContain("@", hata.Message);
        Assert.Empty(ortam.Yazimlar);
        Assert.Equal(0, ortam.Depo.CommitCount);
        Assert.Empty(ortam.Depo.Snapshot().AuditEvents);
        IsBirimiKapali(Assert.Single(ortam.Fabrika.Acilanlar).IsBirimi);
    }

    private static void DegisiklikYok(Ortam ortam, int hedefId, bool beklenenAktif)
    {
        Assert.Equal(beklenenAktif, ortam.AktifMi(hedefId));
        Assert.Empty(ortam.Depo.Snapshot().AuditEvents);
        Assert.Equal(0, ortam.Depo.CommitCount);
    }

    private static void IsBirimiKapali(IUnitOfWork isBirimi) =>
        Assert.Throws<ObjectDisposedException>(() => isBirimi.Users.GetById(1));

    private static void DenetimOlayi(Ortam ortam, string eylem, int hedefId, UserRole hedefRol)
    {
        var olay = Assert.Single(ortam.Olaylar());

        Assert.Equal(AuditEntityTypes.User, olay.EntityType);
        Assert.Equal(eylem, olay.Action);
        Assert.Equal(YoneticiId, olay.ActorId);
        Assert.Equal(hedefId, olay.EntityId);
        Assert.Equal(Simdi, olay.Timestamp);
        Assert.Contains(hedefRol.ToString(), olay.Description);
    }

    private sealed class Ortam
    {
        public Ortam(params User[] kullanicilar)
        {
            Depo.SeedUsers(kullanicilar);
            Depo.BeforeWrite = yazim =>
            {
                Yazimlar.Add(yazim);
                if (HataNoktasi is { } hata && hata.Yazim == yazim)
                {
                    throw hata.Istisna;
                }
            };
            IcFabrika = new InMemoryUnitOfWorkFactory(Depo);
            Fabrika = new KayitliFabrika(IcFabrika);
            Servis = new UserManagementService(Fabrika, Saat);
        }

        public InMemoryStore Depo { get; } = new();

        /// <summary>Servisin açtığı iş birimlerine karışmadan hazırlık yapmak için sahte fabrika.</summary>
        public InMemoryUnitOfWorkFactory IcFabrika { get; }

        public KayitliFabrika Fabrika { get; }

        public FakeTimeProvider Saat { get; } = new(new DateTimeOffset(Simdi));

        public UserManagementService Servis { get; }

        public List<string> Yazimlar { get; } = [];

        public (string Yazim, Exception Istisna)? HataNoktasi { get; set; }

        /// <summary>İşlemi çalıştırır; başarılıysa <c>null</c>, değilse hatayı döndürür.</summary>
        public BusinessError? Calistir(Islem islem, int aktorId, int hedefId) => islem switch
        {
            Islem.Activate => Servis.Activate(aktorId, hedefId).Error,
            Islem.Deactivate => Servis.Deactivate(aktorId, hedefId).Error,
            Islem.ListUsers => Servis.ListUsers(aktorId).Error,
            _ => throw new ArgumentOutOfRangeException(nameof(islem))
        };

        public bool AktifMi(int id) => Depo.Snapshot().Users[id].IsActive;

        public List<AuditEventRecord> Olaylar() =>
            Depo.Snapshot().AuditEvents.Values.OrderBy(k => k.Id).ToList();
    }

    /// <summary>Açılan iş birimlerini ve modlarını kaydeder; istenirse <c>Begin</c> sırasında hata fırlatır.</summary>
    private sealed class KayitliFabrika(IUnitOfWorkFactory ic) : IUnitOfWorkFactory
    {
        public List<(UnitOfWorkMode Mod, IUnitOfWork IsBirimi)> Acilanlar { get; } = [];

        public Exception? BeginHatasi { get; set; }

        public IUnitOfWork Begin(UnitOfWorkMode mode)
        {
            if (BeginHatasi is not null)
            {
                throw BeginHatasi;
            }

            var isBirimi = ic.Begin(mode);
            Acilanlar.Add((mode, isBirimi));
            return isBirimi;
        }
    }
}
