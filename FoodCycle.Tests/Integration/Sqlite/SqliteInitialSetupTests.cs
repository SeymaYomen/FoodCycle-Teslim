using FoodCycle.Business.Authentication;
using FoodCycle.Business.Common;
using FoodCycle.Business.Security;
using FoodCycle.Business.Setup;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.Sqlite;
using Microsoft.Data.Sqlite;

namespace FoodCycle.Tests.Integration.Sqlite;

/// <summary>
/// DD-47: ilk yönetici kurulumu gerçek SQLite dosyasında. Eş zamanlılık testleri aynı süreçte, aynı dosyaya bağlı ayrı bağlantılarla çalışır.
/// </summary>
[Trait("Depo", "SQLite")]
public sealed class SqliteInitialSetupTests : IDisposable
{
    private const string Eposta = "Kurucu.Yonetici@Kurum.example";
    private const string Parola = "ilk kurulum parolası";

    private readonly SqliteTestDatabase _db = new(SqliteDatabaseKind.Production, TimeSpan.FromSeconds(10));

    public void Dispose() => _db.Dispose();

    [Fact]
    public void Kurulum_GercekVeriTabaninda_KalicidirVeGirisYapilabilir()
    {
        var servis = new InitialSetupService(_db.Store, _db.Store, new PasswordHasher());
        Assert.Equal(InitialSetupStatus.SetupRequired, servis.GetStatus().Value);

        var sonuc = servis.CreateInitialAdmin("Kurucu Yönetici", Eposta, Parola);
        Assert.True(sonuc.IsSuccess);

        // Uygulamanın kapatılıp açılması: yeni depo nesnesi, aynı dosya.
        var yeniden = _db.Reopen();
        Assert.Equal(InitialSetupStatus.Ready, new InitialSetupService(yeniden, yeniden, new PasswordHasher()).GetStatus().Value);

        var giris = new AuthenticationService(yeniden, new PasswordHasher()).Login("kurucu.yonetici@kurum.EXAMPLE", Parola);
        Assert.True(giris.IsSuccess);
        Assert.Equal(UserRole.Admin, giris.Value.Role);
        Assert.Equal(InitialSetupService.InitialAdminId, giris.Value.UserId);

        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));
        Assert.Equal(0L, _db.Scalar<long>($"SELECT COUNT(*) FROM Users WHERE PasswordHash LIKE '%{Parola}%';"));
    }

    [Fact]
    public void IkinciKurulum_YeniAcilanDepodaDa_Reddedilir()
    {
        Assert.True(new InitialSetupService(_db.Store, _db.Store, new PasswordHasher()).CreateInitialAdmin("A", Eposta, Parola).IsSuccess);

        var yeniden = _db.Reopen();
        var ikinci = new InitialSetupService(yeniden, yeniden, new PasswordHasher()).CreateInitialAdmin("B", "b@kurum.example", "başka bir uzun parola");

        Assert.Equal(BusinessErrorCode.InvalidState, ikinci.Error!.Code);
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
        Assert.False(yeniden.TryAddFirstUser(new Admin(2, "C", "c@kurum.example", "ozet")));
    }

    [Fact]
    public void EsZamanliIkiKurulum_YalnizcaBiriHesapEkler()
    {
        var birinci = _db.Reopen();
        var ikinci = _db.Reopen();

        var (a, b) = SqliteScenario.AyniAnda(
            () => birinci.TryAddFirstUser(new Admin(1, "Birinci", "birinci@kurum.example", "ozet-1")),
            () => ikinci.TryAddFirstUser(new Admin(1, "İkinci", "ikinci@kurum.example", "ozet-2")));

        Assert.True(a ^ b);
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
        Assert.Equal(a ? "Birinci" : "İkinci", _db.Scalar<string>("SELECT Name FROM Users;"));
    }

    [Fact]
    public void KullaniciVarken_Kurulum_HicbirSeyYazmaz()
    {
        // Üretim veri tabanında kullanıcı varsa (ör. aktif yöneticisi kalmamış) kurulum yönetici eklemez.
        Assert.True(_db.Store.TryAddFirstUser(TestData.NewVolunteer(3)));

        var servis = new InitialSetupService(_db.Store, _db.Store, new PasswordHasher());

        Assert.Equal(InitialSetupStatus.RecoveryRequired, servis.GetStatus().Value);
        Assert.Equal(BusinessErrorCode.InvalidState, servis.CreateInitialAdmin("A", Eposta, Parola).Error!.Code);
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Users WHERE Role = 'Admin';"));
    }

    [Fact]
    public void EklemeHatasi_GeriAlinir_KilitBirakilir_YenidenDenemeCalisir()
    {
        _db.Execute("CREATE TRIGGER TR_Test_Engel BEFORE INSERT ON Users BEGIN SELECT RAISE(ABORT, 'engellendi'); END;");

        Assert.Throws<SqliteException>(() => _db.Store.TryAddFirstUser(new Admin(1, "A", Eposta, "ozet")));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));

        _db.Execute("DROP TRIGGER TR_Test_Engel;");
        var yeniden = _db.Reopen(TimeSpan.FromSeconds(1));
        Assert.True(yeniden.TryAddFirstUser(new Admin(1, "A", Eposta, "ozet")));
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
    }

    [Fact]
    public void YazmaKilidiTutulurken_Kurulum_StoreBusyVerir_HicbirSeyYazmaz()
    {
        var kisa = _db.Reopen(TimeSpan.FromMilliseconds(250));
        using (var tutan = _db.Store.Begin(UnitOfWorkMode.Write))
        {
            Assert.Throws<StoreBusyException>(() => kisa.TryAddFirstUser(new Admin(1, "A", Eposta, "ozet")));

            var sonuc = new InitialSetupService(kisa, kisa, new PasswordHasher()).CreateInitialAdmin("A", Eposta, Parola);
            Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        }

        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
    }

    [Fact]
    public void DemoVeriTabaninda_IlkKurulum_Reddedilir()
    {
        using var demo = new SqliteTestDatabase(SqliteDatabaseKind.Demo);

        Assert.False(demo.Store.IsProductionDatabase);
        Assert.Throws<InvalidOperationException>(() => demo.Store.TryAddFirstUser(new Admin(1, "A", Eposta, "ozet")));
        Assert.Equal(
            BusinessErrorCode.InvalidState,
            new InitialSetupService(demo.Store, demo.Store, new PasswordHasher()).CreateInitialAdmin("A", Eposta, Parola).Error!.Code);
        Assert.Equal(0L, demo.Scalar<long>("SELECT COUNT(*) FROM Users;"));
    }
}
