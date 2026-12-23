using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Authentication;
using FoodCycle.Business.Common;
using FoodCycle.Business.Demo;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.Matching;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Business.Reservations;
using FoodCycle.Business.Security;
using FoodCycle.Business.UserManagement;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.Sqlite;
using Microsoft.Data.Sqlite;
using static FoodCycle.Tests.Integration.Sqlite.SqliteScenario;

namespace FoodCycle.Tests.Integration.Sqlite;

/// <summary>
/// Faz 4: gerçek Business servisleri gerçek SQLite Unit of Work ile — AT-01 zinciri ve yeniden açınca kalıcılık (AT-15), denetim kaydı ile asıl
/// işlemin aynı transaction'da olması (AT-19, AT-26), gerçek commit hatası ve demo kullanıcıları (P-17).
/// </summary>
[Trait("Depo", "SQLite")]
public sealed class SqliteServiceIntegrationTests : IDisposable
{
    private readonly SqliteTestDatabase _db = new(busyTimeout: TimeSpan.FromSeconds(5));

    public void Dispose() => _db.Dispose();

    // ---------- AT-01 + AT-15 ----------

    [Fact]
    public void AT01_AT15_BagistanOnayaTumZincirSqliteUzerinde_YenidenAcinincaAyniSonuclar()
    {
        KullanicilariEkle(_db.Store);
        var saat = Saat(Simdi);
        var bagisServisi = new DonationService(_db.Store, saat);
        var talepServisi = new NeedRequestService(_db.Store, saat);
        var sure = new ExpirationService(_db.Store);
        var tahsis = new AllocationService(_db.Store, saat, sure);
        var teslimat = new DeliveryService(_db.Store, saat, sure);

        var bagis = bagisServisi.CreateDonation(FirinId, [new DonationItemInput(
            FoodCategory.BakeryGoods, "Ekmek", 30m, Unit.Adet, Simdi.AddDays(2), Simdi.AddDays(1), StorageCondition.Ambient, true, null)]).Value;
        saat.Advance(TimeSpan.FromMinutes(1));
        var asev = talepServisi.CreateNeedRequest(AsevId, Girdi(20m, Priority.High)).Value;
        saat.Advance(TimeSpan.FromMinutes(1));
        var ogrenci = talepServisi.CreateNeedRequest(OgrenciMerkeziId, Girdi(15m, Priority.Medium)).Value;

        saat.Advance(TimeSpan.FromMinutes(5));
        var oneriler = new MatchingService(_db.Store, saat, sure).RunMatching(YoneticiId).Value.Proposals;
        Assert.Equal([(asev.Id, 20m, 5d), (ogrenci.Id, 10m, 10d)], oneriler.Select(o => (o.NeedRequestId, o.Quantity, o.Distance)));

        var sahipler = new Dictionary<int, int> { [asev.Id] = AsevId, [ogrenci.Id] = OgrenciMerkeziId };
        foreach (var oneri in oneriler)
        {
            var alici = sahipler[oneri.NeedRequestId];
            Adim(saat, () => tahsis.AcceptProposal(alici, oneri.AllocationId));
            Adim(saat, () => teslimat.ClaimTask(GonulluId, oneri.AllocationId));
            Adim(saat, () => teslimat.ReportPickedUp(GonulluId, oneri.AllocationId));
            Adim(saat, () => teslimat.ReportDroppedOff(GonulluId, oneri.AllocationId));
            saat.Advance(TimeSpan.FromMinutes(5));
            Assert.True(teslimat.ConfirmDelivery(alici, oneri.AllocationId).IsSuccess);
        }

        // Uygulamanın kapatılıp açılması: aynı dosyaya yeni bir depo ve yeni servisler.
        var yeniden = _db.Reopen();
        var yeniBagis = new DonationService(yeniden, saat).GetDonation(FirinId, bagis.Id).Value;
        var yeniTalepler = new NeedRequestService(yeniden, saat);
        var yeniAsev = yeniTalepler.GetNeedRequest(AsevId, asev.Id).Value;
        var yeniOgrenci = yeniTalepler.GetNeedRequest(OgrenciMerkeziId, ogrenci.Id).Value;

        Assert.Equal(30m, yeniBagis.Items[0].Quantities.Delivered);
        Assert.Equal(0m, yeniBagis.Items[0].AvailableQuantity);
        Assert.Equal(DonationDisplayStatus.Completed, yeniBagis.DisplayStatus);
        Assert.Equal((0m, NeedRequestStatus.Closed), (yeniAsev.UnmetQuantity, yeniAsev.Status));
        Assert.Equal((5m, 5m, NeedRequestStatus.Open), (yeniOgrenci.UnmetQuantity, yeniOgrenci.OpenCapacity, yeniOgrenci.Status));
        Assert.Empty(new MatchingService(yeniden, saat, new ExpirationService(yeniden)).RunMatching(YoneticiId).Value.Proposals); // tekrar dağıtım yok

        using var uow = yeniden.Begin(UnitOfWorkMode.Read);
        Assert.All(uow.Allocations.GetAll(), a => Assert.Equal(AllocationStatus.Delivered, a.Status));
        Assert.All(uow.Deliveries.GetAll(), d => Assert.True(d.AssignedAt <= d.PickedUpAt && d.PickedUpAt <= d.DropOffAt && d.DropOffAt <= d.ConfirmedAt));
        Assert.Equal(
            ["Create", "Create", "Create", "Propose", "Propose"],
            uow.AuditEvents.GetAll().Take(5).Select(o => o.Action));
        Assert.Single(uow.AuditEvents.GetAll(), o => o.Action == AuditActions.CloseNeedRequest && o.EntityId == asev.Id);
    }

    // ---------- Denetim kaydı ile asıl işlem aynı transaction'da ----------

    [Fact]
    public void AuditYazilamazsa_GercekSqliteHatasi_BagisVeKalemleriKaliciOlmaz()
    {
        KullanicilariEkle(_db.Store);
        _db.Execute("CREATE TRIGGER TR_Test_AuditHata BEFORE INSERT ON AuditEvents BEGIN SELECT RAISE(ABORT, 'denetim yazilamadi'); END;");
        var bagis = new DonationService(_db.Store, Saat(Simdi));

        Assert.Throws<SqliteException>(() => bagis.CreateDonation(FirinId, [Kalem()]));

        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Donations;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM DonationItems;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));

        // Kilit bırakılmıştır: tetikleyici kaldırılınca aynı işlem başarılı olur.
        _db.Execute("DROP TRIGGER TR_Test_AuditHata;");
        Assert.True(bagis.CreateDonation(FirinId, [Kalem()]).IsSuccess);
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Donations;"));
    }

    [Fact]
    public void AT19_KabulIlkYazimdanSonraHataVerirse_TahsisProposedKalir_TeslimatVeOlayOlusmaz()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        var id = Tahsis(_db.Store, AllocationStatus.Proposed, 20m, Simdi.AddDays(1));
        _db.Execute("CREATE TRIGGER TR_Test_TeslimatHata BEFORE INSERT ON Deliveries BEGIN SELECT RAISE(ABORT, 'teslimat yazilamadi'); END;");
        var tahsis = new AllocationService(_db.Store, Saat(Simdi), new ExpirationService(_db.Store));

        Assert.Throws<SqliteException>(() => tahsis.AcceptProposal(AsevId, id));

        Assert.Equal("Proposed", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Deliveries;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));
    }

    [Fact]
    public void Iptal_OlayYazilamazsa_GercekSqliteHatasi_TahsisAcceptedKalir_SonraIptalEdilir_BR16()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        var id = Tahsis(_db.Store, AllocationStatus.Accepted, 20m, Simdi.AddDays(1));
        _db.Execute("CREATE TRIGGER TR_Test_IptalHata BEFORE INSERT ON AuditEvents WHEN NEW.Action = 'Cancel' BEGIN SELECT RAISE(ABORT, 'x'); END;");
        var tahsis = new AllocationService(_db.Store, Saat(Simdi), new ExpirationService(_db.Store));

        Assert.Throws<SqliteException>(() => tahsis.CancelAllocation(YoneticiId, id, "Bağışçı teslim edemeyecek."));

        Assert.Equal("Accepted", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));

        _db.Execute("DROP TRIGGER TR_Test_IptalHata;");
        Assert.True(tahsis.CancelAllocation(YoneticiId, id, "Bağışçı teslim edemeyecek.").IsSuccess);
        Assert.Equal("Cancelled", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents WHERE Action = 'Cancel';"));
    }

    [Fact]
    public void TeslimOnayi_TalepKapanisOlayiYazilamazsa_GercekSqliteHatasi_OnayTeslimatVeTalepKapanisiGeriAlinir_FR22()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        var id = Tahsis(_db.Store, AllocationStatus.AwaitingConfirmation, 20m, Simdi.AddDays(1));
        _db.Execute("CREATE TRIGGER TR_Test_KapanisHata BEFORE INSERT ON AuditEvents WHEN NEW.Action = 'CloseNeedRequest' BEGIN SELECT RAISE(ABORT, 'x'); END;");
        var teslimat = new DeliveryService(_db.Store, Saat(Simdi), new ExpirationService(_db.Store));

        Assert.Throws<SqliteException>(() => teslimat.ConfirmDelivery(AsevId, id));

        Assert.Equal("AwaitingConfirmation", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Deliveries WHERE ConfirmedAt IS NOT NULL;"));
        Assert.Equal("Open", _db.Scalar<string>("SELECT Status FROM NeedRequests WHERE Id = 1;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));

        _db.Execute("DROP TRIGGER TR_Test_KapanisHata;");
        Assert.True(teslimat.ConfirmDelivery(AsevId, id).IsSuccess);
        Assert.Equal("Delivered", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Equal("Closed", _db.Scalar<string>("SELECT Status FROM NeedRequests WHERE Id = 1;"));
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Deliveries WHERE ConfirmedAt IS NOT NULL;"));
    }

    [Theory]
    [InlineData(AllocationStatus.Accepted, "Assign", "Assigned")]
    [InlineData(AllocationStatus.Assigned, "PickUp", "PickedUp")]
    [InlineData(AllocationStatus.PickedUp, "DropOff", "AwaitingConfirmation")]
    public void GonulluAdimi_OlayYazilamazsa_GercekSqliteHatasi_TahsisVeTeslimatDegismez_SonraTamamlanir_BR16(
        AllocationStatus baslangic, string eylem, string sonuc)
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        var id = Tahsis(_db.Store, baslangic, 20m, Simdi.AddDays(1));
        var teslimatOnce = TeslimatSatiri(id);
        _db.Execute($"CREATE TRIGGER TR_Test_GonulluHata BEFORE INSERT ON AuditEvents WHEN NEW.Action = '{eylem}' BEGIN SELECT RAISE(ABORT, 'x'); END;");
        var teslimat = new DeliveryService(_db.Store, Saat(Simdi), new ExpirationService(_db.Store));
        Func<OperationResult> adim = eylem switch
        {
            "Assign" => () => teslimat.ClaimTask(GonulluId, id),
            "PickUp" => () => teslimat.ReportPickedUp(GonulluId, id),
            _ => () => teslimat.ReportDroppedOff(GonulluId, id)
        };

        Assert.Throws<SqliteException>(() => adim());

        Assert.Equal(baslangic.ToString(), _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Equal(teslimatOnce, TeslimatSatiri(id));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));

        _db.Execute("DROP TRIGGER TR_Test_GonulluHata;");
        Assert.True(adim().IsSuccess);
        Assert.Equal(sonuc, _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.NotEqual(teslimatOnce, TeslimatSatiri(id));
    }

    [Fact]
    public void SorunKaydiSonrasi_SorunCozulur_TeslimatNormalAkislaDeliveredOlur_AT39b()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        var id = Tahsis(_db.Store, AllocationStatus.PickedUp, 20m, Simdi.AddDays(1));
        var saat = Saat(Simdi);
        var tahsis = new AllocationService(_db.Store, saat, new ExpirationService(_db.Store));
        var teslimat = new DeliveryService(_db.Store, saat, new ExpirationService(_db.Store));

        Assert.True(tahsis.ReportDeliveryProblem(YoneticiId, id, "Kurum kapalıydı, teslim ertesi güne kaldı.").IsSuccess);
        Assert.Equal("PickedUp", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));

        Assert.True(teslimat.ReportDroppedOff(GonulluId, id).IsSuccess);
        var onay = teslimat.ConfirmDelivery(AsevId, id);

        Assert.True(onay.IsSuccess, onay.Error?.Message);
        Assert.Equal("Delivered", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Equal("Closed", _db.Scalar<string>("SELECT Status FROM NeedRequests WHERE Id = 1;"));
        Assert.Equal(
            "ReportDeliveryProblem,DropOff,Confirm",
            _db.Scalar<string>($"SELECT group_concat(Action, ',') FROM (SELECT Action FROM AuditEvents WHERE EntityType = 'Allocation' AND EntityId = {id} ORDER BY Id);"));
    }

    [Fact]
    public void BasarisizTeslimKapatma_OlayYazilamazsa_GercekSqliteHatasi_TahsisPickedUpKalir_SonraKapatilir_AT38()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        var id = Tahsis(_db.Store, AllocationStatus.PickedUp, 20m, Simdi.AddDays(1));
        _db.Execute("CREATE TRIGGER TR_Test_KapatmaHata BEFORE INSERT ON AuditEvents WHEN NEW.Action = 'CloseFailedDelivery' BEGIN SELECT RAISE(ABORT, 'x'); END;");
        var tahsis = new AllocationService(_db.Store, Saat(Simdi), new ExpirationService(_db.Store));
        const string gerekce = "Araç kaza yaptı, gıda kullanılamaz durumda.";

        Assert.Throws<SqliteException>(() => tahsis.CloseFailedDelivery(YoneticiId, id, gerekce));

        Assert.Equal("PickedUp", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));

        _db.Execute("DROP TRIGGER TR_Test_KapatmaHata;");
        Assert.True(tahsis.CloseFailedDelivery(YoneticiId, id, gerekce).IsSuccess);
        Assert.Equal("DeliveryFailed", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Deliveries WHERE ConfirmedAt IS NOT NULL;"));
    }

    [Fact]
    public void GercekCommitHatasi_ErtelenmisYabanciAnahtar_HicbirYazimKalmaz_KilitBirakilir()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);

        // Test düzeneği: her denetim kaydında, commit anında denetlenen (ertelenmiş) bir yabancı anahtarı bozan satır eklenir. Böylece hata
        // ekleme sırasında değil, gerçek COMMIT sırasında oluşur.
        _db.Execute("""
            CREATE TABLE TestEbeveyn (Id INTEGER PRIMARY KEY);
            CREATE TABLE TestCocuk (EbeveynId INTEGER REFERENCES TestEbeveyn (Id) DEFERRABLE INITIALLY DEFERRED);
            CREATE TRIGGER TR_Test_CommitHata AFTER INSERT ON AuditEvents BEGIN INSERT INTO TestCocuk (EbeveynId) VALUES (999); END;
            """);
        var eslestirme = new MatchingService(_db.Store, Saat(Simdi), new ExpirationService(_db.Store));

        var hata = Assert.Throws<SqliteException>(() => eslestirme.RunMatching(YoneticiId));

        Assert.Equal(19, hata.SqliteErrorCode);
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Allocations;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM TestCocuk;"));

        _db.Execute("DROP TRIGGER TR_Test_CommitHata;");
        Assert.Equal(2, eslestirme.RunMatching(YoneticiId).Value.Proposals.Count);
    }

    [Fact]
    public void CommitHatasi_IsBirimiAtilmadanBile_KilidiBirakir_IsBirimiYenidenKullanilamaz()
    {
        KullanicilariEkle(_db.Store);
        _db.Execute("""
            CREATE TABLE TestEbeveyn (Id INTEGER PRIMARY KEY);
            CREATE TABLE TestCocuk (EbeveynId INTEGER REFERENCES TestEbeveyn (Id) DEFERRABLE INITIALLY DEFERRED);
            CREATE TRIGGER TR_Test_CommitHata AFTER INSERT ON AuditEvents BEGIN INSERT INTO TestCocuk (EbeveynId) VALUES (999); END;
            """);

        var uow = _db.Store.Begin(UnitOfWorkMode.Write);
        uow.AuditEvents.Add(new FoodCycle.Entities.Audit.AuditEvent("User", 1, "Activate", YoneticiId, TestData.T0, "x"));
        Assert.Throws<SqliteException>(uow.Commit);

        // Dispose çağrılmadı: kilit yine de bırakılmış olmalı ve iş birimi kullanılamamalı.
        using (var baska = _db.Reopen(TimeSpan.FromSeconds(1)).Begin(UnitOfWorkMode.Write))
        {
            Assert.Equal(UnitOfWorkMode.Write, baska.Mode);
        }

        Assert.Throws<InvalidOperationException>(uow.Commit);
        Assert.ThrowsAny<InvalidOperationException>(() => uow.Users.GetAll());
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));
        uow.Dispose();
    }

    [Fact]
    public void AT26_SureAsimiYazimindaHata_HicbirTahsisVeOlayDegismez_TekrarCalistirmaTutarli()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        Tahsis(_db.Store, AllocationStatus.Proposed, 5m, Simdi.AddHours(-1));
        Tahsis(_db.Store, AllocationStatus.Accepted, 5m, Simdi.AddHours(-1));
        Tahsis(_db.Store, AllocationStatus.PickedUp, 5m, Simdi.AddHours(-1));
        _db.Execute("""
            CREATE TRIGGER TR_Test_IkinciOlayHata BEFORE INSERT ON AuditEvents
            WHEN (SELECT COUNT(*) FROM AuditEvents) >= 1
            BEGIN SELECT RAISE(ABORT, 'ikinci olay yazilamadi'); END;
            """);
        var sure = new ExpirationService(_db.Store);

        Assert.Throws<SqliteException>(() => sure.ExpireOverdueAllocations(YoneticiId, Simdi));

        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Allocations WHERE Status = 'Expired';"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));

        _db.Execute("DROP TRIGGER TR_Test_IkinciOlayHata;");
        Assert.Equal(2, sure.ExpireOverdueAllocations(YoneticiId, Simdi).Value.Expired.Count);
        Assert.Empty(sure.ExpireOverdueAllocations(YoneticiId, Simdi).Value.Expired);
        Assert.Equal("PickedUp", _db.Scalar<string>("SELECT Status FROM Allocations WHERE Id = 3;"));
    }

    [Fact]
    public void KullaniciPasiflestirme_VeOlayi_AyniTransactionda_SqliteUzerinde()
    {
        KullanicilariEkle(_db.Store);
        _db.Execute("CREATE TRIGGER TR_Test_AuditHata BEFORE INSERT ON AuditEvents BEGIN SELECT RAISE(ABORT, 'x'); END;");
        var yonetim = new UserManagementService(_db.Store, Saat(Simdi));

        Assert.Throws<SqliteException>(() => yonetim.Deactivate(YoneticiId, FirinId));

        Assert.Equal(1L, _db.Scalar<long>($"SELECT IsActive FROM Users WHERE Id = {FirinId};"));
    }

    // ---------- P-14 girişte ----------

    [Fact]
    public void Giris_EpostaBuyukKucukHarfFarkliyla_SqliteUzerindeBasarili()
    {
        var hasher = new PasswordHasher();
        _db.Store.SeedUsersIfMissing([new Admin(9, "Yönetici", "Yonetici@Example.com", hasher.Hash("dogru-parola-123"))]);
        var giris = new AuthenticationService(_db.Store, hasher);

        var sonuc = giris.Login("  YONETICI@EXAMPLE.COM ", "dogru-parola-123");

        Assert.True(sonuc.IsSuccess);
        Assert.Equal((9, "Yonetici@Example.com"), (sonuc.Value.UserId, sonuc.Value.Email));
    }

    // ---------- P-17 demo kullanıcıları ----------

    [Fact]
    public void Demo_HesaplarOlusturulur_RastgeleParolaylaGirisYapilir_ParolaSaklanmaz()
    {
        var hasher = new PasswordHasher();
        var demo = new DemoDataSeeder(_db.Store, _db.Store, hasher);

        var sonuc = demo.SeedDemoUsers();

        Assert.Equal((5, 0), (sonuc.Added, sonuc.AlreadyPresent));
        Assert.Equal(DemoDataSeeder.Accounts.Select(a => a.Email), sonuc.NewCredentials.Select(c => c.Email));
        Assert.All(sonuc.NewCredentials, c => Assert.Equal(16, c.Password.Length));
        Assert.Equal(5, sonuc.NewCredentials.Select(c => c.Password).Distinct().Count());

        var giris = new AuthenticationService(_db.Store, hasher);
        foreach (var kimlik in sonuc.NewCredentials)
        {
            var oturum = giris.Login(kimlik.Email, kimlik.Password);
            Assert.True(oturum.IsSuccess);
            Assert.Equal(kimlik.Role, oturum.Value.Role);
        }

        using var uow = _db.Store.Begin(UnitOfWorkMode.Read);
        Assert.All(uow.Users.GetAll(), u => Assert.StartsWith("FCPBKDF2$", u.PasswordHash, StringComparison.Ordinal));
        Assert.All(sonuc.NewCredentials, c => Assert.DoesNotContain(c.Password, string.Join("|", uow.Users.GetAll().Select(u => u.PasswordHash))));
    }

    [Fact]
    public void Demo_TekrarCalistirma_HesaplariCogaltmaz_DegistirmezVeParolaGostermez()
    {
        var hasher = new PasswordHasher();
        var demo = new DemoDataSeeder(_db.Store, _db.Store, hasher);
        var ilk = demo.SeedDemoUsers();
        var ozetler = Ozetler();

        var ikinci = demo.SeedDemoUsers();

        Assert.Equal((0, 5), (ikinci.Added, ikinci.AlreadyPresent));
        Assert.Empty(ikinci.NewCredentials);
        Assert.Equal(5L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
        Assert.Equal(ozetler, Ozetler());
        Assert.True(new AuthenticationService(_db.Store, hasher).Login(ilk.NewCredentials[0].Email, ilk.NewCredentials[0].Password).IsSuccess);
    }

    [Fact]
    public void Demo_EksikHesaplarTamamlanir_VarOlanlarDokunulmaz_KimliklerCakismaz()
    {
        var hasher = new PasswordHasher();
        _db.Store.SeedUsersIfMissing([new Admin(7, "Var Olan", "admin@foodcycle.example", "onceki-ozet")]);

        var sonuc = new DemoDataSeeder(_db.Store, _db.Store, hasher).SeedDemoUsers();

        Assert.Equal((4, 1), (sonuc.Added, sonuc.AlreadyPresent));
        Assert.DoesNotContain(sonuc.NewCredentials, c => c.Email == "admin@foodcycle.example");
        Assert.Equal("onceki-ozet", _db.Scalar<string>("SELECT PasswordHash FROM Users WHERE Id = 7;"));
        Assert.Equal([7L, 8L, 9L, 10L, 11L], Kimlikler());
    }

    [Fact]
    public void Demo_UretimVeriTabaninda_Reddedilir_HicbirSeyYazilmaz()
    {
        using var uretim = new SqliteTestDatabase(SqliteDatabaseKind.Production);
        var demo = new DemoDataSeeder(uretim.Store, uretim.Store, new PasswordHasher());

        Assert.Throws<InvalidOperationException>(demo.SeedDemoUsers);
        Assert.Throws<InvalidOperationException>(() => uretim.Store.SeedUsersIfMissing([TestData.NewAdmin()]));
        Assert.Equal(0L, uretim.Scalar<long>("SELECT COUNT(*) FROM Users;"));
        Assert.False(uretim.Store.IsDemoDatabase);
    }

    [Fact]
    public void Demo_EklemeSirasindaHata_HicbirDemoHesabiKalmaz()
    {
        _db.Store.SeedUsersIfMissing([new Admin(3, "Çakışan Kimlik", "baska@example.com", "x")]);
        _db.Execute("CREATE TRIGGER TR_Test_UcuncuKullaniciHata BEFORE INSERT ON Users WHEN (SELECT COUNT(*) FROM Users) >= 3 BEGIN SELECT RAISE(ABORT, 'x'); END;");

        Assert.Throws<SqliteException>(() => new DemoDataSeeder(_db.Store, _db.Store, new PasswordHasher()).SeedDemoUsers());

        Assert.Equal([3L], Kimlikler());
    }

    // ---------- Yardımcılar ----------

    private static void Adim(FakeTimeProvider saat, Func<OperationResult> islem)
    {
        saat.Advance(TimeSpan.FromMinutes(5));
        var sonuc = islem();
        Assert.True(sonuc.IsSuccess, sonuc.Error?.Message);
    }

    private string TeslimatSatiri(int tahsisId) =>
        _db.Scalar<string>($"SELECT coalesce(VolunteerId, '-') || '|' || coalesce(AssignedAt, '-') || '|' || coalesce(PickedUpAt, '-') || '|' || coalesce(DropOffAt, '-') FROM Deliveries WHERE AllocationId = {tahsisId};");

    private static NeedRequestInput Girdi(decimal miktar, Priority oncelik) =>
        new(FoodCategory.BakeryGoods, "Ekmek", miktar, Unit.Adet, oncelik, Simdi.AddDays(3), StorageCondition.Ambient);

    private static DonationItemInput Kalem() =>
        new(FoodCategory.BakeryGoods, "Simit", 10m, Unit.Adet, Simdi.AddDays(2), null, StorageCondition.Ambient, true, null);

    private List<string> Ozetler()
    {
        using var uow = _db.Store.Begin(UnitOfWorkMode.Read);
        return uow.Users.GetAll().Select(u => u.PasswordHash).ToList();
    }

    private List<long> Kimlikler()
    {
        using var uow = _db.Store.Begin(UnitOfWorkMode.Read);
        return uow.Users.GetAll().Select(u => (long)u.Id).ToList();
    }
}
