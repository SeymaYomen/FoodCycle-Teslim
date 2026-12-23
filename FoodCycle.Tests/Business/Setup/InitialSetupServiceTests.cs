using FoodCycle.Business.Common;
using FoodCycle.Business.Security;
using FoodCycle.Business.Setup;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.InMemory;

namespace FoodCycle.Tests.Business.Setup;

/// <summary>
/// DD-47: güvenli ilk yönetici kurulumu. Sahte depo kullanılır; eş zamanlı kurulumun ve geri almanın gerçek SQLite kanıtı
/// <c>SqliteInitialSetupTests</c> içindedir.
/// </summary>
[Trait("Depo", "Sahte")]
public class InitialSetupServiceTests
{
    private const string Ad = "İlk Yönetici";
    private const string Eposta = "yonetici@kurum.example";
    private const string Parola = "  Gizli parola 1  ";

    [Fact]
    public void Durum_KullaniciYoksa_KurulumGerekir()
    {
        var (servis, _, _, _) = Kur();

        var sonuc = servis.GetStatus();

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(InitialSetupStatus.SetupRequired, sonuc.Value);
    }

    [Fact]
    public void Durum_AktifYoneticiVarsa_Hazir()
    {
        var (servis, _, _, _) = Kur(TestData.NewDonor(1), TestData.NewAdmin(4, isActive: false), TestData.NewAdmin(5));

        Assert.Equal(InitialSetupStatus.Ready, servis.GetStatus().Value);
    }

    public static TheoryData<string, User[]> AktifYoneticisizVeriler() => new()
    {
        { "yalnız pasif yönetici", [TestData.NewAdmin(4, isActive: false)] },
        { "yönetici yok", [TestData.NewDonor(1), TestData.NewRecipient(2), TestData.NewVolunteer(3)] },
        { "pasif yönetici ve aktif gönüllü", [TestData.NewAdmin(4, isActive: false), TestData.NewVolunteer(3)] }
    };

    [Theory]
    [MemberData(nameof(AktifYoneticisizVeriler))]
    public void Durum_KullaniciVarAmaAktifYoneticiYoksa_KurtarmaGerekir_KurulumAcilmaz(string _, User[] kullanicilar)
    {
        var (servis, harness, depo, hasher) = Kur(kullanicilar);
        var once = harness.Anlik();

        Assert.Equal(InitialSetupStatus.RecoveryRequired, servis.GetStatus().Value);

        // Kurtarma gereken durumda da kurulum yeni yönetici oluşturmaz (sessiz kurtarma yok).
        var kurulum = servis.CreateInitialAdmin(Ad, Eposta, Parola);
        Assert.Equal(BusinessErrorCode.InvalidState, kurulum.Error!.Code);
        Assert.Equal(once.Users.Keys.Order(), harness.Anlik().Users.Keys.Order());
        Assert.Equal(1, depo.Cagri);
        Assert.Equal(1, hasher.HashCagrisi);
    }

    [Fact]
    public void Durum_OkumaIsBirimiKullanir_HicbirSeyYazmaz()
    {
        var (servis, harness, _, _) = Kur(TestData.NewAdmin(4));

        servis.GetStatus();

        var (mod, isBirimi) = Assert.Single(harness.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Read, mod);
        ServiceHarness.IsBirimiKapali(isBirimi);
        Assert.Empty(harness.Yazimlar);
        Assert.Equal(0, harness.Commits);
    }

    [Fact]
    public void Durum_DepoMesgulse_StoreBusy()
    {
        var (servis, harness, _, _) = Kur();
        harness.Fabrika.BeginHatasi = new StoreBusyException("kilit");

        var sonuc = servis.GetStatus();

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain("kilit", sonuc.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Kurulum_BosVeriTabaninda_IlkYoneticiyiOlusturur()
    {
        var (servis, harness, depo, hasher) = Kur();

        var sonuc = servis.CreateInitialAdmin("  " + Ad + " ", "  " + Eposta + "  ", Parola);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(InitialSetupService.InitialAdminId, sonuc.Value);
        var kayit = Assert.Single(harness.Anlik().Users.Values);
        Assert.Equal(InitialSetupService.InitialAdminId, kayit.Id);
        Assert.Equal(UserRole.Admin, kayit.Role);
        Assert.True(kayit.IsActive);
        Assert.Equal(Ad, kayit.Name);
        Assert.Equal(Eposta, kayit.Email);
        Assert.Equal("ozet-1", kayit.PasswordHash);
        Assert.Equal(1, depo.Cagri);

        // Parola girişteki gibi kırpılmadan özetlenir; açık metin saklanmaz.
        Assert.Equal([Parola], hasher.Parolalar);
        Assert.DoesNotContain(harness.Anlik().Users.Values, u => u.PasswordHash.Contains("Gizli", StringComparison.Ordinal));
    }

    [Fact]
    public void Kurulum_DenetimKaydiYazmaz_SahteAktorUretmez()
    {
        var (servis, harness, _, _) = Kur();

        servis.CreateInitialAdmin(Ad, Eposta, Parola);

        Assert.Empty(harness.Anlik().AuditEvents);
        Assert.DoesNotContain("AuditEvents.Add", harness.Yazimlar);
    }

    [Fact]
    public void Kurulum_OlusturulanYonetici_YoneticiIzinlerineSahiptir()
    {
        var (servis, harness, _, _) = Kur();

        servis.CreateInitialAdmin(Ad, Eposta, Parola);

        using var uow = harness.IcFabrika.Begin(UnitOfWorkMode.Read);
        var yonetici = uow.Users.GetById(InitialSetupService.InitialAdminId);
        Assert.IsType<Admin>(yonetici);
        Assert.True(yonetici.CanPerform(Permission.ManageUsers));
        Assert.Equal(InitialSetupStatus.Ready, servis.GetStatus().Value);
    }

    [Fact]
    public void Kurulum_IkinciKez_Reddedilir_IlkHesapDegismez()
    {
        var (servis, harness, _, _) = Kur();
        Assert.True(servis.CreateInitialAdmin(Ad, Eposta, Parola).IsSuccess);
        var once = harness.Anlik().Users[InitialSetupService.InitialAdminId];

        var ikinci = servis.CreateInitialAdmin("Başka", "baska@kurum.example", "başka bir uzun parola");

        Assert.Equal(BusinessErrorCode.InvalidState, ikinci.Error!.Code);
        var kayit = Assert.Single(harness.Anlik().Users.Values);
        Assert.Equal(once, kayit);
    }

    [Fact]
    public void Kurulum_UretimDisiVeriTabaninda_Reddedilir_ParolaOzetlenmez()
    {
        var (servis, harness, depo, hasher) = Kur(uretim: false);

        var sonuc = servis.CreateInitialAdmin(Ad, Eposta, Parola);

        Assert.Equal(BusinessErrorCode.InvalidState, sonuc.Error!.Code);
        Assert.Empty(harness.Anlik().Users);
        Assert.Equal(0, depo.Cagri);
        Assert.Equal(0, hasher.HashCagrisi);
    }

    public static TheoryData<string?, string?, string?, string[]> GecersizGirdiler() => new()
    {
        { null, Eposta, Parola, ["name"] },
        { "   ", Eposta, Parola, ["name"] },
        { Ad, null, Parola, ["email"] },
        { Ad, "   ", Parola, ["email"] },
        { Ad, "yonetici", Parola, ["email"] },
        { Ad, "yo netici@kurum.example", Parola, ["email"] },
        { Ad, "yonetici@@kurum.example", Parola, ["email"] },
        { Ad, new string('a', 241) + "@kurum.example", Parola, ["email"] },
        { Ad, Eposta, null, ["password"] },
        { Ad, Eposta, "", ["password"] },
        { Ad, Eposta, new string('p', 129), ["password"] },
        { Ad, Eposta, new string('p', 14), ["password"] },
        { Ad, Eposta, "  kısa parola ", ["password"] },
        { null, "gecersiz", "", ["name", "email", "password"] }
    };

    [Theory]
    [MemberData(nameof(GecersizGirdiler))]
    public void Kurulum_GecersizGirdi_AlanHatasiVerir_HicbirSeyYazmaz(string? ad, string? eposta, string? parola, string[] alanlar)
    {
        var (servis, harness, depo, hasher) = Kur();

        var sonuc = servis.CreateInitialAdmin(ad, eposta, parola);

        Assert.Equal(BusinessErrorCode.Validation, sonuc.Error!.Code);
        Assert.Equal(alanlar, sonuc.Error.FieldErrors.Select(h => h.Field).ToArray());
        Assert.Empty(harness.Anlik().Users);
        Assert.Equal(0, depo.Cagri);
        Assert.Equal(0, hasher.HashCagrisi);
        if (parola is { Length: > 0 })
        {
            Assert.DoesNotContain(sonuc.Error.FieldErrors, h => h.Message.Contains(parola, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Kurulum_EnAz15KodNoktasi_KirpilmadanKabulEdilir()
    {
        // 13 harf + baştaki ve sondaki boşluk = 15 kod noktası; kırpılsaydı 13 olur ve reddedilirdi (DD-49).
        const string parola = " onuc harfli12 ";
        Assert.Equal(15, parola.Length);
        var (servis, _, _, hasher) = Kur();

        var sonuc = servis.CreateInitialAdmin(Ad, Eposta, parola);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(parola, Assert.Single(hasher.Parolalar));
    }

    [Fact]
    public void Kurulum_SinirDegerleri_Kabul()
    {
        var eposta254 = new string('a', 240) + "@kurum.example";
        Assert.Equal(254, eposta254.Length);
        var (servis, harness, _, hasher) = Kur();

        var sonuc = servis.CreateInitialAdmin(Ad, eposta254, new string('p', 128));

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(eposta254, Assert.Single(harness.Anlik().Users.Values).Email);
        Assert.Equal(128, Assert.Single(hasher.Parolalar).Length);
    }

    [Fact]
    public void Kurulum_DepoMesgulse_StoreBusy_HicbirSeyYazmaz()
    {
        var (servis, harness, depo, _) = Kur();
        depo.Hata = new StoreBusyException("veritabanı kilitli: C:\\gizli\\yol.db");

        var sonuc = servis.CreateInitialAdmin(Ad, Eposta, Parola);

        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.DoesNotContain("gizli", sonuc.Error.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Anlik().Users);
    }

    [Fact]
    public void Kurulum_BeklenmeyenTeknikHata_Gizlenmez()
    {
        var (servis, _, depo, _) = Kur();
        depo.Hata = new InvalidOperationException("disk hatası");

        Assert.Throws<InvalidOperationException>(() => servis.CreateInitialAdmin(Ad, Eposta, Parola));
    }

    [Fact]
    public void Kurucu_NullBagimlilik_Reddedilir()
    {
        var harness = new ServiceHarness();
        var depo = new SahteKurulumDeposu(harness.Depo, uretim: true);
        var hasher = new SayacliHasher();

        Assert.Throws<ArgumentNullException>(() => new InitialSetupService(null!, depo, hasher));
        Assert.Throws<ArgumentNullException>(() => new InitialSetupService(harness.Fabrika, null!, hasher));
        Assert.Throws<ArgumentNullException>(() => new InitialSetupService(harness.Fabrika, depo, null!));
    }

    private static (InitialSetupService Servis, ServiceHarness Harness, SahteKurulumDeposu Depo, SayacliHasher Hasher) Kur(
        params User[] kullanicilar) => Kur(uretim: true, kullanicilar);

    private static (InitialSetupService Servis, ServiceHarness Harness, SahteKurulumDeposu Depo, SayacliHasher Hasher) Kur(
        bool uretim,
        params User[] kullanicilar)
    {
        var harness = new ServiceHarness(kullanicilar);
        var depo = new SahteKurulumDeposu(harness.Depo, uretim);
        var hasher = new SayacliHasher();
        return (new InitialSetupService(harness.Fabrika, depo, hasher), harness, depo, hasher);
    }

    /// <summary>Sahte depoda "tablo boşsa ekle"; SQLite uygulamasıyla aynı sözleşme (tek yazım kilidi altında denetim ve ekleme).</summary>
    private sealed class SahteKurulumDeposu(InMemoryStore depo, bool uretim) : IInitialSetupStore
    {
        public int Cagri { get; private set; }

        public Exception? Hata { get; set; }

        public bool IsProductionDatabase => uretim;

        public bool TryAddFirstUser(User user)
        {
            Cagri++;
            if (Hata is not null)
            {
                throw Hata;
            }

            if (!uretim)
            {
                throw new InvalidOperationException("Üretim dışı.");
            }

            if (depo.Snapshot().Users.Count > 0)
            {
                return false;
            }

            depo.SeedUsers(user);
            return true;
        }
    }

    private sealed class SayacliHasher : IPasswordHasher
    {
        public int HashCagrisi => Parolalar.Count;

        public List<string> Parolalar { get; } = [];

        public string Hash(string password)
        {
            Parolalar.Add(password);
            return $"ozet-{Parolalar.Count}";
        }

        public PasswordVerificationResult Verify(string password, string storedHash) => PasswordVerificationResult.Failed;
    }
}
