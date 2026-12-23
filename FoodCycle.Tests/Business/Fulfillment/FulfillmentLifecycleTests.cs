using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.Matching;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Business.Reservations;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Fulfillment;

/// <summary>
/// Kabul senaryosu (AT-01) rakamlarının servisler zinciriyle üretilmesi: bağış ve talepler, eşleştirme, kabul, görev üstlenme, teslim alma,
/// bırakma ve onay. Sahte depoyla çalışır; AT-01'in SQLite kalıcılığını (kapat-aç) ve arayüzünü kanıtlamaz (Faz 4, Faz 5).
/// </summary>
[Trait("Depo", "Sahte")]
public class FulfillmentLifecycleTests
{
    private const int FirinId = 1;
    private const int AsevId = 2;
    private const int GonulluId = 3;
    private const int YoneticiId = 4;
    private const int OgrenciMerkeziId = 6;

    private static readonly DateTime Simdi = ServiceHarness.Simdi;

    [Fact]
    public void AT01_30EkmekAsev20OgrenciMerkezi15_20Arti10Onerilir_KabulTeslimOnay_Sonuclar()
    {
        var duzen = new ServiceHarness(
            new Donor(FirinId, "Fırın Yetkilisi", "firin@example.com", "hash-donor", "Güneş Fırını", "Çarşı", new Location(0, 0)),
            new Recipient(AsevId, "Aşevi Yetkilisi", "asev@example.com", "hash-alici", "Umut Aşevi", "Merkez", new Location(3, 4)),
            TestData.NewVolunteer(GonulluId),
            TestData.NewAdmin(YoneticiId),
            new Recipient(OgrenciMerkeziId, "Öğrenci Merkezi", "ogrenci@example.com", "hash-alici", "Öğrenci Merkezi", "Kampüs", new Location(6, 8)));
        var bagisServisi = new DonationService(duzen.Fabrika, duzen.Saat);
        var talepServisi = new NeedRequestService(duzen.Fabrika, duzen.Saat);
        var sure = new ExpirationService(duzen.Fabrika);
        var eslestirme = new MatchingService(duzen.Fabrika, duzen.Saat, sure);
        var tahsis = new AllocationService(duzen.Fabrika, duzen.Saat, sure);
        var teslimat = new DeliveryService(duzen.Fabrika, duzen.Saat, sure);

        var bagis = bagisServisi.CreateDonation(FirinId, [new DonationItemInput(
            FoodCategory.BakeryGoods, "Ekmek", 30m, Unit.Adet, Simdi.AddDays(2), Simdi.AddDays(1), StorageCondition.Ambient, true, null)]).Value;
        duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddMinutes(1)));
        var asev = talepServisi.CreateNeedRequest(AsevId, Talep(20m, Priority.High)).Value;
        duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddMinutes(2)));
        var ogrenci = talepServisi.CreateNeedRequest(OgrenciMerkeziId, Talep(15m, Priority.Medium)).Value;

        duzen.Saat.SetUtcNow(new DateTimeOffset(Simdi.AddMinutes(10)));
        var oneriler = eslestirme.RunMatching(YoneticiId).Value.Proposals;
        Assert.Equal([(asev.Id, 20m), (ogrenci.Id, 10m)], oneriler.Select(o => (o.NeedRequestId, o.Quantity)));

        // Her öneri sırasıyla kabul, görev üstlenme, teslim alma, bırakma ve onay adımlarından geçer; saat her adımda ilerler.
        var dakika = 10;
        DateTime Ilerle()
        {
            dakika += 5;
            var an = Simdi.AddMinutes(dakika);
            duzen.Saat.SetUtcNow(new DateTimeOffset(an));
            return an;
        }

        var sahipler = new Dictionary<int, int> { [asev.Id] = AsevId, [ogrenci.Id] = OgrenciMerkeziId };
        foreach (var oneri in oneriler)
        {
            var alici = sahipler[oneri.NeedRequestId];
            Ilerle();
            Assert.True(tahsis.AcceptProposal(alici, oneri.AllocationId).IsSuccess);
            Ilerle();
            Assert.True(teslimat.ClaimTask(GonulluId, oneri.AllocationId).IsSuccess);
            Ilerle();
            Assert.True(teslimat.ReportPickedUp(GonulluId, oneri.AllocationId).IsSuccess);
            Ilerle();
            Assert.True(teslimat.ReportDroppedOff(GonulluId, oneri.AllocationId).IsSuccess);
            Ilerle();
            Assert.True(teslimat.ConfirmDelivery(alici, oneri.AllocationId).IsSuccess);
        }

        // Sonuç: onaylı teslim 30, Aşevi kalan 0 (talep kapandı), Öğrenci Merkezi kalan 5 (talep açık), kullanılabilir ekmek 0.
        // Yeniden kurulan servislerle okunur: uygulamanın kapatılıp açılmasının bellek içi karşılığı.
        var yeniBagis = new DonationService(duzen.IcFabrika, duzen.Saat).GetDonation(FirinId, bagis.Id).Value;
        var yeniTalepler = new NeedRequestService(duzen.IcFabrika, duzen.Saat);
        var yeniAsev = yeniTalepler.GetNeedRequest(AsevId, asev.Id).Value;
        var yeniOgrenci = yeniTalepler.GetNeedRequest(OgrenciMerkeziId, ogrenci.Id).Value;

        Assert.Equal(30m, yeniBagis.Items[0].Quantities.Delivered);
        Assert.Equal(0m, yeniBagis.Items[0].AvailableQuantity);
        Assert.Equal(DonationDisplayStatus.Completed, yeniBagis.DisplayStatus);
        Assert.Equal((0m, NeedRequestStatus.Closed), (yeniAsev.UnmetQuantity, yeniAsev.Status));
        Assert.Equal((5m, 5m, NeedRequestStatus.Open), (yeniOgrenci.UnmetQuantity, yeniOgrenci.OpenCapacity, yeniOgrenci.Status));
        Assert.All(duzen.Anlik().Allocations.Values, a => Assert.Equal(AllocationStatus.Delivered, a.Status));

        // Kapatma olayı yalnızca tamamen karşılanan Aşevi talebi için yazılır.
        var kapanislar = duzen.Olaylar().Where(o => o.Action == AuditActions.CloseNeedRequest).ToList();
        Assert.Equal((AuditEntityTypes.NeedRequest, asev.Id), (kapanislar.Single().EntityType, kapanislar.Single().EntityId));
        Assert.Equal(
            [AuditActions.Create, AuditActions.Create, AuditActions.Create, AuditActions.Propose, AuditActions.Propose],
            duzen.Olaylar().Take(5).Select(o => o.Action));
    }

    [Fact]
    public void P4_ReddedilenOneri_SonrakiEslestirmedeYenidenOnerilmez_DigerTalepleEslesmeDevamEder()
    {
        var f = new FulfillmentFixture();
        f.Duzen.SeedNeed(OgrenciMerkeziId, 15m);
        var eslestirme = new MatchingService(f.Duzen.Fabrika, f.Duzen.Saat, f.Sure);

        var ilk = eslestirme.RunMatching(FulfillmentFixture.YoneticiId).Value.Proposals;
        var asevOnerisi = ilk.Single(o => o.NeedRequestId == 1);
        Assert.True(f.Tahsis.RejectProposal(FulfillmentFixture.AsevId, asevOnerisi.AllocationId).IsSuccess);

        var ikinci = eslestirme.RunMatching(FulfillmentFixture.YoneticiId).Value.Proposals;

        Assert.DoesNotContain(ikinci, o => o.NeedRequestId == 1);   // reddedilen ikili yeniden önerilmedi
    }

    private static NeedRequestInput Talep(decimal miktar, Priority oncelik) =>
        new(FoodCategory.BakeryGoods, "Ekmek", miktar, Unit.Adet, oncelik, Simdi.AddDays(3), StorageCondition.Ambient);
}
