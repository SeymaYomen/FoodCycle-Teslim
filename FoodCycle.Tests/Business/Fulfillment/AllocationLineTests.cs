using FoodCycle.Business.Auditing;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Fulfillment;

/// <summary>
/// FR-07, AT-25: bağış ve talep görünümlerinde her tahsis kendi durumu, "süresi doldu, işlenmedi", teslimatta ve sorun kaydı işaretleriyle görünür.
/// Süre kararı <c>ReservationPolicy.Assess</c>'ten gelir; listeleme hiçbir şey yazmaz.
/// </summary>
[Trait("Depo", "Sahte")]
public sealed class AllocationLineTests
{
    private const int BagisciId = 1;
    private const int AliciId = 2;
    private const int YoneticiId = 4;
    private static readonly DateTime Simdi = ServiceHarness.Simdi;

    public static TheoryData<AllocationStatus> TumDurumlar() => new(Enum.GetValues<AllocationStatus>());

    [Theory]
    [MemberData(nameof(TumDurumlar))]
    public void Isaretler_Duruma_Ve_SonTariheGoreDogrudur_BagisVeTalepAyniSonucuVerir(AllocationStatus durum)
    {
        var duzen = Hazirla();
        duzen.SeedAllocation(durum, 1, 1, 5m, reservedUntilUtc: Simdi);
        duzen.SeedAllocation(durum, 1, 1, 5m, reservedUntilUtc: Simdi.AddTicks(1));

        var kalem = Assert.Single(Assert.Single(new DonationService(duzen.Fabrika, duzen.Saat).ListDonations(BagisciId).Value).Items);
        var talep = new NeedRequestService(duzen.Fabrika, duzen.Saat).GetNeedRequest(AliciId, 1).Value;

        var suresiAsilabilir = durum is AllocationStatus.Proposed or AllocationStatus.Accepted or AllocationStatus.Assigned;
        var teslimatta = durum is AllocationStatus.PickedUp or AllocationStatus.AwaitingConfirmation;
        Assert.Equal(
            [(1, durum, suresiAsilabilir, teslimatta), (2, durum, false, teslimatta)],
            kalem.Allocations.Select(t => (t.AllocationId, t.Status, t.IsOverdueUnprocessed, t.IsInDelivery)));
        Assert.Equal(kalem.Allocations, talep.Allocations);
    }

    [Fact]
    public void SorunKaydi_YalnizcaTahsiseAitReportDeliveryProblemOlayiylaIsaretlenir()
    {
        var duzen = Hazirla();
        duzen.SeedAllocation(AllocationStatus.PickedUp, 1, 1, 5m, Simdi.AddDays(1));
        duzen.SeedAllocation(AllocationStatus.PickedUp, 1, 1, 5m, Simdi.AddDays(1));
        duzen.SeedAllocation(AllocationStatus.PickedUp, 1, 1, 5m, Simdi.AddDays(1));
        duzen.Hazirla(uow =>
        {
            uow.AuditEvents.Add(Olay(AuditEntityTypes.Allocation, 1, AuditActions.ReportDeliveryProblem));
            uow.AuditEvents.Add(Olay(AuditEntityTypes.Allocation, 2, AuditActions.PickUp));
            uow.AuditEvents.Add(Olay(AuditEntityTypes.Delivery, 3, AuditActions.ReportDeliveryProblem));
        });

        var kalem = Assert.Single(Assert.Single(new DonationService(duzen.Fabrika, duzen.Saat).ListDonations(YoneticiId).Value).Items);

        Assert.Equal([true, false, false], kalem.Allocations.Select(t => t.HasProblemReport));
    }

    [Fact]
    public void Listeleme_SuresiDolmusTahsisiDegistirmez_HicbirSeyYazmaz_AT25()
    {
        var duzen = Hazirla();
        duzen.SeedAllocation(AllocationStatus.Proposed, 1, 1, 5m, reservedUntilUtc: Simdi.AddHours(-1));
        var once = duzen.Anlik();

        new DonationService(duzen.Fabrika, duzen.Saat).ListDonations(BagisciId);
        new NeedRequestService(duzen.Fabrika, duzen.Saat).ListNeedRequests(AliciId);

        var sonra = duzen.Anlik();
        Assert.Empty(duzen.Yazimlar);
        Assert.Equal(0, duzen.Commits);
        Assert.Equal(once.Allocations.OrderBy(k => k.Key), sonra.Allocations.OrderBy(k => k.Key));
        Assert.Equal(once.AuditEvents.Count, sonra.AuditEvents.Count);
        Assert.Equal(AllocationStatus.Proposed, duzen.Anlik().Allocations[1].Status);
    }

    private static ServiceHarness Hazirla()
    {
        var duzen = new ServiceHarness(
            TestData.NewDonor(BagisciId), TestData.NewRecipient(AliciId), TestData.NewVolunteer(3), TestData.NewAdmin(YoneticiId));
        duzen.SeedDonation(BagisciId, 1);
        duzen.SeedNeed(AliciId, 30m);
        return duzen;
    }

    private static AuditEvent Olay(string varlik, int kimlik, string eylem) =>
        new(varlik, kimlik, eylem, YoneticiId, Simdi, "Deneme olayı.");
}
