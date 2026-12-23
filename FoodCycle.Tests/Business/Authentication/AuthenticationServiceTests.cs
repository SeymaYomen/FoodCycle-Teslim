using System.Reflection;
using System.Security.Cryptography;
using FoodCycle.Business.Authentication;
using FoodCycle.Business.Common;
using FoodCycle.Business.Security;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.InMemory;

namespace FoodCycle.Tests.Business.Authentication;

/// <summary>
/// FR-01, BR-15, BR-17, BR-18, DD-43 (P-9, P-10, P-16): e-posta ve parola ile giriş. Çoğu test sayaçlı sahte hasher ile
/// çalışır; gerçek PBKDF2 hesabı yalnızca servis ile hasher arasındaki bağlantının sınandığı yerlerde yapılır. Sahte depo
/// testleri SQLite davranışının (e-posta karşılaştırması dahil) kanıtı değildir.
/// </summary>
[Trait("Depo", "Sahte")]
public class AuthenticationServiceTests
{
    private const string Parola = "Demo-Parola-2026!";
    private const string Eposta = "donor1@example.com";

    private static readonly PasswordHasher GercekHasher = new();
    private static readonly Lazy<string> GercekOzet = new(() => GercekHasher.Hash(Parola));

    // DD-09 rol–izin matrisi; servisin kullandığı CanPerform'dan bağımsız olarak burada yazılır.
    private static readonly Dictionary<UserRole, Permission[]> BeklenenIzinler = new()
    {
        [UserRole.Donor] = [Permission.CreateDonation, Permission.ViewOwnDonations, Permission.ViewStatistics],
        [UserRole.Recipient] =
        [
            Permission.CreateNeedRequest, Permission.ViewOwnNeedRequests, Permission.AcceptProposal,
            Permission.RejectProposal, Permission.ConfirmDelivery, Permission.ViewStatistics
        ],
        [UserRole.Volunteer] =
        [
            Permission.ClaimDeliveryTask, Permission.ReportPickedUp, Permission.ReportDroppedOff, Permission.ViewStatistics
        ],
        [UserRole.Admin] =
        [
            Permission.ManageUsers, Permission.ViewAllRecords, Permission.RunMatching, Permission.CancelAllocation,
            Permission.CloseFailedDelivery, Permission.ViewStatistics
        ]
    };

    public static TheoryData<UserRole> Roller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            veri.Add(rol);
        }

        return veri;
    }

    public static TheoryData<UserRole, Permission> RolIzinCiftleri()
    {
        var veri = new TheoryData<UserRole, Permission>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            foreach (var izin in Enum.GetValues<Permission>())
            {
                veri.Add(rol, izin);
            }
        }

        return veri;
    }

    // ---------- Oluşturma ----------

    [Fact]
    public void Yapici_NullBagimlilik_ArgumentNullException()
    {
        var ortam = new Ortam();

        Assert.Throws<ArgumentNullException>(() => new AuthenticationService(null!, ortam.Hasher));
        Assert.Throws<ArgumentNullException>(() => new AuthenticationService(ortam.Fabrika, null!));
    }

    // ---------- Başarılı giriş ----------

    [Theory]
    [MemberData(nameof(Roller))]
    public void Login_DogruEpostaVeParola_KullaniciOzetiDoner(UserRole rol)
    {
        var kullanici = TestData.NewUser(rol, 7, isActive: true);
        var ortam = new Ortam(kullanici);

        var sonuc = ortam.Servis.Login(kullanici.Email, Parola);

        Assert.True(sonuc.IsSuccess);
        Assert.Null(sonuc.Error);
        Assert.Equal(7, sonuc.Value.UserId);
        Assert.Equal(kullanici.Name, sonuc.Value.Name);
        Assert.Equal(kullanici.Email, sonuc.Value.Email);
        Assert.Equal(rol, sonuc.Value.Role);
        Assert.Equal(BeklenenIzinler[rol].Order(), sonuc.Value.Permissions.Order());
        var cagri = Assert.Single(ortam.Hasher.Cagrilar);
        Assert.Equal((Parola, kullanici.PasswordHash), (cagri.Parola, cagri.Ozet));
    }

    [Theory]
    [MemberData(nameof(RolIzinCiftleri))]
    public void Login_IzinKumesi_RolIzinMatrisiyleBirebirAyni(UserRole rol, Permission izin)
    {
        var kullanici = TestData.NewUser(rol, 1, isActive: true);
        var ortam = new Ortam(kullanici);

        var sonuc = ortam.Servis.Login(kullanici.Email, Parola);

        Assert.Equal(BeklenenIzinler[rol].Contains(izin), sonuc.Value.Permissions.Contains(izin));
    }

    [Fact]
    public void Login_GercekHasherIle_DogruParolaBasarili_YanlisParolaInvalidCredentials()
    {
        var ortam = new Ortam(Bagisci(GercekOzet.Value));
        var servis = new AuthenticationService(ortam.Fabrika, GercekHasher);

        var dogru = servis.Login(Eposta, Parola);
        var yanlis = servis.Login(Eposta, Parola + "x");

        Assert.True(dogru.IsSuccess);
        Assert.Equal(1, dogru.Value.UserId);
        KimlikBilgisiHatasi(yanlis);
    }

    // ---------- Hatalı parola ve bilinmeyen e-posta ----------

    [Fact]
    public void Login_HataliParola_InvalidCredentials()
    {
        var ortam = new Ortam(TestData.NewDonor(1));

        var sonuc = ortam.Servis.Login(Eposta, "yanlis-parola");

        KimlikBilgisiHatasi(sonuc);
        var cagri = Assert.Single(ortam.Hasher.Cagrilar);
        Assert.Equal(("yanlis-parola", "hash-donor"), (cagri.Parola, cagri.Ozet));
    }

    [Fact]
    public void Login_BilinmeyenEposta_InvalidCredentials_KuklaVerifyTamBirKezCagrilir()
    {
        var ortam = new Ortam(TestData.NewDonor(1));

        var sonuc = ortam.Servis.Login("yok@example.com", Parola);

        KimlikBilgisiHatasi(sonuc);
        var cagri = Assert.Single(ortam.Hasher.Cagrilar);
        Assert.Equal(Parola, cagri.Parola);
        Assert.StartsWith("FCPBKDF2$1$SHA256$600000$", cagri.Ozet);
    }

    [Fact]
    public void Login_BilinmeyenEpostaVeYanlisParola_AyniSonucuUretir()
    {
        var ortam = new Ortam(TestData.NewDonor(1));

        var bilinmeyen = ortam.Servis.Login("yok@example.com", "yanlis-parola");
        var yanlis = ortam.Servis.Login(Eposta, "yanlis-parola");

        Assert.Equal(bilinmeyen.IsSuccess, yanlis.IsSuccess);
        Assert.Equal(bilinmeyen.Error!.Code, yanlis.Error!.Code);
        Assert.Equal(bilinmeyen.Error.Message, yanlis.Error.Message);
        Assert.Equal(bilinmeyen.Error.FieldErrors, yanlis.Error.FieldErrors);
    }

    [Fact]
    public void Login_BilinmeyenEposta_KuklaDogrulamaSuccessDonseBileGirisBasarisizdir()
    {
        var ortam = new Ortam();
        ortam.Hasher.SabitSonuc = PasswordVerificationResult.Success;

        var sonuc = ortam.Servis.Login("yok@example.com", Parola);

        KimlikBilgisiHatasi(sonuc);
    }

    // ---------- Kukla özet: gerçek hasher tarafından ayrıştırılıp hesaba girmeli ----------

    [Fact]
    public void KuklaOzet_GercekHasherMalformedHashDonmez_ParolaKarsilastirmasinaUlasir()
    {
        // Servisin bilinmeyen kullanıcı için gerçekten gönderdiği değer yakalanır (kaynak koddan kopyalanmaz).
        var ortam = new Ortam();
        var izleyen = new SayacliHasher(GercekHasher.Verify);
        var servis = new AuthenticationService(ortam.Fabrika, izleyen);

        var sonuc = servis.Login("yok@example.com", Parola);

        KimlikBilgisiHatasi(sonuc);
        var cagri = Assert.Single(izleyen.Cagrilar);

        // Geçerli uzunluktaki bir parola için PasswordHasher.Verify, "Failed" sonucunu yalnızca biçim denetimini geçip
        // PBKDF2 çıktısını karşılaştırdıktan sonra üretir; biçim veya sınır hatası "MalformedHash" olurdu.
        Assert.InRange(cagri.Parola.Length, 1, 128);
        Assert.Equal(PasswordVerificationResult.Failed, cagri.Sonuc);
    }

    [Fact]
    public void KuklaOzet_UretimParametreleriniTasir_BozulursaGercekHasherReddeder()
    {
        var ortam = new Ortam();
        ortam.Servis.Login("yok@example.com", Parola);
        var kukla = Assert.Single(ortam.Hasher.Cagrilar).Ozet;

        var parcalar = kukla.Split('$');
        Assert.Equal(GercekOzet.Value.Split('$')[..4], parcalar[..4]);
        Assert.Equal(16, Convert.FromBase64String(parcalar[4]).Length);
        Assert.Equal(32, Convert.FromBase64String(parcalar[5]).Length);

        // Karşıt denetim: yukarıdaki testin ayırt ettiği sonuç gerçekten oluşabiliyor.
        Assert.Equal(PasswordVerificationResult.MalformedHash, GercekHasher.Verify(Parola, kukla[..^1]));
    }

    [Fact]
    public void KuklaOzet_HerBilinmeyenKullaniciIcinAynidir_VeGercekKullaniciOzetiDegildir()
    {
        var ortam = new Ortam(TestData.NewDonor(1));

        ortam.Servis.Login("yok1@example.com", Parola);
        ortam.Servis.Login("yok2@example.com", "baska-parola");

        Assert.Equal(2, ortam.Hasher.Cagrilar.Count);
        Assert.Equal(ortam.Hasher.Cagrilar[0].Ozet, ortam.Hasher.Cagrilar[1].Ozet);
        Assert.NotEqual("hash-donor", ortam.Hasher.Cagrilar[0].Ozet);
    }

    // ---------- Pasif hesap ----------

    [Theory]
    [MemberData(nameof(Roller))]
    public void Login_PasifKullaniciDogruParola_InactiveUser(UserRole rol)
    {
        var kullanici = TestData.NewUser(rol, 1, isActive: false);
        var ortam = new Ortam(kullanici);

        var sonuc = ortam.Servis.Login(kullanici.Email, Parola);

        Assert.False(sonuc.IsSuccess);
        Assert.Equal(BusinessErrorCode.InactiveUser, sonuc.Error!.Code);
        Assert.Equal(AuthenticationService.InactiveUserMessage, sonuc.Error.Message);
        Assert.Empty(sonuc.Error.FieldErrors);
        Assert.Throws<InvalidOperationException>(() => sonuc.Value);
        Assert.Single(ortam.Hasher.Cagrilar);
    }

    [Theory]
    [MemberData(nameof(Roller))]
    public void Login_PasifKullaniciYanlisParola_InvalidCredentials_PasiflikAciklanmaz(UserRole rol)
    {
        var kullanici = TestData.NewUser(rol, 1, isActive: false);
        var ortam = new Ortam(kullanici);

        var sonuc = ortam.Servis.Login(kullanici.Email, "yanlis-parola");

        KimlikBilgisiHatasi(sonuc);
        Assert.Single(ortam.Hasher.Cagrilar);
    }

    // ---------- Bozuk ve eski parola özeti ----------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Login_HasherMalformedHashDonerse_InvalidCredentials(bool aktif)
    {
        var ortam = new Ortam(TestData.NewDonor(1, aktif));
        ortam.Hasher.SabitSonuc = PasswordVerificationResult.MalformedHash;

        var sonuc = ortam.Servis.Login(Eposta, Parola);

        KimlikBilgisiHatasi(sonuc);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Login_BozukOzet_GercekHasherIle_InvalidCredentials(bool aktif)
    {
        var ortam = new Ortam(Bagisci("bozuk-ozet", isActive: aktif));
        var servis = new AuthenticationService(ortam.Fabrika, GercekHasher);

        var sonuc = servis.Login(Eposta, Parola);

        KimlikBilgisiHatasi(sonuc);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Login_EskiDusukIterasyonluOzet_ParolaDogruOlsaBileInvalidCredentials(bool aktif)
    {
        var tuz = RandomNumberGenerator.GetBytes(16);
        var ozet = Rfc2898DeriveBytes.Pbkdf2(Parola, tuz, 1_000, HashAlgorithmName.SHA256, 32);
        var eski = $"FCPBKDF2$1$SHA256$1000${Convert.ToBase64String(tuz)}${Convert.ToBase64String(ozet)}";
        var ortam = new Ortam(Bagisci(eski, isActive: aktif));
        var servis = new AuthenticationService(ortam.Fabrika, GercekHasher);

        var sonuc = servis.Login(Eposta, Parola);

        KimlikBilgisiHatasi(sonuc);
    }

    // ---------- E-posta kırpma ve büyük/küçük harf ----------

    [Theory]
    [InlineData("  donor1@example.com  ", "donor1@example.com")]
    [InlineData("\tdonor1@example.com\r\n", "donor1@example.com")]
    [InlineData(" DONOR1@Example.COM ", "DONOR1@Example.COM")]
    public void Login_EpostaYalnizcaKirpilir_HarflerDegistirilmedenDepoyaGider(string girilen, string beklenenArama)
    {
        var ortam = new Ortam(TestData.NewDonor(1));

        var sonuc = ortam.Servis.Login(girilen, Parola);

        Assert.Equal(beklenenArama, Assert.Single(ortam.Fabrika.ArananEpostalar));

        // Büyük/küçük harf duyarsız eşleşme depo sözleşmesine aittir (P-14); sonuçta saklanan yazım döner.
        Assert.True(sonuc.IsSuccess);
        Assert.Equal(Eposta, sonuc.Value.Email);
    }

    // ---------- Parola dönüştürülmez ----------

    [Theory]
    [InlineData("  bosluklu parola  ")]
    [InlineData("\tsekmeli\t")]
    [InlineData("   ")]
    public void Login_ParoladakiBosluklarKorunur(string parola)
    {
        var ortam = new Ortam(TestData.NewDonor(1));
        ortam.Hasher.DogruParola = parola;

        var sonuc = ortam.Servis.Login(Eposta, parola);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(parola, Assert.Single(ortam.Hasher.Cagrilar).Parola);
    }

    [Fact]
    public void Login_KirpilmisParola_BosluklarlaKayitliParolaylaEslesmez()
    {
        var ortam = new Ortam(TestData.NewDonor(1));
        ortam.Hasher.DogruParola = " parola ";

        var sonuc = ortam.Servis.Login(Eposta, "parola");

        KimlikBilgisiHatasi(sonuc);
    }

    // ---------- Girdi doğrulaması ve sınırlar ----------

    [Theory]
    [InlineData(null, Parola, "email")]
    [InlineData("", Parola, "email")]
    [InlineData("   ", Parola, "email")]
    [InlineData(Eposta, null, "password")]
    [InlineData(Eposta, "", "password")]
    public void Login_BosGirdi_Validation_DepoVeHasherKullanilmaz(string? eposta, string? parola, string alan)
    {
        var ortam = new Ortam(TestData.NewDonor(1));

        var sonuc = ortam.Servis.Login(eposta, parola);

        DogrulamaHatasi(ortam, sonuc, alan);
    }

    [Fact]
    public void Login_IkiAlanDaBos_IkiAlanHatasiBirlikteDoner()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.Login(null, null);

        DogrulamaHatasi(ortam, sonuc, "email", "password");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Login_254KarakterEposta_KirpmadanSonraKabulEdilir(string dolgu)
    {
        var eposta = UzunEposta(254);
        var ortam = new Ortam(Bagisci("hash-donor", eposta));

        var sonuc = ortam.Servis.Login(dolgu + eposta + dolgu, Parola);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal(eposta, sonuc.Value.Email);
    }

    [Fact]
    public void Login_255KarakterEposta_Validation()
    {
        var ortam = new Ortam();

        var sonuc = ortam.Servis.Login(UzunEposta(255), Parola);

        DogrulamaHatasi(ortam, sonuc, "email");
    }

    [Theory]
    [InlineData("a", 128)]
    [InlineData("\U0001F511", 64)] // vekil çift: 64 simge = 128 UTF-16 kod birimi
    public void Login_128KodBirimiParola_KabulEdilirVeAynenDogrulanir(string birim, int adet)
    {
        var parola = string.Concat(Enumerable.Repeat(birim, adet));
        var ortam = new Ortam(TestData.NewDonor(1));
        ortam.Hasher.DogruParola = parola;

        var sonuc = ortam.Servis.Login(Eposta, parola);

        Assert.Equal(128, parola.Length);
        Assert.True(sonuc.IsSuccess);
        Assert.Equal(parola, Assert.Single(ortam.Hasher.Cagrilar).Parola);
    }

    [Theory]
    [InlineData("a", 129, "")]
    [InlineData("\U0001F511", 64, "a")] // 65 simge ama 129 UTF-16 kod birimi
    public void Login_129KodBirimiParola_Validation(string birim, int adet, string ek)
    {
        var parola = string.Concat(Enumerable.Repeat(birim, adet)) + ek;
        var ortam = new Ortam(TestData.NewDonor(1));

        var sonuc = ortam.Servis.Login(Eposta, parola);

        Assert.Equal(129, parola.Length);
        DogrulamaHatasi(ortam, sonuc, "password");
    }

    // ---------- Sonuç modeli ----------

    [Fact]
    public void AuthenticatedUser_YalnizcaOzetAlanlariTasir_UserVeyaPasswordHashYoktur()
    {
        const BindingFlags hepsi = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        var tip = typeof(AuthenticatedUser);

        var ozellikler = tip.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).Order();
        var uyeTipleri = tip.GetProperties(hepsi).Select(p => p.PropertyType)
            .Concat(tip.GetFields(hepsi).Select(f => f.FieldType))
            .ToArray();

        Assert.Equal(["Email", "Name", "Permissions", "Role", "UserId"], ozellikler);
        Assert.DoesNotContain(uyeTipleri, t => typeof(User).IsAssignableFrom(t));
        Assert.True(tip.IsSealed);
    }

    [Fact]
    public void AuthenticatedUser_MetinGosterimindeParolaVeOzetYoktur()
    {
        var ortam = new Ortam(TestData.NewDonor(1));

        var metin = ortam.Servis.Login(Eposta, Parola).Value.ToString();

        Assert.DoesNotContain(Parola, metin);
        Assert.DoesNotContain("hash-donor", metin);
        Assert.DoesNotContain("PasswordHash", metin);
    }

    [Theory]
    [MemberData(nameof(Roller))]
    public void Permissions_DisaridanDegistirilemez(UserRole rol)
    {
        var kullanici = TestData.NewUser(rol, 1, isActive: true);
        var ortam = new Ortam(kullanici);
        var izinler = ortam.Servis.Login(kullanici.Email, Parola).Value.Permissions;
        var eklenecek = Enum.GetValues<Permission>().First(i => !izinler.Contains(i));
        var mevcut = izinler.First();

        // Küme arayüzüne dönüştürme başarısız olmalı ya da her değiştirme girişimi reddedilmelidir.
        if (izinler is ICollection<Permission> koleksiyon)
        {
            Assert.True(koleksiyon.IsReadOnly);
            Assert.Throws<NotSupportedException>(() => koleksiyon.Add(eklenecek));
            Assert.Throws<NotSupportedException>(() => koleksiyon.Remove(mevcut));
            Assert.Throws<NotSupportedException>(koleksiyon.Clear);
        }

        if (izinler is ISet<Permission> kume)
        {
            Assert.Throws<NotSupportedException>(() => kume.Add(eklenecek));
            Assert.Throws<NotSupportedException>(() => kume.UnionWith([eklenecek]));
        }

        Assert.Equal(BeklenenIzinler[rol].Order(), izinler.Order());
        Assert.Equal(BeklenenIzinler[rol].Order(), ortam.Servis.Login(kullanici.Email, Parola).Value.Permissions.Order());
    }

    // ---------- İş birimi kullanımı ve veri değişmezliği ----------

    [Theory]
    [InlineData(Eposta, Parola, true)]
    [InlineData(Eposta, "yanlis-parola", true)]
    [InlineData(Eposta, Parola, false)]
    [InlineData("yok@example.com", Parola, true)]
    public void Login_TekReadUowAcarVeKapatir_HicbirSeyYazmaz(string eposta, string parola, bool aktif)
    {
        var ortam = new Ortam(TestData.NewDonor(1, aktif), TestData.NewAdmin(4));
        var once = ortam.Depo.Snapshot();

        ortam.Servis.Login(eposta, parola);

        var isBirimi = Assert.Single(ortam.Fabrika.Acilanlar);
        Assert.Equal(UnitOfWorkMode.Read, isBirimi.Mode);
        Assert.True(isBirimi.Kapatildi);
        Assert.Equal(0, isBirimi.CommitCagrisi);
        Assert.Equal(0, ortam.Fabrika.DenetimEklemeCagrisi);
        Assert.Equal(0, ortam.Fabrika.KullaniciGuncellemeCagrisi);

        var sonra = ortam.Depo.Snapshot();
        Assert.Equal(once.Users.OrderBy(k => k.Key), sonra.Users.OrderBy(k => k.Key));
        Assert.Empty(sonra.AuditEvents);
        Assert.Equal(0, ortam.Depo.CommitCount);
    }

    [Theory]
    [InlineData(Eposta)]
    [InlineData("yok@example.com")]
    public void Login_ParolaDogrulamasi_IsBirimiKapandiktanSonraYapilir(string eposta)
    {
        var ortam = new Ortam(TestData.NewDonor(1));
        var dogrulamaSirasindaKapali = new List<bool>();
        var hasher = new SayacliHasher((_, _) =>
        {
            dogrulamaSirasindaKapali.Add(Assert.Single(ortam.Fabrika.Acilanlar).Kapatildi);
            return PasswordVerificationResult.Failed;
        });

        new AuthenticationService(ortam.Fabrika, hasher).Login(eposta, Parola);

        Assert.True(Assert.Single(dogrulamaSirasindaKapali));
    }

    // ---------- StoreBusyException ve beklenmeyen istisnalar ----------

    [Theory]
    [InlineData(HataNoktasi.Begin)]
    [InlineData(HataNoktasi.GetByEmail)]
    public void Login_StoreBusyException_StoreBusySonucunaCevrilir(HataNoktasi nokta)
    {
        const string teknikMetin = "teknik-ayrinti: database is locked";
        var ortam = new Ortam(TestData.NewDonor(1));
        ortam.Fabrika.Hata = (nokta, new StoreBusyException(teknikMetin));

        var sonuc = ortam.Servis.Login(Eposta, Parola);

        Assert.False(sonuc.IsSuccess);
        Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        Assert.False(string.IsNullOrWhiteSpace(sonuc.Error.Message));
        Assert.DoesNotContain(teknikMetin, sonuc.Error.Message);
        Assert.Empty(sonuc.Error.FieldErrors);
        Assert.Empty(ortam.Hasher.Cagrilar);
        Assert.All(ortam.Fabrika.Acilanlar, u => Assert.True(u.Kapatildi));
        Assert.Equal(nokta == HataNoktasi.Begin ? 0 : 1, ortam.Fabrika.Acilanlar.Count);
    }

    [Theory]
    [InlineData(HataNoktasi.Begin)]
    [InlineData(HataNoktasi.GetByEmail)]
    public void Login_BeklenmeyenDepoIstisnasi_Yutulmaz_IsBirimiKapatilir(HataNoktasi nokta)
    {
        var ortam = new Ortam(TestData.NewDonor(1));
        var hata = new IOException("disk hatası");
        ortam.Fabrika.Hata = (nokta, hata);

        var yakalanan = Assert.Throws<IOException>(() => ortam.Servis.Login(Eposta, Parola));

        Assert.Same(hata, yakalanan);
        Assert.Empty(ortam.Hasher.Cagrilar);
        Assert.All(ortam.Fabrika.Acilanlar, u => Assert.True(u.Kapatildi));
    }

    [Theory]
    [InlineData(Eposta)]
    [InlineData("yok@example.com")]
    public void Login_HasherIstisnasi_Yutulmaz(string eposta)
    {
        var ortam = new Ortam(TestData.NewDonor(1));
        var hata = new CryptographicException("şifreleme sağlayıcısı hatası");
        var servis = new AuthenticationService(ortam.Fabrika, new SayacliHasher((_, _) => throw hata));

        var yakalanan = Assert.Throws<CryptographicException>(() => servis.Login(eposta, Parola));

        Assert.Same(hata, yakalanan);
        Assert.All(ortam.Fabrika.Acilanlar, u => Assert.True(u.Kapatildi));
    }

    // ---------- Hata metinlerinde sızıntı yok ----------

    [Fact]
    public void HataSonuclari_ParolaVeOzetIcermez_MesajlarSabittir()
    {
        const string gizli = "Gizli-Parola-9";
        var ortam = new Ortam(TestData.NewDonor(1), TestData.NewAdmin(4, isActive: false));
        ortam.Hasher.DogruParola = gizli;

        var sonuclar = new List<OperationResult<AuthenticatedUser>>
        {
            ortam.Servis.Login("yok@example.com", gizli),
            ortam.Servis.Login(Eposta, gizli + "-yanlis"),
            ortam.Servis.Login("yonetici4@example.com", gizli),
            ortam.Servis.Login(Eposta, gizli + new string('x', 129)),
            ortam.Servis.Login("", gizli)
        };
        var kukla = ortam.Hasher.Cagrilar[0].Ozet;

        Assert.Equal("E-posta veya parola hatalı.", AuthenticationService.InvalidCredentialsMessage);
        Assert.All(sonuclar, sonuc =>
        {
            Assert.False(sonuc.IsSuccess);
            var metinler = sonuc.Error!.FieldErrors.Select(a => a.Message).Append(sonuc.Error.Message);
            Assert.All(metinler, metin =>
            {
                Assert.DoesNotContain(gizli, metin);
                Assert.DoesNotContain("hash-", metin);
                Assert.DoesNotContain(kukla, metin);
                Assert.DoesNotContain("FCPBKDF2", metin);
            });
        });
    }

    // ---------- Yardımcılar ----------

    private static Donor Bagisci(string ozet, string eposta = Eposta, bool isActive = true)
    {
        var ornek = TestData.NewDonor(1);
        return new Donor(1, ornek.Name, eposta, ozet, ornek.OrganizationName, ornek.Address, ornek.Location, isActive);
    }

    private static string UzunEposta(int uzunluk)
    {
        const string alan = "@example.com";
        return new string('a', uzunluk - alan.Length) + alan;
    }

    private static void KimlikBilgisiHatasi(OperationResult<AuthenticatedUser> sonuc)
    {
        Assert.False(sonuc.IsSuccess);
        Assert.Equal(BusinessErrorCode.InvalidCredentials, sonuc.Error!.Code);
        Assert.Equal(AuthenticationService.InvalidCredentialsMessage, sonuc.Error.Message);
        Assert.Empty(sonuc.Error.FieldErrors);
        Assert.Throws<InvalidOperationException>(() => sonuc.Value);
    }

    private static void DogrulamaHatasi(Ortam ortam, OperationResult<AuthenticatedUser> sonuc, params string[] alanlar)
    {
        Assert.False(sonuc.IsSuccess);
        Assert.Equal(BusinessErrorCode.Validation, sonuc.Error!.Code);
        Assert.Equal(alanlar, sonuc.Error.FieldErrors.Select(a => a.Field));
        Assert.Empty(ortam.Fabrika.Acilanlar);
        Assert.Empty(ortam.Hasher.Cagrilar);
    }

    public enum HataNoktasi
    {
        Begin,
        GetByEmail
    }

    /// <summary>Sahte depo, izlenen iş birimi fabrikası, sayaçlı hasher ve sınanan servis.</summary>
    private sealed class Ortam
    {
        public Ortam(params User[] kullanicilar)
        {
            Depo.SeedUsers(kullanicilar);
            Fabrika = new IzlenenFabrika(new InMemoryUnitOfWorkFactory(Depo));
            Servis = new AuthenticationService(Fabrika, Hasher);
        }

        public InMemoryStore Depo { get; } = new();

        public IzlenenFabrika Fabrika { get; }

        public SayacliHasher Hasher { get; } = new();

        public AuthenticationService Servis { get; }
    }

    /// <summary>
    /// Çağrıları kaydeden hasher. Varsayılan davranışta yalnızca <see cref="DogruParola"/> ve <c>TestData</c>'nın
    /// <c>hash-</c> önekli özeti birlikte başarılıdır; <c>Login</c> özet üretmediği için <see cref="Hash"/> desteklenmez.
    /// </summary>
    private sealed class SayacliHasher(Func<string, string, PasswordVerificationResult>? davranis = null) : IPasswordHasher
    {
        public List<(string Parola, string Ozet, PasswordVerificationResult Sonuc)> Cagrilar { get; } = [];

        public string DogruParola { get; set; } = Parola;

        public PasswordVerificationResult? SabitSonuc { get; set; }

        public string Hash(string password) => throw new NotSupportedException("Login parola özeti üretmez.");

        public PasswordVerificationResult Verify(string password, string storedHash)
        {
            var sonuc = davranis?.Invoke(password, storedHash)
                ?? SabitSonuc
                ?? (password == DogruParola && storedHash.StartsWith("hash-", StringComparison.Ordinal)
                    ? PasswordVerificationResult.Success
                    : PasswordVerificationResult.Failed);
            Cagrilar.Add((password, storedHash, sonuc));
            return sonuc;
        }
    }

    /// <summary>Sahte depo fabrikasını sarar: açılan iş birimlerini ve çağrıları sayar, istenen noktada hata fırlatır.</summary>
    private sealed class IzlenenFabrika(IUnitOfWorkFactory ic) : IUnitOfWorkFactory
    {
        public List<IzlenenIsBirimi> Acilanlar { get; } = [];

        public List<string> ArananEpostalar { get; } = [];

        public int DenetimEklemeCagrisi { get; set; }

        public int KullaniciGuncellemeCagrisi { get; set; }

        public (HataNoktasi Nokta, Exception Istisna)? Hata { get; set; }

        public IUnitOfWork Begin(UnitOfWorkMode mode)
        {
            Firlat(HataNoktasi.Begin);
            var isBirimi = new IzlenenIsBirimi(this, ic.Begin(mode));
            Acilanlar.Add(isBirimi);
            return isBirimi;
        }

        public void Firlat(HataNoktasi nokta)
        {
            if (Hata is { } hata && hata.Nokta == nokta)
            {
                throw hata.Istisna;
            }
        }
    }

    private sealed class IzlenenIsBirimi(IzlenenFabrika fabrika, IUnitOfWork ic) : IUnitOfWork
    {
        public bool Kapatildi { get; private set; }

        public int CommitCagrisi { get; private set; }

        public UnitOfWorkMode Mode => ic.Mode;

        public IUserRepository Users => new IzlenenKullaniciDeposu(fabrika, ic.Users);

        public IDonationRepository Donations => ic.Donations;

        public INeedRequestRepository NeedRequests => ic.NeedRequests;

        public IAllocationRepository Allocations => ic.Allocations;

        public IDeliveryRepository Deliveries => ic.Deliveries;

        public IAuditEventRepository AuditEvents => new IzlenenDenetimDeposu(fabrika, ic.AuditEvents);

        public void Commit()
        {
            CommitCagrisi++;
            ic.Commit();
        }

        public void Dispose()
        {
            Kapatildi = true;
            ic.Dispose();
        }
    }

    private sealed class IzlenenKullaniciDeposu(IzlenenFabrika fabrika, IUserRepository ic) : IUserRepository
    {
        public User? GetById(int id) => ic.GetById(id);

        public User? GetByEmail(string email)
        {
            fabrika.ArananEpostalar.Add(email);
            fabrika.Firlat(HataNoktasi.GetByEmail);
            return ic.GetByEmail(email);
        }

        public IReadOnlyList<User> GetAll() => ic.GetAll();

        public void Update(User user)
        {
            fabrika.KullaniciGuncellemeCagrisi++;
            ic.Update(user);
        }

        // Giriş kullanıcı eklemez; ekleme de bir kullanıcı yazımı olarak sayılır ve testler sıfır bekler.
        public User Add(User user)
        {
            fabrika.KullaniciGuncellemeCagrisi++;
            return ic.Add(user);
        }
    }

    private sealed class IzlenenDenetimDeposu(IzlenenFabrika fabrika, IAuditEventRepository ic) : IAuditEventRepository
    {
        public AuditEvent Add(AuditEvent auditEvent)
        {
            fabrika.DenetimEklemeCagrisi++;
            return ic.Add(auditEvent);
        }

        public IReadOnlyList<AuditEvent> GetByEntity(string entityType, int entityId) =>
            ic.GetByEntity(entityType, entityId);

        public IReadOnlyList<AuditEvent> GetAll() => ic.GetAll();
    }
}
