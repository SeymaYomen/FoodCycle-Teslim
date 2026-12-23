using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support.InMemory;

namespace FoodCycle.Tests.Support;

/// <summary>
/// Business servis testlerinin ortak düzeni: sahte depo, açılan iş birimlerini kaydeden fabrika, sahte saat, depo yazımlarının
/// sırası ve hata enjeksiyonu. Hazırlık verisi (<c>Seed*</c>) ayrı bir iş biriminde yazılır ve sayaçları sıfırlar; böylece
/// testin ölçtüğü yazım, commit ve iş birimi sayıları yalnızca sınanan servise aittir.
/// </summary>
internal sealed class ServiceHarness
{
    /// <summary>Saatin başlangıcı; <c>TestData</c> kalemlerinin tarihlerinden önce, kalemler henüz açıktır.</summary>
    public static readonly DateTime Simdi = TestData.T0.AddHours(5);

    private int _commitBaslangici;

    public ServiceHarness(params User[] kullanicilar)
    {
        Depo.SeedUsers(kullanicilar);
        Depo.BeforeWrite = yazim =>
        {
            Yazimlar.Add(yazim);
            if (HataNoktasi is { } hata && hata.Yazim == yazim)
            {
                throw hata.Istisna;
            }
        };
        IcFabrika = new InMemoryUnitOfWorkFactory(Depo);
        Fabrika = new KayitliFabrika(IcFabrika);
    }

    public InMemoryStore Depo { get; } = new();

    /// <summary>Kaydetmeyen, hazırlık ve doğrulama için kullanılan sahte fabrika.</summary>
    public InMemoryUnitOfWorkFactory IcFabrika { get; }

    /// <summary>Servise verilen fabrika: açılan iş birimlerini kaydeder.</summary>
    public KayitliFabrika Fabrika { get; }

    public FakeTimeProvider Saat { get; } = new(new DateTimeOffset(Simdi));

    /// <summary>Sahte depoya yapılan yazım işlemlerinin sırası (<c>"Donations.Add"</c>, <c>"Commit"</c> gibi).</summary>
    public List<string> Yazimlar { get; } = [];

    /// <summary>Verilen yazım işleminden hemen önce fırlatılacak istisna (hata enjeksiyonu).</summary>
    public (string Yazim, Exception Istisna)? HataNoktasi { get; set; }

    /// <summary>Hazırlıktan sonra yayımlanan commit sayısı.</summary>
    public int Commits => Depo.CommitCount - _commitBaslangici;

    public StoreState Anlik() => Depo.Snapshot();

    public List<AuditEventRecord> Olaylar() => Anlik().AuditEvents.Values.OrderBy(k => k.Id).ToList();

    public Donation SeedDonation(int donorId, int itemCount)
    {
        Donation kaydedilen = null!;
        Hazirla(uow => kaydedilen = uow.Donations.Add(TestData.NewDonation(donorId, itemCount)));
        return kaydedilen;
    }

    public NeedRequest SeedNeed(int recipientId = 2, decimal quantity = 20m, bool closed = false)
    {
        NeedRequest kaydedilen = null!;
        Hazirla(uow => kaydedilen = uow.NeedRequests.Add(TestData.NewNeed(0, closed, recipientId, quantity)));
        return kaydedilen;
    }

    /// <summary>Verilen talep taslağını (kimliksiz) kaydeder; testin talep alanlarını belirlemesi için.</summary>
    public NeedRequest SeedNeed(NeedRequest taslak)
    {
        NeedRequest kaydedilen = null!;
        Hazirla(uow => kaydedilen = uow.NeedRequests.Add(taslak));
        return kaydedilen;
    }

    public void SeedAllocation(
        AllocationStatus durum,
        int donationItemId,
        int needRequestId,
        decimal quantity,
        DateTime? reservedUntilUtc = null) =>
        Hazirla(uow => uow.Allocations.Add(TestData.NewAllocationIn(durum, 0, donationItemId, needRequestId, quantity, reservedUntilUtc)));

    /// <summary>Verilen kalemlerle bir bağış hazırlar (kalem tarihlerini ve miktarlarını testin belirlemesi için).</summary>
    public Donation SeedDonation(int donorId, params DonationItem[] kalemler)
    {
        Donation kaydedilen = null!;
        Hazirla(uow =>
        {
            var bagis = new Donation(donorId, TestData.T0);
            foreach (var kalem in kalemler)
            {
                bagis.AddItem(kalem);
            }

            kaydedilen = uow.Donations.Add(bagis);
        });
        return kaydedilen;
    }

    /// <summary>Verilen tahsis için, belirtilen aşamada bir teslimat hazırlar (0 yeni, 1 gönüllü atandı, 2 teslim alındı ...).</summary>
    public void SeedDelivery(int allocationId, int stage, int volunteerId = 4) =>
        Hazirla(uow => uow.Deliveries.Add(TestData.NewDeliveryAtStage(stage, 0, allocationId, volunteerId)));

    /// <summary>Hazır bir teslimat kaydını (testin zamanlarını belirlemesi için) kaydeder.</summary>
    public void SeedDelivery(Delivery teslimat) =>
        Hazirla(uow => uow.Deliveries.Add(teslimat));

    public void Hazirla(Action<IUnitOfWork> hazirlik)
    {
        using (var uow = IcFabrika.Begin(UnitOfWorkMode.Write))
        {
            hazirlik(uow);
            uow.Commit();
        }

        SayaclariSifirla();
    }

    public void SayaclariSifirla()
    {
        Yazimlar.Clear();
        Fabrika.Acilanlar.Clear();
        _commitBaslangici = Depo.CommitCount;
    }

    /// <summary>Açılan iş birimlerini ve modlarını kaydeder; istenirse <c>Begin</c> sırasında hata fırlatır.</summary>
    internal sealed class KayitliFabrika(IUnitOfWorkFactory ic) : IUnitOfWorkFactory
    {
        public List<(UnitOfWorkMode Mod, IUnitOfWork IsBirimi)> Acilanlar { get; } = [];

        public Exception? BeginHatasi { get; set; }

        public IUnitOfWork Begin(UnitOfWorkMode mode)
        {
            if (BeginHatasi is not null)
            {
                throw BeginHatasi;
            }

            var isBirimi = ic.Begin(mode);
            Acilanlar.Add((mode, isBirimi));
            return isBirimi;
        }
    }

    /// <summary>İş biriminin atıldığını sınar: atılmış iş biriminde depo kullanımı <c>ObjectDisposedException</c> verir.</summary>
    public static void IsBirimiKapali(IUnitOfWork isBirimi) =>
        Assert.Throws<ObjectDisposedException>(() => isBirimi.Users.GetById(1));
}
