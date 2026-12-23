namespace FoodCycle.DataAccess.Sqlite;

/// <summary>SQLite veri tabanı ayarları. Dosya yolu kaynak koda gömülmez; çağıran verir (<see cref="SqliteDatabaseLocation"/>).</summary>
/// <param name="DatabasePath">Veri tabanı dosyasının tam (mutlak) yolu. <c>:memory:</c> ve göreli yollar kabul edilmez.</param>
/// <param name="Kind">Beklenen veri tabanı türü; mevcut dosyanın türüyle aynı olmalıdır.</param>
/// <param name="BusyTimeout">Yazma kilidi için bekleme süresi; boşsa 5 saniye. Sıfırdan büyük, en çok 5 dakika olmalıdır ve saniyeye yukarı
/// yuvarlanır (en az 1 saniye). Aşılırsa <c>StoreBusyException</c> fırlatılır.</param>
public sealed record SqliteDatabaseOptions(string DatabasePath, SqliteDatabaseKind Kind, TimeSpan? BusyTimeout = null)
{
    /// <summary>Varsayılan kilit bekleme süresi.</summary>
    public static readonly TimeSpan DefaultBusyTimeout = TimeSpan.FromSeconds(5);
}
