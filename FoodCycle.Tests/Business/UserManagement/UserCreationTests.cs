using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Security;
using FoodCycle.Business.UserManagement;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.InMemory;

namespace FoodCycle.Tests.Business.UserManagement;

/// <summary>
/// DD-49, FR-01…FR-04, BR-17: yetkili yöneticinin hesap oluşturması. Halka açık kayıt yoktur; hesap ve denetim olayı tek yazma iş biriminde
/// kalıcılaşır. Geri alma testleri sahte deponun iş birimi davranışını kullanır; SQLite karşılığı <c>SqliteUserCreationTests</c>'tedir.
/// </summary>
[Trait("Depo", "Sahte")]
public class UserCreationTests
{
    private const int YoneticiId = 4;
    private const string Parola = "  uzun bir başlangıç parolası  ";

    private static readonly DateTime Simdi = TestData.T0.AddHours(5);

    public static TheoryData<UserRole> Roller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            veri.Add(rol);
        }

        return veri;
    }

    private static NewUserInput Girdi(UserRole rol, string eposta = "yeni@kurum.example", string? parola = Parola) =>
        rol is UserRole.Donor or UserRole.Recipient
            ? new NewUserInput(rol, "Yeni Hesap", eposta, parola, "Yeni Kurum", "Yeni Mah. 3", 4.5, -2.25)
            : new NewUserInput(rol, "Yeni Hesap", eposta, parola);

    [Theory]
    [MemberData(nameof(Roller))]
    public void Yonetici_HerRoldeHesapOlusturur_KurumBilgisiVeOzetSaklanir(UserRole rol)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewDonor(1));

        var sonuc = ortam.Servis.CreateUser(YoneticiId, Girdi(rol, eposta: "  yeni@kurum.example  "));

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(5, sonuc.Value);
        var kayit = ortam.Depo.Snapshot().Users[5];
        Assert.Equal(rol, kayit.Role);
        Assert.Equal("Yeni Hesap", kayit.Name);
        Assert.Equal("yeni@kurum.example", kayit.Email);
        Assert.True(kayit.IsActive);
        Assert.Equal("ozet-1", kayit.PasswordHash);
        Assert.Equal([Parola], ortam.Hasher.Parolalar);
        if (rol is UserRole.Donor or UserRole.Recipient)
        {
            Assert.Equal("Yeni Kurum", kayit.OrganizationName);
            Assert.Equal("Yeni Mah. 3", kayit.Address);
            Assert.Equal(4.5, kayit.LocationX);
            Assert.Equal(-2.25, kayit.LocationY);
        }
        else
        {
            Assert.Null(kayit.OrganizationName);
            Assert.Null(kayit.Address);
            Assert.Null(kayit.LocationX);
        }
    }

    [Theory]
    [MemberData(nameof(Roller))]
    public void Olusturma_OkumaOnKontrolu_TekYazmaIsBirimi_TekCommit_VeGuvenliDenetimOlayi(UserRole rol)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));

        var yeniId = ortam.Servis.CreateUser(YoneticiId, Girdi(rol)).Value;

        Assert.Equal([UnitOfWorkMode.Read, UnitOfWorkMode.Write], ortam.Fabrika.Acilanlar.Select(a => a.Mod));
        var isBirimi = ortam.Fabrika.Acilanlar[^1].IsBirimi;
        Assert.All(ortam.Fabrika.Acilanlar, a => Assert.Throws<ObjectDisposedException>(() => a.IsBirimi.Users.GetById(1)));
        Assert.Equal(["Users.Add", "AuditEvents.Add", "Commit"], ortam.Yazimlar);
        Assert.Equal(1, ortam.Depo.CommitCount);

        var olay = Assert.Single(ortam.Depo.Snapshot().AuditEvents.Values);
        Assert.Equal(AuditEntityTypes.User, olay.EntityType);
        Assert.Equal(AuditActions.Create, olay.Action);
        Assert.Equal(YoneticiId, olay.ActorId);
        Assert.Equal(yeniId, olay.EntityId);
        Assert.Equal(Simdi, olay.Timestamp);
        Assert.Equal(DateTimeKind.Utc, olay.Timestamp.Kind);
        Assert.Contains(rol.ToString(), olay.Description);
        foreach (var hassas in new[] { "Yeni Hesap", "yeni@kurum.example", "Yeni Kurum", "Yeni Mah.", Parola.Trim(), "ozet-1" })
        {
            Assert.DoesNotContain(hassas, olay.Description, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void YeniYonetici_OlusturulduktanSonraYoneticiIzinleriyleCalisir()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewVolunteer(3));

        var yeniId = ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Admin)).Value;

        Assert.True(ortam.Servis.Deactivate(yeniId, 3).IsSuccess);
        Assert.False(ortam.Depo.Snapshot().Users[3].IsActive);
    }

    [Theory]
    [InlineData(UserRole.Donor)]
    [InlineData(UserRole.Recipient)]
    [InlineData(UserRole.Volunteer)]
    public void YoneticiOlmayanAktor_PermissionDenied_HicbirSeyYazilmaz(UserRole aktorRolu)
    {
        var aktor = TestData.NewUser(aktorRolu, 7, true);
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), aktor);

        var sonuc = ortam.Servis.CreateUser(7, Girdi(UserRole.Volunteer));

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void PasifYonetici_InactiveUser_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId, isActive: false));

        var sonuc = ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer));

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.InactiveUser);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(99)]
    public void BulunmayanAktor_PermissionDenied_HicbirSeyYazilmaz(int aktorId)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));

        var sonuc = ortam.Servis.CreateUser(aktorId, Girdi(UserRole.Volunteer));

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.PermissionDenied);
    }

    [Fact]
    public void YetkiDenetimi_GirdiDogrulamasindanOnceGelir()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewVolunteer(3));

        var sonuc = ortam.Servis.CreateUser(3, new NewUserInput(UserRole.Donor, null, "x", "kısa"));

        Assert.Equal(BusinessErrorCode.PermissionDenied, sonuc.Error!.Code);
        Assert.Empty(sonuc.Error.FieldErrors);
    }

    public static TheoryData<NewUserInput, string[]> GecersizGirdiler() => new()
    {
        { new NewUserInput((UserRole)99, "Ad", "a@kurum.example", Parola), ["role"] },
        { new NewUserInput(UserRole.Volunteer, null, "a@kurum.example", Parola), ["name"] },
        { new NewUserInput(UserRole.Volunteer, "   ", "a@kurum.example", Parola), ["name"] },
        { new NewUserInput(UserRole.Volunteer, new string('a', 201), "a@kurum.example", Parola), ["name"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", null, Parola), ["email"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", "   ", Parola), ["email"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", "kurum.example", Parola), ["email"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", "a b@kurum.example", Parola), ["email"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", new string('a', 241) + "@kurum.example", Parola), ["email"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", "a@kurum.example", null), ["password"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", "a@kurum.example", ""), ["password"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", "a@kurum.example", new string('p', 14)), ["password"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", "a@kurum.example", new string('p', 129)), ["password"] },
        { new NewUserInput(UserRole.Donor, "Ad", "a@kurum.example", Parola), ["organizationName", "address", "location"] },
        { new NewUserInput(UserRole.Recipient, "Ad", "a@kurum.example", Parola, "  ", "Adres", 1, 2), ["organizationName"] },
        { new NewUserInput(UserRole.Recipient, "Ad", "a@kurum.example", Parola, "Kurum", null, 1, 2), ["address"] },
        { new NewUserInput(UserRole.Recipient, "Ad", "a@kurum.example", Parola, "Kurum", new string('a', 301), 1, 2), ["address"] },
        { new NewUserInput(UserRole.Donor, "Ad", "a@kurum.example", Parola, "Kurum", "Adres", 1, null), ["location"] },
        { new NewUserInput(UserRole.Donor, "Ad", "a@kurum.example", Parola, "Kurum", "Adres", double.NaN, 2), ["location"] },
        { new NewUserInput(UserRole.Donor, "Ad", "a@kurum.example", Parola, "Kurum", "Adres", 1, double.PositiveInfinity), ["location"] },
        { new NewUserInput(UserRole.Volunteer, "Ad", "a@kurum.example", Parola, "Kurum"), ["organizationName"] },
        { new NewUserInput(UserRole.Admin, "Ad", "a@kurum.example", Parola, LocationX: 1), ["organizationName"] },
        { new NewUserInput(UserRole.Donor, null, "x", "kısa"), ["name", "email", "password", "organizationName", "address", "location"] }
    };

    [Theory]
    [MemberData(nameof(GecersizGirdiler))]
    public void GecersizGirdi_AlanHatalari_HicbirSeyYazilmaz_ParolaOzetlenmez(NewUserInput girdi, string[] alanlar)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));

        var sonuc = ortam.Servis.CreateUser(YoneticiId, girdi);

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Equal(alanlar, sonuc.Error!.FieldErrors.Select(h => h.Field).ToArray());
        if (girdi.Password is { Length: > 0 } parola)
        {
            Assert.All(sonuc.Error.FieldErrors, h => Assert.DoesNotContain(parola, h.Message, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("donor1@example.com")]
    [InlineData("DONOR1@EXAMPLE.COM")]
    [InlineData("  Donor1@Example.Com ")]
    public void AyniEposta_HarfYazimindanBagimsiz_ReddedilirP14(string eposta)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewDonor(1));

        var sonuc = ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer, eposta));

        Reddedildi(ortam, sonuc.Error, BusinessErrorCode.Validation);
        Assert.Equal("email", Assert.Single(sonuc.Error!.FieldErrors).Field);
        Assert.Equal(2, ortam.Depo.Snapshot().Users.Count);
    }

    [Fact]
    public void PasifHesabinEpostasi_DeKullanilamaz()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId), TestData.NewVolunteer(3, isActive: false));

        var sonuc = ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer, "gonullu3@example.com"));

        Assert.Equal("email", Assert.Single(sonuc.Error!.FieldErrors).Field);
    }

    [Fact]
    public void Parola_KirpilmadanOzetlenir_15KodNoktasiYeterli()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));
        const string parola = " onuc harfli12 ";

        Assert.True(ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer, parola: parola)).IsSuccess);

        Assert.Equal([parola], ortam.Hasher.Parolalar);
    }

    [Theory]
    [InlineData("Users.Add")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void YazmaHatasi_Gizlenmez_HesapVeOlayKalicilasmaz(string nokta)
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));
        ortam.HataNoktasi = (nokta, new InvalidOperationException("teknik ayrıntı"));

        Assert.Throws<InvalidOperationException>(() => ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer)));

        HicbirSeyKalicilasmadi(ortam);

        ortam.HataNoktasi = null;
        Assert.True(ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer)).IsSuccess);
        Assert.Equal(2, ortam.Depo.Snapshot().Users.Count);
    }

    [Theory]
    [InlineData("Users.Add")]
    [InlineData("AuditEvents.Add")]
    [InlineData("Commit")]
    public void DepoMesgul_StoreBusy_TeknikMetinSizmaz_HicbirSeyKalicilasmaz(string nokta)
    {
        const string teknikMetin = "database is locked (Data Source=C:\\gizli\\yol.db)";
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));
        ortam.HataNoktasi = (nokta, new StoreBusyException(teknikMetin));

        var sonuc = ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer));

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain("gizli", sonuc.Error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("locked", sonuc.Error.Message, StringComparison.OrdinalIgnoreCase);
        HicbirSeyKalicilasmadi(ortam);
    }

    [Fact]
    public void Begin_DepoMesgul_StoreBusy()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));
        ortam.Fabrika.BeginHatasi = new StoreBusyException("kilitli");

        Assert.Equal(BusinessErrorCode.StoreBusy, ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer)).Error!.Code);
        Assert.Empty(ortam.Hasher.Parolalar);
    }

    [Fact]
    public void Olusturma_OlusturanYoneticininKaydiniDegistirmez()
    {
        var yonetici = TestData.NewAdmin(YoneticiId);
        var ortam = new Ortam(yonetici, TestData.NewDonor(1));
        var once = ortam.Depo.Snapshot().Users.Values.OrderBy(k => k.Id).ToList();

        ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Recipient));

        var sonra = ortam.Depo.Snapshot().Users.Values.Where(k => k.Id != 5).OrderBy(k => k.Id).ToList();
        Assert.Equal(once, sonra);
    }

    [Fact]
    public void NullGirdi_Ve_NullBagimlilik_Reddedilir()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));

        Assert.Throws<ArgumentNullException>(() => ortam.Servis.CreateUser(YoneticiId, null!));
        Assert.Throws<ArgumentNullException>(() => new UserManagementService(ortam.Fabrika, ortam.Saat, null!));
    }

    [Fact]
    public void GirdininMetinselGosterimi_ParolayiIcermez()
    {
        var metin = Girdi(UserRole.Volunteer).ToString();

        Assert.DoesNotContain(Parola.Trim(), metin, StringComparison.Ordinal);
        Assert.Contains("Volunteer", metin, StringComparison.Ordinal);
    }

    private static void Reddedildi(Ortam ortam, BusinessError? hata, BusinessErrorCode kod)
    {
        Assert.NotNull(hata);
        Assert.Equal(kod, hata.Code);
        Assert.False(string.IsNullOrWhiteSpace(hata.Message));
        Assert.DoesNotContain(Parola.Trim(), hata.Message, StringComparison.Ordinal);
        Assert.Empty(ortam.Yazimlar);
        Assert.Equal(0, ortam.Depo.CommitCount);
        Assert.Empty(ortam.Depo.Snapshot().AuditEvents);
        Assert.Empty(ortam.Hasher.Parolalar);
        var (_, isBirimi) = Assert.Single(ortam.Fabrika.Acilanlar);
        Assert.Throws<ObjectDisposedException>(() => isBirimi.Users.GetById(1));
    }

    private static void HicbirSeyKalicilasmadi(Ortam ortam)
    {
        Assert.Single(ortam.Depo.Snapshot().Users);
        Assert.Empty(ortam.Depo.Snapshot().AuditEvents);
        Assert.Equal(0, ortam.Depo.CommitCount);
        Assert.Single(ortam.Fabrika.Acilanlar, a => a.Mod == UnitOfWorkMode.Write);
        Assert.All(ortam.Fabrika.Acilanlar, a => Assert.Throws<ObjectDisposedException>(() => a.IsBirimi.Users.GetById(1)));
    }

    [Fact]
    public void ParolaOzeti_AcikIsBirimiYokkenUretilir_YazmaKilidiOzetBoyuncaTutulmaz()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));
        var acikIsBirimleri = new List<UnitOfWorkMode>();
        ortam.Hasher.HashAninda = () => acikIsBirimleri.AddRange(ortam.Fabrika.Acilanlar.Where(a => !Kapali(a.IsBirimi)).Select(a => a.Mod));

        Assert.True(ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer)).IsSuccess);

        Assert.Single(ortam.Hasher.Parolalar);
        Assert.Empty(acikIsBirimleri);
    }

    [Fact]
    public void OzetSirasindaAyniEpostaKaydedilirse_YazmaAsamasindaReddedilir_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));
        ortam.Hasher.HashAninda = () => ortam.Depo.SeedUsers(new Volunteer(7, "Başka Gönüllü", "YENI@kurum.example", "hash-baska", true));

        var sonuc = ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer));

        Assert.Equal(BusinessErrorCode.Validation, sonuc.Error!.Code);
        Assert.Contains(sonuc.Error.FieldErrors, h => h.Field == "email");
        Assert.Equal(2, ortam.Depo.Snapshot().Users.Count);
        Assert.Empty(ortam.Depo.Snapshot().AuditEvents);
        Assert.Empty(ortam.Yazimlar);
    }

    [Fact]
    public void OzetSirasindaYoneticiPasiflestirilirse_YazmaAsamasindaReddedilir_HicbirSeyYazilmaz()
    {
        var ortam = new Ortam(TestData.NewAdmin(YoneticiId));
        ortam.Hasher.HashAninda = () =>
        {
            // Başka bir işlem, iki aşama arasında yöneticiyi pasifleştirir (kayıtlı fabrikanın dışında, ayrı bir iş birimiyle).
            using var baska = new InMemoryUnitOfWorkFactory(ortam.Depo).Begin(UnitOfWorkMode.Write);
            var kayit = baska.Users.GetById(YoneticiId)!;
            kayit.Deactivate();
            baska.Users.Update(kayit);
            baska.Commit();
        };

        var sonuc = ortam.Servis.CreateUser(YoneticiId, Girdi(UserRole.Volunteer));

        Assert.Equal(BusinessErrorCode.InactiveUser, sonuc.Error!.Code);
        Assert.Single(ortam.Depo.Snapshot().Users);
        Assert.Empty(ortam.Depo.Snapshot().AuditEvents);
        Assert.Equal(["Users.Update", "Commit"], ortam.Yazimlar);
    }

    private static bool Kapali(IUnitOfWork isBirimi)
    {
        try
        {
            isBirimi.Users.GetById(1);
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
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
            Fabrika = new KayitliFabrika(new InMemoryUnitOfWorkFactory(Depo));
            Servis = new UserManagementService(Fabrika, Saat, Hasher);
        }

        public InMemoryStore Depo { get; } = new();

        public KayitliFabrika Fabrika { get; }

        public FakeTimeProvider Saat { get; } = new(new DateTimeOffset(Simdi));

        public SayacliHasher Hasher { get; } = new();

        public UserManagementService Servis { get; }

        public List<string> Yazimlar { get; } = [];

        public (string Yazim, Exception Istisna)? HataNoktasi { get; set; }
    }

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

    private sealed class SayacliHasher : IPasswordHasher
    {
        public List<string> Parolalar { get; } = [];

        /// <summary>Özet üretilirken çalışır: o andaki açık iş birimlerini gözlemek veya araya giren bir değişikliği taklit etmek için.</summary>
        public Action? HashAninda { get; set; }

        public string Hash(string password)
        {
            Parolalar.Add(password);
            HashAninda?.Invoke();
            return $"ozet-{Parolalar.Count}";
        }

        public PasswordVerificationResult Verify(string password, string storedHash) => PasswordVerificationResult.Failed;
    }
}
