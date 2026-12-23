using FoodCycle.Business.Authentication;
using FoodCycle.Business.Common;
using FoodCycle.Business.Security;
using FoodCycle.Business.Setup;
using FoodCycle.Business.UserManagement;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.Sqlite;

namespace FoodCycle.Tests.Integration.Sqlite;

/// <summary>
/// DD-49: ilk kurulumdan sonra yöneticinin hesap oluşturması gerçek SQLite dosyasında; kalıcılık, giriş, P-14 benzersizliği ve
/// hesap ile denetim olayının aynı transaction'da yazılması.
/// </summary>
[Trait("Depo", "SQLite")]
public sealed class SqliteUserCreationTests : IDisposable
{
    private const string YoneticiParolasi = "ilk kurulum parolası";
    private const string Parola = "yeni hesap parolası 1";

    private readonly SqliteTestDatabase _db = new(SqliteDatabaseKind.Production, TimeSpan.FromSeconds(10));
    private readonly PasswordHasher _hasher = new();

    public SqliteUserCreationTests()
    {
        Assert.True(new InitialSetupService(_db.Store, _db.Store, _hasher)
            .CreateInitialAdmin("Kurucu", "kurucu@kurum.example", YoneticiParolasi).IsSuccess);
    }

    public void Dispose() => _db.Dispose();

    private UserManagementService Servis(SqliteDataStore? depo = null) =>
        new(depo ?? _db.Store, new FakeTimeProvider(new DateTimeOffset(TestData.T0)), _hasher);

    [Fact]
    public void UretimVeriTabaninda_UcRolOlusturulur_YenidenAcinincaGirisYapar_OlaylarKalicidir()
    {
        var servis = Servis();
        var firin = servis.CreateUser(1, new NewUserInput(UserRole.Donor, "Fırın Sorumlusu", "Firin@Kurum.example", Parola,
            "Güneş Fırını", "Çarşı Mah. 1", 2, 3));
        var asevi = servis.CreateUser(1, new NewUserInput(UserRole.Recipient, "Aşevi Sorumlusu", "asevi@kurum.example", Parola,
            "Umut Aşevi", "Merkez Mah. 7", -1.5, 0.25));
        var gonullu = servis.CreateUser(1, new NewUserInput(UserRole.Volunteer, "Gönüllü", "gonullu@kurum.example", Parola));

        Assert.Equal([2, 3, 4], new[] { firin.Value, asevi.Value, gonullu.Value });

        var yeniden = _db.Reopen();
        var giris = new AuthenticationService(yeniden, _hasher);
        Assert.Equal(UserRole.Donor, giris.Login("firin@KURUM.example", Parola).Value.Role);
        Assert.Equal(UserRole.Recipient, giris.Login("asevi@kurum.example", Parola).Value.Role);
        Assert.Equal(UserRole.Volunteer, giris.Login("gonullu@kurum.example", Parola).Value.Role);

        using (var okuma = yeniden.Begin(UnitOfWorkMode.Read))
        {
            var bagisci = Assert.IsType<Donor>(okuma.Users.GetById(2));
            Assert.Equal("Güneş Fırını", bagisci.OrganizationName);
            Assert.Equal("Çarşı Mah. 1", bagisci.Address);
        }

        Assert.Equal(3L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents WHERE EntityType = 'User' AND Action = 'Create' AND ActorId = 1;"));
        Assert.Equal(0L, _db.Scalar<long>($"SELECT COUNT(*) FROM Users WHERE PasswordHash LIKE '%{Parola}%';"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents WHERE Description LIKE '%@%' OR Description LIKE '%Fırın%';"));
    }

    [Fact]
    public void AyniEposta_FarkliHarfYaziminda_IkinciHesapOlusmaz()
    {
        var servis = Servis();
        Assert.True(servis.CreateUser(1, new NewUserInput(UserRole.Volunteer, "A", "ayni@kurum.example", Parola)).IsSuccess);

        var ikinci = servis.CreateUser(1, new NewUserInput(UserRole.Volunteer, "B", "AYNI@Kurum.Example", Parola));
        var yonetici = servis.CreateUser(1, new NewUserInput(UserRole.Volunteer, "C", "KURUCU@kurum.example", Parola));

        Assert.Equal(BusinessErrorCode.Validation, ikinci.Error!.Code);
        Assert.Equal(BusinessErrorCode.Validation, yonetici.Error!.Code);
        Assert.Equal(2L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));
    }

    [Fact]
    public void DenetimOlayiYazilamazsa_GercekSqliteHatasi_HesapKaliciOlmaz_SonraOlusturulabilir()
    {
        _db.Execute("CREATE TRIGGER TR_Test_AuditHata BEFORE INSERT ON AuditEvents BEGIN SELECT RAISE(ABORT, 'denetim yazilamadi'); END;");
        var girdi = new NewUserInput(UserRole.Volunteer, "Gönüllü", "gonullu@kurum.example", Parola);

        Assert.ThrowsAny<Exception>(() => Servis().CreateUser(1, girdi));

        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));

        _db.Execute("DROP TRIGGER TR_Test_AuditHata;");
        Assert.Equal(2, Servis().CreateUser(1, girdi).Value);
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));
    }

    [Fact]
    public void YoneticiOlmayanHesap_HesapOlusturamaz_VeriTabaniDegismez()
    {
        var servis = Servis();
        var gonulluId = servis.CreateUser(1, new NewUserInput(UserRole.Volunteer, "G", "g@kurum.example", Parola)).Value;

        var sonuc = servis.CreateUser(gonulluId, new NewUserInput(UserRole.Admin, "Sahte", "sahte@kurum.example", Parola));

        Assert.Equal(BusinessErrorCode.PermissionDenied, sonuc.Error!.Code);
        Assert.Equal(2L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
    }

    [Fact]
    public void YeniHesapOlusturulduktanSonra_IlkKurulumYenidenAcilmaz()
    {
        Servis().CreateUser(1, new NewUserInput(UserRole.Volunteer, "G", "g@kurum.example", Parola));

        var kurulum = new InitialSetupService(_db.Reopen(), _db.Reopen(), _hasher);

        Assert.Equal(InitialSetupStatus.Ready, kurulum.GetStatus().Value);
        Assert.Equal(BusinessErrorCode.InvalidState, kurulum.CreateInitialAdmin("X", "x@kurum.example", "başka bir uzun parola").Error!.Code);
    }
}
