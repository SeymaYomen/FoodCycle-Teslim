namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Bir <see cref="IUnitOfWork"/>'ün çalışma modu (DD-41).
/// </summary>
public enum UnitOfWorkMode
{
    /// <summary>Yalnızca okuma: listeleme, görüntüleme ve raporlar (NFR-12). Yazma ve <see cref="IUnitOfWork.Commit"/> reddedilir.</summary>
    Read,

    /// <summary>
    /// Okuma ve yazma. Yazma kilidi, hiçbir veri okunmadan önce alınır (DD-26); durumu değiştiren her işlem bu modu kullanır.
    /// </summary>
    Write
}
