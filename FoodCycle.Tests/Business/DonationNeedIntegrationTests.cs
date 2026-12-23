using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.NeedManagement;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business;

/// <summary>
/// DonationService ve NeedRequestService'in aynı depo üzerinde birlikte çalışması (F3-4). Eşleştirme, kabul ve teslim akışları
/// F3-6 ve F3-7'de uygulanacağından tahsisler sahte depoya hazır olarak yazılır; bu testler AT-01 kabul senaryosunun kendisi değil,
/// yalnızca senaryonun miktar rakamlarının F3-4 hesaplarıyla (QuantityLedger, DD-23) üretildiğini sınar. Sahte depo kullanıldığından
/// SQLite kalıcılığının kanıtı değildir.
/// </summary>
[Trait("Depo", "Sahte")]
public class DonationNeedIntegrationTests
{
    private const int FirinId = 1;
    private const int AsevId = 2;
    private const int OgrenciMerkeziId = 6;
    private const int YoneticiId = 4;

    private static readonly DateTime Simdi = ServiceHarness.Simdi;

    [Fact]
    public void KabulSenaryosuRakamlari_OnayliTeslim30_AsevKalan0_OgrenciKalan5_KullanilabilirEkmek0_YenidenAcinca()
    {
        var ortam = new Ortam();
        var bagis = ortam.Bagis.CreateDonation(FirinId, [Ekmek(30m)]).Value;
        var asev = ortam.Talep.CreateNeedRequest(AsevId, Talep(20m, Priority.High)).Value;
        var ogrenci = ortam.Talep.CreateNeedRequest(OgrenciMerkeziId, Talep(15m, Priority.Medium)).Value;
        var kalem = bagis.Items[0].Id;

        // Eşleştirme sonucu (20 + 10): kabul edilip teslim edilip onaylanmış hâliyle hazır yazılır.
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, kalem, asev.Id, 20m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Delivered, kalem, ogrenci.Id, 10m);

        foreach (var servisler in new[] { (ortam.Bagis, ortam.Talep), (ortam.YenidenAcilanBagis(), ortam.YenidenAcilanTalep()) })
        {
            var bagisGorunumu = servisler.Item1.GetDonation(FirinId, bagis.Id).Value;
            var asevGorunumu = servisler.Item2.GetNeedRequest(AsevId, asev.Id).Value;
            var ogrenciGorunumu = servisler.Item2.GetNeedRequest(OgrenciMerkeziId, ogrenci.Id).Value;

            Assert.Equal(30m, Assert.Single(bagisGorunumu.Items).Quantities.Delivered);
            Assert.Equal(0m, bagisGorunumu.Items[0].AvailableQuantity);
            Assert.Equal(DonationDisplayStatus.Completed, bagisGorunumu.DisplayStatus);
            Assert.Equal((0m, 0m), (asevGorunumu.UnmetQuantity, asevGorunumu.OpenCapacity));
            Assert.Equal((5m, 5m), (ogrenciGorunumu.UnmetQuantity, ogrenciGorunumu.OpenCapacity));
        }
    }

    [Fact]
    public void KabulSenaryosuOnerisi_20ArtiBir0Rezerve_KalanStok0_AsevKapasite0_OgrenciKapasite5_BagisInProgress()
    {
        var ortam = new Ortam();
        var bagis = ortam.Bagis.CreateDonation(FirinId, [Ekmek(30m)]).Value;
        var asev = ortam.Talep.CreateNeedRequest(AsevId, Talep(20m, Priority.High)).Value;
        var ogrenci = ortam.Talep.CreateNeedRequest(OgrenciMerkeziId, Talep(15m, Priority.Medium)).Value;
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, bagis.Items[0].Id, asev.Id, 20m);
        ortam.Duzen.SeedAllocation(AllocationStatus.Proposed, bagis.Items[0].Id, ogrenci.Id, 10m);

        var bagisGorunumu = ortam.Bagis.GetDonation(FirinId, bagis.Id).Value;
        var asevGorunumu = ortam.Talep.GetNeedRequest(AsevId, asev.Id).Value;
        var ogrenciGorunumu = ortam.Talep.GetNeedRequest(OgrenciMerkeziId, ogrenci.Id).Value;

        Assert.Equal(new ItemQuantities(30m, 30m, 0m, 0m, 0m), bagisGorunumu.Items[0].Quantities);
        Assert.Equal(0m, bagisGorunumu.Items[0].AvailableQuantity);
        Assert.Equal(DonationDisplayStatus.InProgress, bagisGorunumu.DisplayStatus);
        Assert.Equal((20m, 0m), (asevGorunumu.UnmetQuantity, asevGorunumu.OpenCapacity));
        Assert.Equal((15m, 5m), (ogrenciGorunumu.UnmetQuantity, ogrenciGorunumu.OpenCapacity));
    }

    [Fact]
    public void BasarisizTeslim_KalemdeTuketilirAmaTalebiKarsilamaz_KapasiteyiYenidenAcar()
    {
        var ortam = new Ortam();
        var bagis = ortam.Bagis.CreateDonation(FirinId, [Ekmek(30m)]).Value;
        var asev = ortam.Talep.CreateNeedRequest(AsevId, Talep(20m, Priority.High)).Value;
        ortam.Duzen.SeedAllocation(AllocationStatus.DeliveryFailed, bagis.Items[0].Id, asev.Id, 20m);

        var bagisGorunumu = ortam.Bagis.GetDonation(FirinId, bagis.Id).Value;
        var asevGorunumu = ortam.Talep.GetNeedRequest(AsevId, asev.Id).Value;

        Assert.Equal(10m, bagisGorunumu.Items[0].AvailableQuantity);
        Assert.Equal(20m, bagisGorunumu.Items[0].Quantities.DeliveryFailed);
        Assert.Equal(DonationDisplayStatus.Open, bagisGorunumu.DisplayStatus);
        Assert.Equal((20m, 20m), (asevGorunumu.UnmetQuantity, asevGorunumu.OpenCapacity));
        Assert.Equal(NeedRequestStatus.Open, asevGorunumu.Status);
    }

    [Fact]
    public void DenetimIzi_OlusturmaIslemleriHerBiriIcinTekOlay_OkumalarOlayYazmaz()
    {
        var ortam = new Ortam();

        var bagis = ortam.Bagis.CreateDonation(FirinId, [Ekmek(30m), Ekmek(5m)]).Value;
        var asev = ortam.Talep.CreateNeedRequest(AsevId, Talep(20m, Priority.High)).Value;
        var ogrenci = ortam.Talep.CreateNeedRequest(OgrenciMerkeziId, Talep(15m, Priority.Medium)).Value;
        ortam.Bagis.ListDonations(YoneticiId);
        ortam.Bagis.GetDonation(FirinId, bagis.Id);
        ortam.Talep.ListNeedRequests(YoneticiId);
        ortam.Talep.GetNeedRequest(AsevId, asev.Id);

        var olaylar = ortam.Duzen.Olaylar();
        Assert.Equal(
            [
                (AuditEntityTypes.Donation, bagis.Id, FirinId),
                (AuditEntityTypes.NeedRequest, asev.Id, AsevId),
                (AuditEntityTypes.NeedRequest, ogrenci.Id, OgrenciMerkeziId)
            ],
            olaylar.Select(o => (o.EntityType, o.EntityId, o.ActorId)));
        Assert.All(olaylar, o => Assert.Equal(AuditActions.Create, o.Action));
        Assert.Equal([1, 2, 3], olaylar.Select(o => o.Id));
        Assert.Equal(3, ortam.Duzen.Commits);
        Assert.Equal(7, ortam.Duzen.Fabrika.Acilanlar.Count);
        Assert.Equal(
            [UnitOfWorkMode.Write, UnitOfWorkMode.Write, UnitOfWorkMode.Write, UnitOfWorkMode.Read, UnitOfWorkMode.Read, UnitOfWorkMode.Read, UnitOfWorkMode.Read],
            ortam.Duzen.Fabrika.Acilanlar.Select(a => a.Mod));
    }

    [Fact]
    public void RolSiniri_BagisVeTalepIslemleriBirbirininIzinleriniKullanamaz()
    {
        var ortam = new Ortam();
        ortam.Bagis.CreateDonation(FirinId, [Ekmek(30m)]);
        ortam.Talep.CreateNeedRequest(AsevId, Talep(20m, Priority.High));

        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Bagis.CreateDonation(AsevId, [Ekmek(30m)]).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Bagis.CreateDonation(YoneticiId, [Ekmek(30m)]).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Talep.CreateNeedRequest(FirinId, Talep(20m, Priority.High)).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Talep.CreateNeedRequest(YoneticiId, Talep(20m, Priority.High)).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Bagis.ListDonations(AsevId).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, ortam.Talep.ListNeedRequests(FirinId).Error!.Code);
        Assert.Single(ortam.Duzen.Anlik().Donations);
        Assert.Single(ortam.Duzen.Anlik().NeedRequests);
        Assert.Equal(2, ortam.Duzen.Olaylar().Count);
    }

    [Fact]
    public void BasarisizIslem_DigerServisinKayitlariniVeKimliklerini_Etkilemez()
    {
        var ortam = new Ortam();
        var bagis = ortam.Bagis.CreateDonation(FirinId, [Ekmek(30m)]).Value;
        ortam.Duzen.HataNoktasi = ("NeedRequests.Add", new IOException("disk hatası"));

        Assert.Throws<IOException>(() => ortam.Talep.CreateNeedRequest(AsevId, Talep(20m, Priority.High)));
        ortam.Duzen.HataNoktasi = null;
        var talep = ortam.Talep.CreateNeedRequest(AsevId, Talep(20m, Priority.High)).Value;

        Assert.Equal(1, talep.Id);
        Assert.Single(ortam.Duzen.Anlik().Donations);
        Assert.Equal(bagis.Id, ortam.Duzen.Anlik().Donations.Single().Key);
        Assert.Equal(2, ortam.Duzen.Olaylar().Count);
    }

    // ---------- Yardımcılar ----------

    private static DonationItemInput Ekmek(decimal miktar) => new(
        FoodCategory.BakeryGoods,
        "Ekmek",
        miktar,
        Unit.Adet,
        Simdi.AddDays(2),
        Simdi.AddDays(1),
        StorageCondition.Ambient,
        true,
        null);

    private static NeedRequestInput Talep(decimal miktar, Priority oncelik) => new(
        FoodCategory.BakeryGoods,
        "Ekmek",
        miktar,
        Unit.Adet,
        oncelik,
        Simdi.AddDays(3),
        StorageCondition.Ambient);

    private sealed class Ortam
    {
        public Ortam()
        {
            Duzen = new ServiceHarness(
                TestData.NewDonor(FirinId),
                TestData.NewRecipient(AsevId),
                TestData.NewRecipient(OgrenciMerkeziId),
                TestData.NewAdmin(YoneticiId));
            Bagis = new DonationService(Duzen.Fabrika, Duzen.Saat);
            Talep = new NeedRequestService(Duzen.Fabrika, Duzen.Saat);
        }

        public ServiceHarness Duzen { get; }

        public DonationService Bagis { get; }

        public NeedRequestService Talep { get; }

        /// <summary>Aynı depoya bağlı yeni servis örnekleri: uygulamanın kapatılıp açılmasının bellek içi karşılığıdır.</summary>
        public DonationService YenidenAcilanBagis() => new(Duzen.IcFabrika, Duzen.Saat);

        public NeedRequestService YenidenAcilanTalep() => new(Duzen.IcFabrika, Duzen.Saat);
    }
}
