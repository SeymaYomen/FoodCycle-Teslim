using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Users;

namespace FoodCycle.Tests.Support.InMemory;

/// <summary>Sahte deponun kayıt durumu: kayıt sözlükleri ve kimlik sayaçları. Yayımlandıktan sonra hiçbir zaman değiştirilmez.</summary>
internal sealed class StoreState
{
    public Dictionary<int, UserRecord> Users { get; init; } = [];

    public Dictionary<int, DonationRecord> Donations { get; init; } = [];

    public Dictionary<int, NeedRequestRecord> NeedRequests { get; init; } = [];

    public Dictionary<int, AllocationRecord> Allocations { get; init; } = [];

    public Dictionary<int, DeliveryRecord> Deliveries { get; init; } = [];

    public Dictionary<int, AuditEventRecord> AuditEvents { get; init; } = [];

    public int NextDonationId { get; set; } = 1;

    public int NextDonationItemId { get; set; } = 1;

    public int NextNeedRequestId { get; set; } = 1;

    public int NextAllocationId { get; set; } = 1;

    public int NextDeliveryId { get; set; } = 1;

    public int NextAuditEventId { get; set; } = 1;

    /// <summary>Kayıtlar değişmez olduğundan sözlüklerin kopyalanması yeterli bir klondur.</summary>
    public StoreState Clone() => new()
    {
        Users = new Dictionary<int, UserRecord>(Users),
        Donations = new Dictionary<int, DonationRecord>(Donations),
        NeedRequests = new Dictionary<int, NeedRequestRecord>(NeedRequests),
        Allocations = new Dictionary<int, AllocationRecord>(Allocations),
        Deliveries = new Dictionary<int, DeliveryRecord>(Deliveries),
        AuditEvents = new Dictionary<int, AuditEventRecord>(AuditEvents),
        NextDonationId = NextDonationId,
        NextDonationItemId = NextDonationItemId,
        NextNeedRequestId = NextNeedRequestId,
        NextAllocationId = NextAllocationId,
        NextDeliveryId = NextDeliveryId,
        NextAuditEventId = NextAuditEventId
    };
}

/// <summary>
/// Bellek içi sahte veri deposu (DD-41): yayımlanmış ("committed") durumu, tek yazma kilidini ve hata enjeksiyon kancasını tutar.
/// Yayımlanmış durum nesnesi asla değiştirilmez; her iş birimi kendi çalışma kopyasında çalışır ve
/// <see cref="Publish"/> ile bu kopyayı tek bir referans değişimiyle yayımlar. Gerçek SQLite transaction, kilit ve
/// eşzamanlılık güvenliğini <b>kanıtlamaz</b>; yalnızca Business mantığının sözleşmeye uygun kullanımını sınamak içindir.
/// </summary>
internal sealed class InMemoryStore
{
    private readonly object _gate = new();
    private StoreState _committed = new();

    public InMemoryStore(TimeSpan? lockTimeout = null)
    {
        LockTimeout = lockTimeout ?? TimeSpan.FromMilliseconds(100);
    }

    /// <summary>Tek yazma kilidi; bir <c>Write</c> iş birimi commit veya dispose edilene kadar tutar.</summary>
    public SemaphoreSlim WriteLock { get; } = new(1, 1);

    /// <summary>Yazma kilidi için en uzun bekleme; aşılırsa <c>StoreBusyException</c> fırlatılır.</summary>
    public TimeSpan LockTimeout { get; set; }

    /// <summary>
    /// Her yazma işleminden (ör. <c>"Allocations.Add"</c>) ve <c>"Commit"</c>'ten hemen önce çağrılır; hata enjeksiyonu için
    /// istisna fırlatabilir.
    /// </summary>
    public Action<string>? BeforeWrite { get; set; }

    /// <summary>Başarıyla yayımlanan commit sayısı.</summary>
    public int CommitCount { get; private set; }

    /// <summary>Yayımlanmış durumun bağımsız bir kopyasını verir (okuma iş birimlerinin anlık görüntüsü).</summary>
    public StoreState Snapshot()
    {
        lock (_gate)
        {
            return _committed.Clone();
        }
    }

    /// <summary>Çalışma kopyasını tek bir referans değişimiyle yayımlar.</summary>
    public void Publish(StoreState state)
    {
        lock (_gate)
        {
            _committed = state;
            CommitCount++;
        }
    }

    /// <summary>Testler için kullanıcıları doğrudan yayımlanmış duruma ekler (<c>IUserRepository</c>'de <c>Add</c> yoktur).</summary>
    /// <exception cref="ArgumentException">Aynı kimlikli kullanıcı zaten varsa.</exception>
    public void SeedUsers(params User[] users)
    {
        ArgumentNullException.ThrowIfNull(users);

        lock (_gate)
        {
            var kopya = _committed.Clone();
            foreach (var kullanici in users)
            {
                var kayit = EntityRebuilder.ToRecord(kullanici);
                if (!kopya.Users.TryAdd(kayit.Id, kayit))
                {
                    throw new ArgumentException($"{kayit.Id} kimlikli kullanıcı zaten var.", nameof(users));
                }
            }

            _committed = kopya;
        }
    }

    internal void FireBeforeWrite(string operation) => BeforeWrite?.Invoke(operation);
}
