using FoodCycle.DataAccess.Abstractions;

namespace FoodCycle.Tests.Support.InMemory;

/// <summary>
/// Sahte depo için <see cref="IUnitOfWork"/> (DD-41). Altı depo da bu iş biriminin tek çalışma kopyasını paylaşır.
/// <list type="bullet">
/// <item><description><c>Commit</c> çalışma kopyasını tek referans değişimiyle yayımlar; hata referans değişiminden önce olur,
/// yayımlanmış durum değişmez.</description></item>
/// <item><description>Başarısız <c>Commit</c>'ten sonra iş birimi atılmış sayılır ve kilit her durumda bırakılır.</description></item>
/// <item><description><c>Dispose</c> commit edilmemiş değişiklikleri atar ve kilidi bırakır (idempotent).</description></item>
/// </list>
/// </summary>
internal sealed class InMemoryUnitOfWork : IUnitOfWork
{
    private enum DurumKodu
    {
        Aktif,
        Yayimlandi,
        Basarisiz,
        Atildi
    }

    private readonly InMemoryStore _store;
    private StoreState? _working;
    private bool _lockHeld;
    private DurumKodu _durum = DurumKodu.Aktif;

    public InMemoryUnitOfWork(InMemoryStore store, UnitOfWorkMode mode, StoreState working, bool lockHeld)
    {
        _store = store;
        Mode = mode;
        _working = working;
        _lockHeld = lockHeld;

        Users = new InMemoryUserRepository(this);
        Donations = new InMemoryDonationRepository(this);
        NeedRequests = new InMemoryNeedRequestRepository(this);
        Allocations = new InMemoryAllocationRepository(this);
        Deliveries = new InMemoryDeliveryRepository(this);
        AuditEvents = new InMemoryAuditEventRepository(this);
    }

    public UnitOfWorkMode Mode { get; }

    public IUserRepository Users { get; }

    public IDonationRepository Donations { get; }

    public INeedRequestRepository NeedRequests { get; }

    public IAllocationRepository Allocations { get; }

    public IDeliveryRepository Deliveries { get; }

    public IAuditEventRepository AuditEvents { get; }

    /// <summary>Okuma için çalışma kopyasını verir; iş birimi tamamlanmış veya atılmışsa hata verir.</summary>
    internal StoreState RequireUsable()
    {
        return _durum switch
        {
            DurumKodu.Atildi => throw new ObjectDisposedException(nameof(InMemoryUnitOfWork), "İş birimi atılmış."),
            DurumKodu.Yayimlandi or DurumKodu.Basarisiz => throw new InvalidOperationException("İş birimi tamamlanmış; yeniden kullanılamaz."),
            _ => _working!
        };
    }

    /// <summary>Yazma için çalışma kopyasını verir; okuma modunda hata verir. Yazmadan önce hata enjeksiyon kancasını çağırır.</summary>
    internal StoreState RequireWritable(string operation)
    {
        var state = RequireUsable();

        if (Mode != UnitOfWorkMode.Write)
        {
            throw new InvalidOperationException("Okuma modundaki iş biriminde yazma yapılamaz.");
        }

        _store.FireBeforeWrite(operation);
        return state;
    }

    public void Commit()
    {
        if (_durum == DurumKodu.Atildi)
        {
            throw new ObjectDisposedException(nameof(InMemoryUnitOfWork), "İş birimi atılmış.");
        }

        if (_durum != DurumKodu.Aktif)
        {
            throw new InvalidOperationException("İş birimi zaten tamamlanmış; ikinci kez commit edilemez.");
        }

        if (Mode != UnitOfWorkMode.Write)
        {
            throw new InvalidOperationException("Okuma modundaki iş birimi commit edilemez.");
        }

        var working = _working!;
        _durum = DurumKodu.Basarisiz; // Yayım başarıyla bitmedikçe iş birimi başarısız sayılır.

        try
        {
            _store.FireBeforeWrite("Commit");
            _store.Publish(working);
            _durum = DurumKodu.Yayimlandi;
        }
        finally
        {
            _working = null; // Yayımlanan durum bundan sonra bu iş birimi tarafından değiştirilemez.
            ReleaseLock();
        }
    }

    public void Dispose()
    {
        if (_durum == DurumKodu.Atildi)
        {
            return;
        }

        _durum = DurumKodu.Atildi;
        _working = null;
        ReleaseLock();
    }

    private void ReleaseLock()
    {
        if (_lockHeld)
        {
            _lockHeld = false;
            _store.WriteLock.Release();
        }
    }
}
