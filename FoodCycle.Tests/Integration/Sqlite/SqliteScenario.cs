using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Integration.Sqlite;

/// <summary>
/// SQLite entegrasyon senaryolarının ortak verisi: AT-01 kurumları (Fırın 1, Aşevi 2, Öğrenci Merkezi 6), gönüllü 3, iki Admin (4, 5) ve gerekirse
/// 30 adet ekmek ile Aşevi (20) ve Öğrenci Merkezi (15) talepleri.
/// </summary>
internal static class SqliteScenario
{
    public const int FirinId = 1;
    public const int AsevId = 2;
    public const int GonulluId = 3;
    public const int YoneticiId = 4;
    public const int IkinciYoneticiId = 5;
    public const int OgrenciMerkeziId = 6;

    /// <summary>Senaryo saati; kalem ve talep tarihleri bundan sonradır.</summary>
    public static readonly DateTime Simdi = TestData.T0.AddHours(5);

    public static User[] Kullanicilar() =>
    [
        new Donor(FirinId, "Fırın Yetkilisi", "firin@example.com", "hash-donor", "Güneş Fırını", "Çarşı", new Location(0, 0)),
        new Recipient(AsevId, "Aşevi Yetkilisi", "asev@example.com", "hash-alici", "Umut Aşevi", "Merkez", new Location(3, 4)),
        new Volunteer(GonulluId, "Gönüllü", "gonullu@example.com", "hash-gonullu"),
        new Admin(YoneticiId, "Yönetici", "yonetici@example.com", "hash-admin"),
        new Admin(IkinciYoneticiId, "İkinci Yönetici", "yonetici2@example.com", "hash-admin"),
        new Recipient(OgrenciMerkeziId, "Öğrenci Merkezi", "ogrenci@example.com", "hash-alici", "Öğrenci Merkezi", "Kampüs", new Location(6, 8))
    ];

    public static void KullanicilariEkle(SqliteDataStore store) => store.SeedUsersIfMissing(Kullanicilar());

    /// <summary>30 adet ekmek (kalem 1), Aşevi 20 yüksek öncelik (talep 1) ve Öğrenci Merkezi 15 orta öncelik (talep 2).</summary>
    public static void At01Verisi(IUnitOfWorkFactory factory)
    {
        using var uow = factory.Begin(UnitOfWorkMode.Write);
        var bagis = new Donation(FirinId, TestData.T0);
        bagis.AddItem(Ekmek(30m));
        uow.Donations.Add(bagis);
        uow.NeedRequests.Add(Talep(AsevId, 20m, Priority.High, TestData.T0.AddHours(1)));
        uow.NeedRequests.Add(Talep(OgrenciMerkeziId, 15m, Priority.Medium, TestData.T0.AddHours(2)));
        uow.Commit();
    }

    /// <summary>Verilen durumda, verilen rezervasyon sonuyla bir tahsis ve durumuna uygun teslimat kaydı (gönüllü 3) ekler; tahsis kimliğini döndürür.</summary>
    public static int Tahsis(IUnitOfWorkFactory factory, AllocationStatus durum, decimal miktar, DateTime reservedUntil, int talepId = 1)
    {
        using var uow = factory.Begin(UnitOfWorkMode.Write);
        var tahsis = uow.Allocations.Add(new Allocation(1, talepId, miktar, TestData.T0, reservedUntil));
        Assert.True(durum == AllocationStatus.Proposed || uow.Allocations.TryUpdate(TestData.NewAllocationIn(durum, tahsis.Id, 1, talepId, miktar, reservedUntil), AllocationStatus.Proposed));

        var asama = durum switch
        {
            AllocationStatus.Accepted => 0,
            AllocationStatus.Assigned => 1,
            AllocationStatus.PickedUp => 2,
            AllocationStatus.AwaitingConfirmation => 3,
            _ => -1
        };
        if (asama >= 0)
        {
            uow.Deliveries.Add(TestData.NewDeliveryAtStage(asama, 0, tahsis.Id, GonulluId));
        }

        uow.Commit();
        return tahsis.Id;
    }

    public static DonationItem Ekmek(decimal miktar) => new()
    {
        Category = FoodCategory.BakeryGoods,
        ProductName = "Ekmek",
        TotalQuantity = miktar,
        Unit = Unit.Adet,
        ExpiryAt = TestData.T0.AddDays(31),
        DeliveryDeadline = TestData.T0.AddDays(30),
        StorageCondition = StorageCondition.Ambient,
        IsShelfStable = true
    };

    public static NeedRequest Talep(int aliciId, decimal miktar, Priority oncelik, DateTime olusturulma) => new(aliciId, olusturulma)
    {
        Category = FoodCategory.BakeryGoods,
        ProductName = "Ekmek",
        RequestedQuantity = miktar,
        Unit = Unit.Adet,
        Priority = oncelik,
        RequiredBy = TestData.T0.AddDays(20),
        AcceptedStorageCondition = StorageCondition.Ambient
    };

    public static FakeTimeProvider Saat(DateTime an) => new(new DateTimeOffset(an));

    /// <summary>İki işi aynı anda başlatır (engel ile) ve ikisinin de bitmesini bekler; istisnalar yeniden fırlatılır.</summary>
    public static (T1, T2) AyniAnda<T1, T2>(Func<T1> birinci, Func<T2> ikinci)
    {
        using var engel = new Barrier(2);
        var a = Task.Run(() =>
        {
            engel.SignalAndWait(TimeSpan.FromSeconds(10));
            return birinci();
        });
        var b = Task.Run(() =>
        {
            engel.SignalAndWait(TimeSpan.FromSeconds(10));
            return ikinci();
        });

        Task.WaitAll([a, b], TimeSpan.FromSeconds(60));
        return (a.GetAwaiter().GetResult(), b.GetAwaiter().GetResult());
    }
}
