using FoodCycle.Business.Auditing;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.Matching;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Business.Reporting;
using FoodCycle.Business.Reservations;
using FoodCycle.Entities.Allocations;
using FoodCycle.Tests.Support.Sqlite;
using static FoodCycle.Tests.Integration.Sqlite.SqliteScenario;

namespace FoodCycle.Tests.Integration.Sqlite;

/// <summary>
/// DD-47: Faz 5 okuma servislerinin (tahsis ve görev listeleme, işlem geçmişi) gerçek SQLite dosyasında, gerçek iş akışından sonra çalışması ve
/// hiçbir şey yazmaması (AT-25).
/// </summary>
[Trait("Depo", "SQLite")]
public sealed class SqliteQueryIntegrationTests : IDisposable
{
    private readonly SqliteTestDatabase _db = new(busyTimeout: TimeSpan.FromSeconds(10));

    public void Dispose() => _db.Dispose();

    [Fact]
    public void At01Onerileri_AliciGorevVeGecmisGorunumlerindeDogruGorunur()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        var saat = Saat(Simdi);
        var sure = new ExpirationService(_db.Store);
        var oneriler = new MatchingService(_db.Store, saat, sure).RunMatching(YoneticiId).Value.Proposals;
        Assert.True(new AllocationService(_db.Store, saat, sure).AcceptProposal(AsevId, oneriler[0].AllocationId).IsSuccess);

        var yeniden = _db.Reopen();
        var sorgu = new AllocationQueryService(yeniden, saat);

        var asevi = Assert.Single(sorgu.ListAllocations(AsevId).Value);
        Assert.Equal(AllocationStatus.Accepted, asevi.Status);
        Assert.Equal(20m, asevi.Quantity);
        Assert.Equal(oneriler[0].Distance, asevi.Distance);
        Assert.Equal(oneriler[0].ReservedUntil, asevi.ReservedUntil);
        Assert.Equal("Merkez", asevi.DropOffAddress);   // DD-49: alıcı kendi teslim adresini görür
        Assert.Null(asevi.PickupAddress);                // bağışçının adresini görmez

        var ogrenci = Assert.Single(sorgu.ListAllocations(OgrenciMerkeziId).Value);
        Assert.Equal(AllocationStatus.Proposed, ogrenci.Status);
        Assert.Equal(10m, ogrenci.Quantity);

        var gorev = Assert.Single(sorgu.ListOpenDeliveryTasks(GonulluId).Value);
        Assert.Equal(asevi.Id, gorev.Id);
        Assert.Null(gorev.PickupAddress);   // DD-49: üstlenilmemiş görevde adres yoktur
        Assert.Null(gorev.DropOffAddress);

        Assert.Equal(2, sorgu.ListAllocations(FirinId).Value.Count);
        Assert.Equal(2, sorgu.ListAllocations(YoneticiId).Value.Count);

        var gecmis = new AuditLogService(yeniden).ListEntityHistory(YoneticiId, AuditEntityTypes.Allocation, asevi.Id).Value;
        Assert.Equal([AuditActions.Propose, AuditActions.Accept], gecmis.Select(o => o.Action));
        Assert.Equal(["Yönetici", "Aşevi Yetkilisi"], gecmis.Select(o => o.ActorName));
    }

    [Fact]
    public void AT25_SuresiDolmusOneri_ListelemedeIsaretlenir_VeriTabaniDegismez()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        var id = Tahsis(_db.Store, AllocationStatus.Proposed, 5m, Simdi.AddHours(1));
        var once = Sayimlar();

        var sorgu = new AllocationQueryService(_db.Store, Saat(Simdi.AddHours(1)));
        var tahsis = Assert.Single(sorgu.ListAllocations(YoneticiId).Value);
        sorgu.ListAllocations(AsevId);
        new AuditLogService(_db.Store).ListEvents(YoneticiId);

        Assert.Equal(id, tahsis.Id);
        Assert.True(tahsis.IsOverdueUnprocessed);
        Assert.Equal(AllocationStatus.Proposed, tahsis.Status);
        Assert.Equal(once, Sayimlar());
        Assert.Equal("Proposed", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
    }

    [Fact]
    public void AT25_BagisTalepVeRaporListeleri_TahsisleriKendiDurumlariylaIsaretler_VeriTabaniDegismez_FR07()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
        var suresiDolan = Tahsis(_db.Store, AllocationStatus.Proposed, 5m, Simdi.AddHours(1));
        var yolda = Tahsis(_db.Store, AllocationStatus.PickedUp, 5m, Simdi.AddDays(2), talepId: 2);
        Assert.True(new AllocationService(_db.Store, Saat(Simdi), new ExpirationService(_db.Store))
            .ReportDeliveryProblem(YoneticiId, yolda, "Araç arızalandı, teslim gecikecek.").IsSuccess);
        var once = Sayimlar();
        var saat = Saat(Simdi.AddHours(1));

        var kalem = Assert.Single(Assert.Single(new DonationService(_db.Store, saat).ListDonations(FirinId).Value).Items);
        var talepler = new NeedRequestService(_db.Store, saat);
        var asev = Assert.Single(talepler.ListNeedRequests(AsevId).Value);
        var ogrenci = talepler.GetNeedRequest(OgrenciMerkeziId, 2).Value;
        var rapor = new ReportingService(_db.Store, saat).GetReport(YoneticiId).Value;

        Assert.Equal(
            [(suresiDolan, AllocationStatus.Proposed, 5m, true, false, false), (yolda, AllocationStatus.PickedUp, 5m, false, true, true)],
            kalem.Allocations.Select(t => (t.AllocationId, t.Status, t.Quantity, t.IsOverdueUnprocessed, t.IsInDelivery, t.HasProblemReport)));
        Assert.Equal((suresiDolan, true), (Assert.Single(asev.Allocations).AllocationId, asev.Allocations[0].IsOverdueUnprocessed));
        Assert.Equal((yolda, true, true), (Assert.Single(ogrenci.Allocations).AllocationId, ogrenci.Allocations[0].IsInDelivery, ogrenci.Allocations[0].HasProblemReport));
        Assert.Equal(1, rapor.OverdueUnprocessedCount);
        Assert.Equal(once, Sayimlar());
        Assert.Equal("Proposed", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {suresiDolan};"));
    }

    private (long Tahsis, long Olay, long Teslimat) Sayimlar() => (
        _db.Scalar<long>("SELECT COUNT(*) FROM Allocations;"),
        _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"),
        _db.Scalar<long>("SELECT COUNT(*) FROM Deliveries;"));
}
