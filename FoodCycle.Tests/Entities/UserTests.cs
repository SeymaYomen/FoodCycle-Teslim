using System.Reflection;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Tests.Entities;

public class UserTests
{
    private const string GecerliAd = "Ayşe Yılmaz";
    private const string GecerliEmail = "ayse@example.com";
    private const string GecerliOzet = "AQAAAAEAACcQAAAAEJ0+ornek-ozet";
    private const string GecerliKurum = "Merkez Fırın";
    private const string GecerliAdres = "Atatürk Cad. No:1";

    private static readonly Location GecerliKonum = new(3, 4);

    private static User Olustur(
        UserRole rol,
        int id = 1,
        string name = GecerliAd,
        string email = GecerliEmail,
        string passwordHash = GecerliOzet,
        bool isActive = true) => rol switch
        {
            UserRole.Donor => new Donor(id, name, email, passwordHash, GecerliKurum, GecerliAdres, GecerliKonum, isActive),
            UserRole.Recipient => new Recipient(id, name, email, passwordHash, GecerliKurum, GecerliAdres, GecerliKonum, isActive),
            UserRole.Volunteer => new Volunteer(id, name, email, passwordHash, isActive),
            UserRole.Admin => new Admin(id, name, email, passwordHash, isActive),
            _ => throw new ArgumentOutOfRangeException(nameof(rol))
        };

    public static TheoryData<UserRole> TumRoller() => new(Enum.GetValues<UserRole>());

    // --- Rol: somut alt sınıfın türünden gelir ---

    [Fact]
    public void Donor_RolDonordur() => Assert.Equal(UserRole.Donor, Olustur(UserRole.Donor).Role);

    [Fact]
    public void Recipient_RolRecipientTir() => Assert.Equal(UserRole.Recipient, Olustur(UserRole.Recipient).Role);

    [Fact]
    public void Volunteer_RolVolunteerdir() => Assert.Equal(UserRole.Volunteer, Olustur(UserRole.Volunteer).Role);

    [Fact]
    public void Admin_RolAdmindir() => Assert.Equal(UserRole.Admin, Olustur(UserRole.Admin).Role);

    [Fact]
    public void TemelSinifUzerindenKullanimda_Roller_BirbirindenFarklidir()
    {
        User[] kullanicilar = Enum.GetValues<UserRole>().Select(rol => Olustur(rol)).ToArray();

        Assert.Equal(Enum.GetValues<UserRole>(), kullanicilar.Select(k => k.Role));
    }

    [Fact]
    public void Role_VeId_DisaridanDegistirilemez()
    {
        Assert.Null(typeof(User).GetProperty(nameof(User.Role))!.SetMethod);
        Assert.Null(typeof(User).GetProperty(nameof(User.Id))!.SetMethod);

        // Alt sınıflar Role'ü yalnızca okunur olarak geçersiz kılar; setter eklemezler.
        foreach (Type tip in new[] { typeof(Donor), typeof(Recipient), typeof(Volunteer), typeof(Admin) })
        {
            PropertyInfo? rol = tip.GetProperty(nameof(User.Role), BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            Assert.NotNull(rol);
            Assert.Null(rol.SetMethod);
        }

        // Id'nin arka plan alanı yalnızca oluşturucuda atanabilir.
        FieldInfo[] alanlar = typeof(User)
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Where(a => a.Name.Contains($"<{nameof(User.Id)}>"))
            .ToArray();
        Assert.Single(alanlar);
        Assert.True(alanlar[0].IsInitOnly);
    }

    [Fact]
    public void AdEpostaVeParolaOzeti_OlusturulduktanSonraDegistirilemez()
    {
        Assert.Null(typeof(User).GetProperty(nameof(User.Name))!.SetMethod);
        Assert.Null(typeof(User).GetProperty(nameof(User.Email))!.SetMethod);
        Assert.Null(typeof(User).GetProperty(nameof(User.PasswordHash))!.SetMethod);
    }

    // --- Kalıtım yapısı ---

    [Fact]
    public void UserVeOrganizationUser_Soyuttur()
    {
        Assert.True(typeof(User).IsAbstract);
        Assert.True(typeof(OrganizationUser).IsAbstract);
    }

    [Fact]
    public void KalitimYapisi_BeklenenSekildedir()
    {
        Assert.Equal(typeof(User), typeof(OrganizationUser).BaseType);
        Assert.Equal(typeof(OrganizationUser), typeof(Donor).BaseType);
        Assert.Equal(typeof(OrganizationUser), typeof(Recipient).BaseType);
        Assert.Equal(typeof(User), typeof(Volunteer).BaseType);
        Assert.Equal(typeof(User), typeof(Admin).BaseType);
    }

    [Fact]
    public void OrganizationUser_YalnizcaDonorVeRecipientIcinKullanilir()
    {
        HashSet<Type> turemis = typeof(OrganizationUser).Assembly
            .GetTypes()
            .Where(t => t.IsSubclassOf(typeof(OrganizationUser)))
            .ToHashSet();

        Assert.Equal(new HashSet<Type> { typeof(Donor), typeof(Recipient) }, turemis);
        Assert.False(typeof(OrganizationUser).IsAssignableFrom(typeof(Volunteer)));
        Assert.False(typeof(OrganizationUser).IsAssignableFrom(typeof(Admin)));
    }

    [Fact]
    public void Location_YalnizcaOrganizationUserUzerindedir()
    {
        Assert.NotNull(typeof(OrganizationUser).GetProperty(nameof(OrganizationUser.Location)));

        // Location, OrganizationUser'ın alt sınıflarında yeniden tanımlanmaz; User, Volunteer ve Admin'de yoktur.
        Assert.Null(typeof(User).GetProperty("Location"));
        Assert.Null(typeof(Volunteer).GetProperty("Location"));
        Assert.Null(typeof(Admin).GetProperty("Location"));
    }

    // --- Kimlik ---

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(int.MaxValue)]
    public void Id_SifirVePozitifDegerleriKabulEder(int id)
    {
        foreach (UserRole rol in Enum.GetValues<UserRole>())
        {
            Assert.Equal(id, Olustur(rol, id: id).Id);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Id_NegatifDegeriReddeder(int id)
    {
        foreach (UserRole rol in Enum.GetValues<UserRole>())
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Olustur(rol, id: id));
        }
    }

    // --- Zorunlu alanlar ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Ad_BosDegeriReddeder(string? ad)
    {
        foreach (UserRole rol in Enum.GetValues<UserRole>())
        {
            Assert.ThrowsAny<ArgumentException>(() => Olustur(rol, name: ad!));
        }
    }

    [Fact]
    public void Ad_BastakiVeSondakiBosluklariTemizler()
    {
        Assert.Equal("Ayşe Yılmaz", Olustur(UserRole.Admin, name: "  Ayşe Yılmaz \t").Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ayse")]
    [InlineData("ayse@")]
    [InlineData("@example.com")]
    [InlineData("ayse@example")]
    [InlineData("ayse@.com")]
    [InlineData("ayse@example.")]
    [InlineData("ayse@@example.com")]
    [InlineData("ay se@example.com")]
    [InlineData("ayse@exa mple.com")]
    public void Eposta_GecersizDegeriReddeder(string? eposta)
    {
        foreach (UserRole rol in Enum.GetValues<UserRole>())
        {
            Assert.ThrowsAny<ArgumentException>(() => Olustur(rol, email: eposta!));
        }
    }

    [Theory]
    [InlineData("ayse@example.com")]
    [InlineData("a.b-c_d+e@mail.example.org")]
    [InlineData("  ayse@example.com  ")]
    public void Eposta_GecerliDegeriKabulEderVeBosluklariTemizler(string eposta)
    {
        Assert.Equal(eposta.Trim(), Olustur(UserRole.Volunteer, email: eposta).Email);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ParolaOzeti_BosDegeriReddeder(string? ozet)
    {
        foreach (UserRole rol in Enum.GetValues<UserRole>())
        {
            Assert.ThrowsAny<ArgumentException>(() => Olustur(rol, passwordHash: ozet!));
        }
    }

    [Fact]
    public void ParolaOzeti_VerilenDegerdenDegistirilmedenSaklanir()
    {
        Assert.Equal(GecerliOzet, Olustur(UserRole.Donor).PasswordHash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void KurumAdi_BosDegeriReddeder(string? kurumAdi)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            new Donor(1, GecerliAd, GecerliEmail, GecerliOzet, kurumAdi!, GecerliAdres, GecerliKonum));
        Assert.ThrowsAny<ArgumentException>(() =>
            new Recipient(1, GecerliAd, GecerliEmail, GecerliOzet, kurumAdi!, GecerliAdres, GecerliKonum));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Adres_BosDegeriReddeder(string? adres)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            new Donor(1, GecerliAd, GecerliEmail, GecerliOzet, GecerliKurum, adres!, GecerliKonum));
        Assert.ThrowsAny<ArgumentException>(() =>
            new Recipient(1, GecerliAd, GecerliEmail, GecerliOzet, GecerliKurum, adres!, GecerliKonum));
    }

    [Fact]
    public void Kurum_BilgileriVeKonumuSaklar()
    {
        var bagisci = new Donor(7, GecerliAd, GecerliEmail, GecerliOzet, "  Merkez Fırın ", " Atatürk Cad. No:1 ", new Location(0, 0));
        var alici = new Recipient(8, GecerliAd, GecerliEmail, GecerliOzet, GecerliKurum, GecerliAdres, new Location(6, 8));

        Assert.Equal("Merkez Fırın", bagisci.OrganizationName);
        Assert.Equal("Atatürk Cad. No:1", bagisci.Address);
        Assert.Equal(new Location(0, 0), bagisci.Location);
        Assert.Equal(new Location(6, 8), alici.Location);
        Assert.Equal(10.0, alici.Location.DistanceTo(bagisci.Location), precision: 10);
    }

    // --- Aktiflik ---

    [Theory]
    [MemberData(nameof(TumRoller))]
    public void IsActive_VarsayilanOlarakAktiftir(UserRole rol)
    {
        Assert.True(Olustur(rol).IsActive);
    }

    [Theory]
    [MemberData(nameof(TumRoller))]
    public void IsActive_PasifOlusturulabilir(UserRole rol)
    {
        Assert.False(Olustur(rol, isActive: false).IsActive);
    }

    [Theory]
    [MemberData(nameof(TumRoller))]
    public void Deactivate_AktifHesabiPasiflestirir(UserRole rol)
    {
        User kullanici = Olustur(rol);

        kullanici.Deactivate();

        Assert.False(kullanici.IsActive);
    }

    [Theory]
    [MemberData(nameof(TumRoller))]
    public void Activate_PasifHesabiEtkinlestirir(UserRole rol)
    {
        User kullanici = Olustur(rol, isActive: false);

        kullanici.Activate();

        Assert.True(kullanici.IsActive);
    }

    [Theory]
    [MemberData(nameof(TumRoller))]
    public void Activate_VeDeactivate_TekrarCagrildigindaDurumuDegistirmez(UserRole rol)
    {
        User kullanici = Olustur(rol);

        kullanici.Activate();
        kullanici.Activate();
        Assert.True(kullanici.IsActive);

        kullanici.Deactivate();
        kullanici.Deactivate();
        Assert.False(kullanici.IsActive);
    }

    [Theory]
    [MemberData(nameof(TumRoller))]
    public void IsActive_AktifPasifVeYenidenAktifDongusunuTakipEder(UserRole rol)
    {
        User kullanici = Olustur(rol);
        Assert.True(kullanici.IsActive);

        kullanici.Deactivate();
        Assert.False(kullanici.IsActive);

        kullanici.Activate();
        Assert.True(kullanici.IsActive);
    }

    [Fact]
    public void IsActive_DisaridanAtanamaz()
    {
        PropertyInfo ozellik = typeof(User).GetProperty(nameof(User.IsActive))!;

        // Okuma herkese açıktır; yazma yalnızca sınıfın kendi metotlarıyla (Activate/Deactivate) yapılır.
        Assert.NotNull(ozellik.GetMethod);
        Assert.True(ozellik.GetMethod.IsPublic);
        Assert.False(ozellik.SetMethod?.IsPublic ?? false);
    }

    [Fact]
    public void Activate_VeDeactivate_GenelErisimliMetotlardir_VeDurumdanBaskaBirSeyiDegistirmez()
    {
        MethodInfo activate = typeof(User).GetMethod(nameof(User.Activate), Type.EmptyTypes)!;
        MethodInfo deactivate = typeof(User).GetMethod(nameof(User.Deactivate), Type.EmptyTypes)!;
        Assert.True(activate.IsPublic);
        Assert.True(deactivate.IsPublic);

        User kullanici = Olustur(UserRole.Donor, id: 5);
        string ad = kullanici.Name;
        string eposta = kullanici.Email;
        string ozet = kullanici.PasswordHash;

        kullanici.Deactivate();
        kullanici.Activate();

        Assert.Equal(5, kullanici.Id);
        Assert.Equal(UserRole.Donor, kullanici.Role);
        Assert.Equal(ad, kullanici.Name);
        Assert.Equal(eposta, kullanici.Email);
        Assert.Equal(ozet, kullanici.PasswordHash);
    }
}
