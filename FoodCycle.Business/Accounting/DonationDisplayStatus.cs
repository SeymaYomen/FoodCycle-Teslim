namespace FoodCycle.Business.Accounting;

/// <summary>
/// Bağışın hesaplanan görünüm durumu (DD-23, BR-14). Saklanmaz ve doğrudan değiştirilemez; her gösterimde kalemlerden ve
/// tahsislerden hesaplanır. <c>AllocationStatus.Expired</c> ve <c>NeedRequestStatus.Open</c> ile ad çakışmaması için ayrı bir tiptir.
/// </summary>
public enum DonationDisplayStatus
{
    /// <summary>En az bir kalem açık (kalan &gt; 0, süresi dolmamış), hiçbir kalemde onaylı teslim yok.</summary>
    Open,

    /// <summary>En az bir kalemde aktif rezervasyon var (teklif, kabul, atama, alım veya onay bekleyen teslim).</summary>
    InProgress,

    /// <summary>En az bir kalem açık ve en az bir kalemde onaylı teslim var.</summary>
    PartiallyDelivered,

    /// <summary>Bütün kalemler tamamen teslim edilmiş ve onaylanmış.</summary>
    Completed,

    /// <summary>Açık kalem ve aktif tahsis kalmamış; tamamlanmamış.</summary>
    Closed
}
