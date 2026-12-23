using FoodCycle.Business.Common;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.Matching;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Business.Reporting;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.Sqlite;
using static FoodCycle.Tests.Integration.Sqlite.SqliteScenario;

namespace FoodCycle.Tests.Integration.Sqlite;

/// <summary>
/// AT-28 (FR-26, BR-15, NFR-12): AT-01 zinciri gerçek servislerle SQLite üzerinde tamamlanır; Market'in tahsissiz makarna bağışı ve görevi
/// olmayan ikinci gönüllü eklenir; her rol kendi raporunu açar. Rapor veri tabanını değiştirmez ve uygulama yeniden açılınca aynı sonucu verir.
/// </summary>
[Trait("Depo", "SQLite")]
public sealed class SqliteReportingTests : IDisposable
{
    private const int MarketId = 7;
    private const int IkinciGonulluId = 8;

    private readonly SqliteTestDatabase _db = new(busyTimeout: TimeSpan.FromSeconds(5));
    private readonly FakeTimeProvider _saat = Saat(Simdi);

    public SqliteReportingTests()
    {
        KullanicilariEkle(_db.Store);
        _db.Store.SeedUsersIfMissing(
        [
            new Donor(MarketId, "Market Yetkilisi", "market@example.com", "hash-donor", "Mahalle Marketi", "Pazar", new Location(1, 1)),
            new Volunteer(IkinciGonulluId, "İkinci Gönüllü", "gonullu2@example.com", "hash-gonullu")
        ]);
        At01Tamamla();
    }

    public void Dispose() => _db.Dispose();

    private ReportingService Servis(SqliteDataStore? depo = null) => new(depo ?? _db.Store, _saat);

    [Fact]
    public void AT28_Yonetici_GenelRapor()
    {
        var rapor = Servis().GetReport(YoneticiId).Value;

        Assert.Equal(ReportScope.All, rapor.Scope);
        Assert.Equal(2, rapor.DonationCount);
        Assert.Equal(
            [
                (FoodCategory.BakeryGoods, "Ekmek", Unit.Adet, 30m, 30m, 0m, 0m, 0m),
                (FoodCategory.PackagedGoods, "Makarna", Unit.Paket, 12m, 0m, 0m, 0m, 12m)
            ],
            rapor.Products.Select(p => (p.Category, p.ProductName, p.Unit, p.Donated, p.Delivered, p.ActiveReserved, p.DeliveryFailed, p.Available)));

        Assert.Equal(2, rapor.ConfirmedDeliveries.Count);
        Assert.Equal(
            [("Umut Aşevi", 20m), ("Öğrenci Merkezi", 10m)],
            rapor.ConfirmedDeliveries.Select(d => (d.RecipientOrganizationName, d.Quantity)));
        Assert.All(rapor.ConfirmedDeliveries, d => Assert.Equal("Gönüllü", d.VolunteerName));

        Assert.Equal(
            [("Umut Aşevi", 20m, 20m, 0m, NeedRequestStatus.Closed), ("Öğrenci Merkezi", 15m, 10m, 5m, NeedRequestStatus.Open)],
            rapor.Needs.Select(n => (n.RecipientOrganizationName, n.Requested, n.Delivered, n.Unmet, n.Status)));

        Assert.Equal([new AllocationStatusCount(AllocationStatus.Delivered, 2)], rapor.AllocationsByStatus);
        Assert.Equal((0, 0, 0), (rapor.AwaitingConfirmationCount, rapor.DeliveryFailedCount, rapor.OverdueUnprocessedCount));
        Assert.Null(rapor.VolunteerTaskCount);
        Assert.Contains(new UserCountRow(UserRole.Volunteer, 2, 0), rapor.UserCounts);
    }

    [Fact]
    public void AT28_Bagiscilar_YalnizcaKendiBagislariniGorur()
    {
        var firin = Servis().GetReport(FirinId).Value;
        var market = Servis().GetReport(MarketId).Value;

        Assert.Equal(ReportScope.OwnDonations, firin.Scope);
        Assert.Equal(1, firin.DonationCount);
        var ekmek = Assert.Single(firin.Products);
        Assert.Equal(("Ekmek", 30m, 30m), (ekmek.ProductName, ekmek.Donated, ekmek.Delivered));
        Assert.Empty(firin.Needs);
        Assert.All(firin.ConfirmedDeliveries, d => Assert.Null(d.VolunteerName));
        Assert.Empty(firin.UserCounts);

        var makarna = Assert.Single(market.Products);
        Assert.Equal(("Makarna", 12m, 0m, 12m), (makarna.ProductName, makarna.Donated, makarna.Delivered, makarna.Available));
        Assert.Empty(market.ConfirmedDeliveries);
    }

    [Fact]
    public void AT28_Alici_YalnizcaKendiTalebiniGorur()
    {
        var rapor = Servis().GetReport(AsevId).Value;

        Assert.Equal(ReportScope.OwnNeedRequests, rapor.Scope);
        var talep = Assert.Single(rapor.Needs);
        Assert.Equal((20m, 20m, 0m), (talep.Requested, talep.Delivered, talep.Unmet));
        Assert.Empty(rapor.Products);
        Assert.Equal(0, rapor.DonationCount);
        Assert.Single(rapor.ConfirmedDeliveries);
    }

    [Fact]
    public void AT28_Gonulluler_YalnizcaKendiGorevSayisiniGorur()
    {
        var birinci = Servis().GetReport(GonulluId).Value;
        var ikinci = Servis().GetReport(IkinciGonulluId).Value;

        Assert.Equal(ReportScope.OwnDeliveries, birinci.Scope);
        Assert.Equal(2, birinci.VolunteerTaskCount);
        Assert.Equal(2, birinci.ConfirmedDeliveries.Count);
        Assert.All(birinci.ConfirmedDeliveries, d => Assert.Equal("Gönüllü", d.VolunteerName));
        Assert.Empty(birinci.Products);
        Assert.Empty(birinci.Needs);

        Assert.Equal(0, ikinci.VolunteerTaskCount);
        Assert.Empty(ikinci.ConfirmedDeliveries);
    }

    [Fact]
    public void AT28_RaporVeriTabaniniDegistirmez_YenidenAcinincaAyni()
    {
        var once = Sayilar();

        var ilk = Servis().GetReport(YoneticiId).Value;
        foreach (var id in new[] { FirinId, MarketId, AsevId, GonulluId, IkinciGonulluId })
        {
            Assert.True(Servis().GetReport(id).IsSuccess);
        }

        Assert.Equal(once, Sayilar());
        var yeniden = Servis(_db.Reopen()).GetReport(YoneticiId).Value;
        Assert.Equal(ilk.Products, yeniden.Products);
        Assert.Equal(ilk.Needs, yeniden.Needs);
        Assert.Equal(ilk.ConfirmedDeliveries, yeniden.ConfirmedDeliveries);
    }

    [Fact]
    public void TarihAraligi_BagisVeTalepleriOlusturmaZamaninaGoreSuzer()
    {
        // Ekmek bağışı Simdi'de, makarna bağışı Simdi + 1 saatte oluşturuldu.
        var rapor = Servis().GetReport(YoneticiId, new ReportPeriod(Simdi.AddMinutes(30), null)).Value;

        Assert.Equal(1, rapor.DonationCount);
        Assert.Equal("Makarna", Assert.Single(rapor.Products).ProductName);
        Assert.Empty(rapor.Needs);
        Assert.Empty(rapor.ConfirmedDeliveries);
    }

    private (long Kullanici, long Bagis, long Talep, long Tahsis, long Teslimat, long Olay) Sayilar() => (
        _db.Scalar<long>("SELECT COUNT(*) FROM Users;"),
        _db.Scalar<long>("SELECT COUNT(*) FROM Donations;"),
        _db.Scalar<long>("SELECT COUNT(*) FROM NeedRequests;"),
        _db.Scalar<long>("SELECT COUNT(*) FROM Allocations;"),
        _db.Scalar<long>("SELECT COUNT(*) FROM Deliveries;"),
        _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));

    /// <summary>AT-01: Fırın 30 ekmek; Aşevi 20, Öğrenci Merkezi 15 ister; 20 + 10 önerilir, kabul, teslim, onay. Sonra Market 12 paket makarna.</summary>
    private void At01Tamamla()
    {
        var bagis = new DonationService(_db.Store, _saat);
        var talep = new NeedRequestService(_db.Store, _saat);
        var sure = new ExpirationService(_db.Store);
        var tahsis = new AllocationService(_db.Store, _saat, sure);
        var teslimat = new DeliveryService(_db.Store, _saat, sure);

        Basarili(bagis.CreateDonation(FirinId, [new DonationItemInput(
            FoodCategory.BakeryGoods, "Ekmek", 30m, Unit.Adet, Simdi.AddDays(2), Simdi.AddDays(1), StorageCondition.Ambient, true, null)]));
        _saat.Advance(TimeSpan.FromMinutes(1));
        var asev = talep.CreateNeedRequest(AsevId, Ekmek(20m, Priority.High)).Value;
        _saat.Advance(TimeSpan.FromMinutes(1));
        var ogrenci = talep.CreateNeedRequest(OgrenciMerkeziId, Ekmek(15m, Priority.Medium)).Value;
        _saat.Advance(TimeSpan.FromMinutes(5));

        var sahipler = new Dictionary<int, int> { [asev.Id] = AsevId, [ogrenci.Id] = OgrenciMerkeziId };
        foreach (var oneri in new MatchingService(_db.Store, _saat, sure).RunMatching(YoneticiId).Value.Proposals)
        {
            var alici = sahipler[oneri.NeedRequestId];
            Basarili(tahsis.AcceptProposal(alici, oneri.AllocationId));
            Basarili(teslimat.ClaimTask(GonulluId, oneri.AllocationId));
            Basarili(teslimat.ReportPickedUp(GonulluId, oneri.AllocationId));
            Basarili(teslimat.ReportDroppedOff(GonulluId, oneri.AllocationId));
            Basarili(teslimat.ConfirmDelivery(alici, oneri.AllocationId));
        }

        _saat.SetUtcNow(new DateTimeOffset(Simdi.AddHours(1)));
        Basarili(bagis.CreateDonation(MarketId, [new DonationItemInput(
            FoodCategory.PackagedGoods, "Makarna", 12m, Unit.Paket, Simdi.AddDays(30), null, StorageCondition.Ambient, true, null)]));
        _saat.Advance(TimeSpan.FromMinutes(5));
    }

    private static NeedRequestInput Ekmek(decimal miktar, Priority oncelik) =>
        new(FoodCategory.BakeryGoods, "Ekmek", miktar, Unit.Adet, oncelik, Simdi.AddDays(3), StorageCondition.Ambient);

    private static void Basarili(OperationResult sonuc) => Assert.True(sonuc.IsSuccess, sonuc.Error?.Message);

    private static void Basarili<T>(OperationResult<T> sonuc)
        where T : notnull => Assert.True(sonuc.IsSuccess, sonuc.Error?.Message);
}
