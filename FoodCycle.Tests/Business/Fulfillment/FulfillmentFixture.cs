using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Fulfillment;

/// <summary>
/// Tahsis ve teslimat servis testlerinin ortak düzeni: bir bağışçı (1), iki alıcı (2, 6), iki gönüllü (3, 10), Admin (4), pasif kullanıcılar,
/// 30 adetlik tek ekmek kalemi (kalem 1) ve 20 adetlik Aşevi talebi (talep 1). Tahsisler, durumlarına uygun teslimat kaydıyla hazırlanır.
/// </summary>
internal sealed class FulfillmentFixture
{
    public const int FirinId = 1;
    public const int AsevId = 2;
    public const int GonulluId = 3;
    public const int YoneticiId = 4;
    public const int OgrenciMerkeziId = 6;
    public const int PasifYoneticiId = 9;
    public const int DigerGonulluId = 10;
    public const int PasifGonulluId = 11;
    public const int PasifAliciId = 12;

    public static readonly DateTime Simdi = ServiceHarness.Simdi;

    /// <summary>TestData tahsislerinin <c>ReservedUntil</c> değeri (T0 + 24 saat); Simdi'den sonradır.</summary>
    public static readonly DateTime Vade = TestData.T0.AddHours(24);

    public FulfillmentFixture(User? ekKullanici = null)
    {
        var kullanicilar = new List<User>
        {
            TestData.NewDonor(FirinId),
            TestData.NewRecipient(AsevId),
            TestData.NewVolunteer(GonulluId),
            TestData.NewAdmin(YoneticiId),
            TestData.NewRecipient(OgrenciMerkeziId),
            TestData.NewAdmin(PasifYoneticiId, isActive: false),
            TestData.NewVolunteer(DigerGonulluId),
            TestData.NewVolunteer(PasifGonulluId, isActive: false),
            TestData.NewRecipient(PasifAliciId, isActive: false)
        };
        if (ekKullanici is not null)
        {
            kullanicilar.Add(ekKullanici);
        }

        Duzen = new ServiceHarness([.. kullanicilar]);
        Duzen.SeedDonation(FirinId, Kalem(30m));
        Duzen.SeedNeed(AsevId, 20m);
        Kur(Duzen.Fabrika);
    }

    public ServiceHarness Duzen { get; }

    public ExpirationService Sure { get; private set; } = null!;

    public AllocationService Tahsis { get; private set; } = null!;

    public DeliveryService Teslimat { get; private set; } = null!;

    public DonationService Bagis => new(Duzen.Fabrika, Duzen.Saat);

    public NeedRequestService Talep => new(Duzen.Fabrika, Duzen.Saat);

    /// <summary>Servisleri verilen (örneğin araya giren işlemli) fabrikayla yeniden kurar.</summary>
    public void Kur(IUnitOfWorkFactory fabrika)
    {
        Sure = new ExpirationService(fabrika);
        Tahsis = new AllocationService(fabrika, Duzen.Saat, Sure);
        Teslimat = new DeliveryService(fabrika, Duzen.Saat, Sure);
    }

    /// <summary>
    /// Verilen durumda bir tahsis ve durumuna uygun teslimat kaydı hazırlar; tahsis kimliğini döndürür. Teslimat aşaması: Accepted 0 (gönüllüsüz),
    /// Assigned 1, PickedUp ve DeliveryFailed 2, AwaitingConfirmation 3, Delivered 4; diğer durumlar için teslimat yoktur.
    /// </summary>
    public int Tahsisle(
        AllocationStatus durum,
        decimal miktar = 20m,
        DateTime? reservedUntilUtc = null,
        int talepId = 1,
        int gonulluId = GonulluId,
        bool teslimatsiz = false)
    {
        Duzen.SeedAllocation(durum, 1, talepId, miktar, reservedUntilUtc);
        var id = Duzen.Anlik().Allocations.Count;

        var asama = durum switch
        {
            AllocationStatus.Accepted => 0,
            AllocationStatus.Assigned => 1,
            AllocationStatus.PickedUp or AllocationStatus.DeliveryFailed => 2,
            AllocationStatus.AwaitingConfirmation => 3,
            AllocationStatus.Delivered => 4,
            _ => -1
        };

        if (asama >= 0 && !teslimatsiz)
        {
            Duzen.SeedDelivery(id, asama, gonulluId);
        }

        return id;
    }

    /// <summary>Verilen zamanlarla bir teslimat hazırlar; zamanlar atama, teslim alma, bırakma ve onay sırasıyla verilir (null: kayıt yok).</summary>
    public void TeslimatKaydi(int tahsisId, int gonulluId, DateTime? atama, DateTime? teslimAlma = null, DateTime? birakma = null, DateTime? onay = null)
    {
        var teslimat = new Delivery(tahsisId);
        if (atama is { } a)
        {
            teslimat.AssignVolunteer(gonulluId, a);
        }

        if (teslimAlma is { } t)
        {
            teslimat.RecordPickUp(t);
        }

        if (birakma is { } b)
        {
            teslimat.RecordDropOff(b);
        }

        if (onay is { } o)
        {
            teslimat.RecordConfirmation(o);
        }

        Duzen.SeedDelivery(teslimat);
    }

    public static DonationItem Kalem(decimal miktar, DateTime? sonKullanma = null, DateTime? teslim = null) => new()
    {
        Category = FoodCategory.BakeryGoods,
        ProductName = "Ekmek",
        TotalQuantity = miktar,
        Unit = Unit.Adet,
        ExpiryAt = sonKullanma ?? TestData.T0.AddDays(31),
        DeliveryDeadline = teslim ?? TestData.T0.AddDays(30),
        StorageCondition = StorageCondition.Ambient,
        IsShelfStable = true
    };

    public AllocationStatus Durum(int tahsisId) => Duzen.Anlik().Allocations[tahsisId].Status;

    public int Teslimatlar => Duzen.Anlik().Deliveries.Count;

    public static IEnumerable<AllocationStatus> Disinda(params AllocationStatus[] izinli) =>
        Enum.GetValues<AllocationStatus>().Where(d => !izinli.Contains(d));
}

/// <summary>
/// Belirtilen tahsis için durum koşullu güncellemeyi, hiçbir şey yazmadan <c>false</c> döndürerek reddeder: eş zamanlı bir işlemin tahsisi
/// önceden ilerlettiği durumu taklit eder (<c>IAllocationRepository.TryUpdate</c> sözleşmesi).
/// </summary>
internal sealed class LostUpdateFactory(IUnitOfWorkFactory ic, int allocationId) : IUnitOfWorkFactory
{
    public IUnitOfWork Begin(UnitOfWorkMode mode) => new LostUpdateUnitOfWork(ic.Begin(mode), allocationId);

    private sealed class LostUpdateUnitOfWork(IUnitOfWork ic, int allocationId) : IUnitOfWork
    {
        public UnitOfWorkMode Mode => ic.Mode;

        public IUserRepository Users => ic.Users;

        public IDonationRepository Donations => ic.Donations;

        public INeedRequestRepository NeedRequests => ic.NeedRequests;

        public IAllocationRepository Allocations => new LostUpdateRepository(ic.Allocations, allocationId);

        public IDeliveryRepository Deliveries => ic.Deliveries;

        public IAuditEventRepository AuditEvents => ic.AuditEvents;

        public void Commit() => ic.Commit();

        public void Dispose() => ic.Dispose();
    }

    private sealed class LostUpdateRepository(IAllocationRepository ic, int allocationId) : IAllocationRepository
    {
        public Allocation Add(Allocation allocation) => ic.Add(allocation);

        public Allocation? GetById(int id) => ic.GetById(id);

        public IReadOnlyList<Allocation> GetByDonationItem(int donationItemId) => ic.GetByDonationItem(donationItemId);

        public IReadOnlyList<Allocation> GetByNeedRequest(int needRequestId) => ic.GetByNeedRequest(needRequestId);

        public IReadOnlyList<Allocation> GetByStatuses(IReadOnlyCollection<AllocationStatus> statuses) => ic.GetByStatuses(statuses);

        public IReadOnlyList<Allocation> GetAll() => ic.GetAll();

        public bool TryUpdate(Allocation allocation, AllocationStatus expectedStatus) =>
            allocation.Id != allocationId && ic.TryUpdate(allocation, expectedStatus);
    }
}

/// <summary>
/// Servislerin açtığı <i>n</i>. iş biriminden hemen önce bir eylem çalıştırır; böylece iki iş birimi arasına giren başka bir işlem taklit edilir
/// (açılış sırası: 1 yetki okuması, 2 süre aşımı, 3 asıl iş birimi; süre aşımı gerektirmeyen işlemlerde 1 asıl iş birimidir).
/// </summary>
internal sealed class BeforeOpenFactory(IUnitOfWorkFactory ic, int openIndex, Action action) : IUnitOfWorkFactory
{
    private int _opened;

    public IUnitOfWork Begin(UnitOfWorkMode mode)
    {
        if (++_opened == openIndex)
        {
            action();
        }

        return ic.Begin(mode);
    }
}
