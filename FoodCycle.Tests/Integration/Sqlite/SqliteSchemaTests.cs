using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.Sqlite;
using Microsoft.Data.Sqlite;

namespace FoodCycle.Tests.Integration.Sqlite;

/// <summary>
/// Faz 4 (DD-46): gerçek SQLite şeması, sürüm izleme, veri tabanı türü, dosya güvenliği ve veri tabanı düzeyindeki değişmezler (FK, CHECK,
/// UNIQUE, denetim kaydı değişmezliği). Her test kendi geçici veri tabanı dosyasını kullanır.
/// </summary>
[Trait("Depo", "SQLite")]
public sealed class SqliteSchemaTests : IDisposable
{
    private readonly SqliteTestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    // ---------- Kurulum ve sürüm ----------

    [Fact]
    public void Open_YeniDosya_SemaSurumTurVeWalKurulur()
    {
        Assert.Equal(1L, _db.Scalar<long>("PRAGMA user_version;"));
        Assert.Equal("wal", _db.Scalar<string>("PRAGMA journal_mode;"));
        Assert.Equal("Demo", _db.Scalar<string>("SELECT Kind FROM DatabaseInfo;"));

        using var connection = _db.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name;";
        var tablolar = new List<string>();
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                tablolar.Add(reader.GetString(0));
            }
        }

        Assert.Equal(["Allocations", "AuditEvents", "DatabaseInfo", "Deliveries", "DonationItems", "Donations", "NeedRequests", "Users"], tablolar);
    }

    [Fact]
    public void Open_VarOlanDosya_SemayiYenidenKurmaz_VeriyiKorur()
    {
        SeedTemel();

        var yeniden = _db.Reopen();
        using var uow = yeniden.Begin(UnitOfWorkMode.Read);

        Assert.Single(uow.Donations.GetAll());
        Assert.Equal(1L, _db.Scalar<long>("PRAGMA user_version;"));
    }

    [Fact]
    public void Open_TaninmayanVeriTabani_UzerineYazmaz_VeReddedilir()
    {
        var klasor = Path.Combine(Path.GetTempPath(), "FoodCycle.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(klasor);
        var yol = Path.Combine(klasor, "baska.db");
        try
        {
            using (var connection = new SqliteConnection($"Data Source={yol};Pooling=False"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE Baska (Deger TEXT); INSERT INTO Baska VALUES ('korunur');";
                command.ExecuteNonQuery();
            }

            Assert.Throws<InvalidOperationException>(() => SqliteDataStore.Open(new SqliteDatabaseOptions(yol, SqliteDatabaseKind.Production)));

            using var kontrol = new SqliteConnection($"Data Source={yol};Pooling=False");
            kontrol.Open();
            using var sorgu = kontrol.CreateCommand();
            sorgu.CommandText = "SELECT Deger FROM Baska; ";
            Assert.Equal("korunur", sorgu.ExecuteScalar());
            sorgu.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'Users';";
            Assert.Equal(0L, sorgu.ExecuteScalar());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(klasor, recursive: true);
        }
    }

    [Fact]
    public void Open_DahaYeniSurum_Reddedilir_VeriDegismez()
    {
        SeedTemel();
        _db.Execute("PRAGMA user_version = 2;");

        Assert.Throws<InvalidOperationException>(() => _db.Reopen());

        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Donations;"));
    }

    [Fact]
    public void Open_FarkliVeriTabaniTuru_Reddedilir()
    {
        var hata = Assert.Throws<InvalidOperationException>(
            () => SqliteDataStore.Open(new SqliteDatabaseOptions(_db.DatabasePath, SqliteDatabaseKind.Production)));

        Assert.Contains("Demo", hata.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(":memory:")]
    [InlineData("goreli\\foodcycle.db")]
    [InlineData("foodcycle.db")]
    public void Open_TamOlmayanYol_Reddedilir(string yol)
    {
        Assert.Throws<ArgumentException>(() => SqliteDataStore.Open(new SqliteDatabaseOptions(yol, SqliteDatabaseKind.Demo)));
    }

    [Fact]
    public void Open_GecersizKilitSuresiVeTur_Reddedilir()
    {
        var yol = Path.Combine(Path.GetTempPath(), "FoodCycle.Tests", Guid.NewGuid().ToString("N"), "x.db");

        Assert.Throws<ArgumentOutOfRangeException>(() => SqliteDataStore.Open(new SqliteDatabaseOptions(yol, SqliteDatabaseKind.Demo, TimeSpan.FromSeconds(-1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => SqliteDataStore.Open(new SqliteDatabaseOptions(yol, SqliteDatabaseKind.Demo, TimeSpan.Zero)));
        Assert.Throws<ArgumentOutOfRangeException>(() => SqliteDataStore.Open(new SqliteDatabaseOptions(yol, SqliteDatabaseKind.Demo, TimeSpan.FromMinutes(6))));
        Assert.Throws<ArgumentOutOfRangeException>(() => SqliteDataStore.Open(new SqliteDatabaseOptions(yol, (SqliteDatabaseKind)9)));
        Assert.False(File.Exists(yol));
    }

    [Fact]
    public void VarsayilanKonum_YerelUygulamaVerisindedir_UretimVeDemoAyriDosyalardir_TestKonumuDegildir()
    {
        var uretim = SqliteDatabaseLocation.GetDefaultPath(SqliteDatabaseKind.Production);
        var demo = SqliteDatabaseLocation.GetDefaultPath(SqliteDatabaseKind.Demo);
        var kok = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "FoodCycle");

        Assert.Equal(Path.Combine(kok, "foodcycle.db"), uretim);
        Assert.Equal(Path.Combine(kok, "foodcycle-demo.db"), demo);
        Assert.NotEqual(uretim, demo);
        Assert.DoesNotContain(Path.GetTempPath(), uretim, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(Path.GetTempPath(), _db.DatabasePath, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- Enum listeleri Entities ile aynı ----------

    [Fact]
    public void EnumKisitlari_EntitiesEnumUyeleriyleBirebirAynidir()
    {
        static string Liste<T>()
            where T : struct, Enum => "IN (" + string.Join(",", Enum.GetNames<T>().Select(n => $"'{n}'")) + ")";

        Assert.Contains(Liste<UserRole>(), TabloSql("Users"));
        Assert.Contains(Liste<FoodCategory>(), TabloSql("DonationItems"));
        Assert.Contains(Liste<Unit>(), TabloSql("DonationItems"));
        Assert.Contains(Liste<StorageCondition>(), TabloSql("DonationItems"));
        Assert.Contains(Liste<FoodCategory>(), TabloSql("NeedRequests"));
        Assert.Contains(Liste<Priority>(), TabloSql("NeedRequests"));
        Assert.Contains(Liste<NeedRequestStatus>(), TabloSql("NeedRequests"));
        Assert.Contains(Liste<AllocationStatus>(), TabloSql("Allocations"));
    }

    // ---------- CHECK kısıtları (ham SQL ile; repository atlanır) ----------

    public static TheoryData<string, string> GecersizSatirlar() => new()
    {
        { "tanımsız rol", "INSERT INTO Users (Id, Role, Name, Email, EmailKey, PasswordHash, IsActive) VALUES (50, 'Root', 'X', 'x@x', 'x@x', 'h', 1);" },
        { "aktiflik 2", "INSERT INTO Users (Id, Role, Name, Email, EmailKey, PasswordHash, IsActive) VALUES (50, 'Admin', 'X', 'x@x', 'x@x', 'h', 2);" },
        { "kurumsuz bağışçı", "INSERT INTO Users (Id, Role, Name, Email, EmailKey, PasswordHash, IsActive) VALUES (50, 'Donor', 'X', 'x@x', 'x@x', 'h', 1);" },
        { "kurumlu gönüllü", "INSERT INTO Users (Id, Role, Name, Email, EmailKey, PasswordHash, IsActive, OrganizationName, Address, LocationX, LocationY) VALUES (50, 'Volunteer', 'X', 'x@x', 'x@x', 'h', 1, 'K', 'A', 1, 1);" },
        { "boş parola özeti", "INSERT INTO Users (Id, Role, Name, Email, EmailKey, PasswordHash, IsActive) VALUES (50, 'Admin', 'X', 'x@x', 'x@x', '', 1);" },
        { "UTC olmayan zaman", "INSERT INTO Donations (DonorId, CreatedAt) VALUES (1, '2026-12-09T12:00:00.0000000+03:00');" },
        { "biçimsiz zaman", "INSERT INTO Donations (DonorId, CreatedAt) VALUES (1, '09.12.2026 12:00');" },
        { "sıfır miktar", "INSERT INTO Allocations (DonationItemId, NeedRequestId, Quantity, Status, CreatedAt, ReservedUntil) VALUES (1, 1, '0', 'Proposed', '2026-12-09T12:00:00.0000000Z', '2026-12-10T12:00:00.0000000Z');" },
        { "negatif miktar", "INSERT INTO Allocations (DonationItemId, NeedRequestId, Quantity, Status, CreatedAt, ReservedUntil) VALUES (1, 1, '-5', 'Proposed', '2026-12-09T12:00:00.0000000Z', '2026-12-10T12:00:00.0000000Z');" },
        { "sayı olmayan miktar", "INSERT INTO Allocations (DonationItemId, NeedRequestId, Quantity, Status, CreatedAt, ReservedUntil) VALUES (1, 1, '12abc', 'Proposed', '2026-12-09T12:00:00.0000000Z', '2026-12-10T12:00:00.0000000Z');" },
        { "INTEGER sütuna metin (STRICT)", "INSERT INTO Donations (DonorId, CreatedAt) VALUES ('bir', '2026-12-09T12:00:00.0000000Z');" },
        { "aktiflikte metin (STRICT)", "INSERT INTO Users (Id, Role, Name, Email, EmailKey, PasswordHash, IsActive) VALUES (50, 'Admin', 'X', 'x@x', 'x@x', 'h', 'evet');" },
        { "tanımsız tahsis durumu", "INSERT INTO Allocations (DonationItemId, NeedRequestId, Quantity, Status, CreatedAt, ReservedUntil) VALUES (1, 1, '5', 'Lost', '2026-12-09T12:00:00.0000000Z', '2026-12-10T12:00:00.0000000Z');" },
        { "rezervasyon sonu oluşturmadan önce", "INSERT INTO Allocations (DonationItemId, NeedRequestId, Quantity, Status, CreatedAt, ReservedUntil) VALUES (1, 1, '5', 'Proposed', '2026-12-09T12:00:00.0000000Z', '2026-12-09T12:00:00.0000000Z');" },
        { "atamasız teslim alma", "INSERT INTO Deliveries (AllocationId, PickedUpAt) VALUES (1, '2026-12-09T12:00:00.0000000Z');" },
        { "gönüllüsüz atama zamanı", "INSERT INTO Deliveries (AllocationId, AssignedAt) VALUES (1, '2026-12-09T12:00:00.0000000Z');" },
        { "bırakmasız onay", "INSERT INTO Deliveries (AllocationId, VolunteerId, AssignedAt, PickedUpAt, ConfirmedAt) VALUES (1, 3, '2026-12-09T12:00:00.0000000Z', '2026-12-09T13:00:00.0000000Z', '2026-12-09T14:00:00.0000000Z');" },
        { "tanımsız kategori", "INSERT INTO DonationItems (DonationId, Category, ProductName, TotalQuantity, Unit, StorageCondition, IsShelfStable) VALUES (1, 'Meat', 'X', '1', 'Adet', 'Ambient', 1);" },
        { "boş ürün adı", "INSERT INTO DonationItems (DonationId, Category, ProductName, TotalQuantity, Unit, StorageCondition, IsShelfStable) VALUES (1, 'BakeryGoods', '  ', '1', 'Adet', 'Ambient', 1);" },
        { "tanımsız öncelik", "INSERT INTO NeedRequests (RecipientId, CreatedAt, Category, ProductName, RequestedQuantity, Unit, Priority, RequiredBy, AcceptedStorageCondition, Status) VALUES (2, '2026-12-09T12:00:00.0000000Z', 'BakeryGoods', 'X', '1', 'Adet', 'Urgent', '2026-12-12T12:00:00.0000000Z', 'Ambient', 'Open');" },
        { "denetim kaydı sıfır kimlik", "INSERT INTO AuditEvents (EntityType, EntityId, Action, ActorId, Timestamp, Description) VALUES ('Allocation', 0, 'Accept', 1, '2026-12-09T12:00:00.0000000Z', 'x');" },
        { "ikinci veri tabanı bilgisi", "INSERT INTO DatabaseInfo (Id, Kind) VALUES (2, 'Production');" }
    };

    [Theory]
    [MemberData(nameof(GecersizSatirlar))]
    public void CheckKisitlari_GecersizSatiriVeriTabaniDuzeyindeReddeder(string ad, string sql)
    {
        Assert.False(string.IsNullOrEmpty(ad));
        SeedTemel();

        var hata = Assert.Throws<SqliteException>(() => _db.Execute(sql));

        Assert.Equal(19, hata.SqliteErrorCode); // SQLITE_CONSTRAINT
    }

    [Fact]
    public void Sinirlama_HamSqlIleTextSutunaVerilenReal_SqliteTarafindanMetneCevrilir_RepositoryHerZamanMetinBaglar()
    {
        // SQLite tip yakınlığı (STRICT tabloda da) sayıyı TEXT sütununa metin olarak kaydeder; CHECK bunu ayırt edemez. Repository'ler miktarı
        // her zaman değişmez kültürlü onluk metin olarak bağladığından uygulama yolunda kayıp oluşmaz; ham SQL ile veri girmek desteklenmez.
        SeedTemel();
        _db.Execute("INSERT INTO Allocations (DonationItemId, NeedRequestId, Quantity, Status, CreatedAt, ReservedUntil) VALUES (1, 1, 5.5, 'Proposed', '2026-12-09T12:00:00.0000000Z', '2026-12-10T12:00:00.0000000Z');");

        Assert.Equal("text", _db.Scalar<string>("SELECT typeof(Quantity) FROM Allocations WHERE Id = 2;"));
        Assert.Equal("5.5", _db.Scalar<string>("SELECT Quantity FROM Allocations WHERE Id = 2;"));

        // Aynı kural ters yönde: INTEGER sütuna verilen '7' kayıpsız olarak sayıya çevrilir ve kabul edilir; 'bir' reddedilir (yukarıdaki tablo).
        _db.Execute("INSERT INTO AuditEvents (EntityType, EntityId, Action, ActorId, Timestamp, Description) VALUES ('Allocation', '7', 'Accept', 1, '2026-12-09T12:00:00.0000000Z', 'x');");
        Assert.Equal("integer", _db.Scalar<string>("SELECT typeof(EntityId) FROM AuditEvents;"));
        Assert.Equal("text", _db.Scalar<string>("SELECT typeof(Quantity) FROM Allocations WHERE Id = 1;"));
        Assert.Equal("5", _db.Scalar<string>("SELECT Quantity FROM Allocations WHERE Id = 1;"));
    }

    [Fact]
    public void DenetimKayitlari_GuncellenemezVeSilinemez_TetikleyiciVeriTabaniDuzeyindeKorur()
    {
        SeedTemel();
        using (var uow = _db.Store.Begin(UnitOfWorkMode.Write))
        {
            uow.AuditEvents.Add(new FoodCycle.Entities.Audit.AuditEvent("Allocation", 1, "Accept", 2, TestData.T0, "Kabul edildi."));
            uow.Commit();
        }

        Assert.Contains("değiştirilemez", Assert.Throws<SqliteException>(() => _db.Execute("UPDATE AuditEvents SET Description = 'x';")).Message);
        Assert.Contains("silinemez", Assert.Throws<SqliteException>(() => _db.Execute("DELETE FROM AuditEvents;")).Message);
        Assert.Equal("Kabul edildi.", _db.Scalar<string>("SELECT Description FROM AuditEvents;"));
    }

    // ---------- Yabancı anahtar ve benzersizlik (repository üzerinden) ----------

    [Fact]
    public void YabanciAnahtar_OlmayanKalemVeTalepIcinTahsis_Reddedilir_HicbirSeyKalmaz()
    {
        SeedTemel();

        using (var uow = _db.Store.Begin(UnitOfWorkMode.Write))
        {
            Assert.Equal(19, Assert.Throws<SqliteException>(() => uow.Allocations.Add(new Allocation(999, 1, 5m, TestData.T0, TestData.T0.AddHours(24)))).SqliteErrorCode);
            Assert.Equal(19, Assert.Throws<SqliteException>(() => uow.Allocations.Add(new Allocation(1, 999, 5m, TestData.T0, TestData.T0.AddHours(24)))).SqliteErrorCode);
            Assert.Equal(19, Assert.Throws<SqliteException>(() => uow.Donations.Add(TestData.NewDonation(999, 1))).SqliteErrorCode);
            Assert.Equal(19, Assert.Throws<SqliteException>(() => uow.NeedRequests.Add(TestData.NewNeed(recipientId: 999))).SqliteErrorCode);
            Assert.Equal(19, Assert.Throws<SqliteException>(() => uow.AuditEvents.Add(new FoodCycle.Entities.Audit.AuditEvent("Allocation", 1, "Accept", 999, TestData.T0, "x"))).SqliteErrorCode);
        }

        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Allocations;"));
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Donations;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));
    }

    [Fact]
    public void YabanciAnahtar_TeslimatiOlmayanTahsisVeGonulluReddedilir_AyniTahsisIkinciTeslimatUniqueIleReddedilir()
    {
        SeedTemel();

        using var uow = _db.Store.Begin(UnitOfWorkMode.Write);
        uow.Deliveries.Add(new Delivery(1));

        Assert.Equal(19, Assert.Throws<SqliteException>(() => uow.Deliveries.Add(new Delivery(1))).SqliteErrorCode);
        Assert.Equal(19, Assert.Throws<SqliteException>(() => uow.Deliveries.Add(new Delivery(999))).SqliteErrorCode);
        var atanmis = new Delivery(1) { Id = 1 };
        atanmis.AssignVolunteer(999, TestData.T0);
        Assert.Equal(19, Assert.Throws<SqliteException>(() => uow.Deliveries.Update(atanmis)).SqliteErrorCode);
    }

    [Fact]
    public void YabanciAnahtarlar_HerIsBirimiBaglantisindaAciktir_SilmeVeriTabaniTarafindanEngellenir()
    {
        SeedTemel();

        // Repository'lerde silme yoktur; ham SQL ile ebeveyn silmek, açık FK nedeniyle reddedilir.
        Assert.Equal(19, Assert.Throws<SqliteException>(() => _db.Execute("DELETE FROM DonationItems WHERE Id = 1;")).SqliteErrorCode);
        Assert.Equal(19, Assert.Throws<SqliteException>(() => _db.Execute("DELETE FROM Users WHERE Id = 1;")).SqliteErrorCode);
    }

    // ---------- Yardımcılar ----------

    /// <summary>Kullanıcı 1–4 (bağışçı, alıcı, gönüllü, Admin), bir bağış (kalem 1), bir talep (1) ve bir tahsis (1).</summary>
    private void SeedTemel()
    {
        _db.Store.SeedUsersIfMissing([TestData.NewDonor(1), TestData.NewRecipient(2), TestData.NewVolunteer(3), TestData.NewAdmin(4)]);
        using var uow = _db.Store.Begin(UnitOfWorkMode.Write);
        uow.Donations.Add(TestData.NewDonation(1, 1));
        uow.NeedRequests.Add(TestData.NewNeed());
        uow.Allocations.Add(new Allocation(1, 1, 5m, TestData.T0, TestData.T0.AddHours(24)));
        uow.Commit();
    }

    private string TabloSql(string tablo)
    {
        using var connection = _db.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT sql FROM sqlite_master WHERE type = 'table' AND name = $n;";
        command.Parameters.AddWithValue("$n", tablo);
        return (string)command.ExecuteScalar()!;
    }
}
