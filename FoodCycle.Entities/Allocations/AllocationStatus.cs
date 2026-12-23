namespace FoodCycle.Entities.Allocations;

/// <summary>
/// Tahsisin durumu (baseline §6.1, <c>allocation-state.puml</c>). <see cref="Proposed"/> ile
/// <see cref="AwaitingConfirmation"/> arası aktif rezervasyondur (DD-05); <see cref="Delivered"/>,
/// <see cref="Rejected"/>, <see cref="Cancelled"/>, <see cref="Expired"/> ve <see cref="DeliveryFailed"/> terminal
/// durumlardır. <see cref="DeliveryFailed"/>, DD-39 ile eklenmiştir ve enum'un sonunda yer alır; mevcut
/// değerlerin sırası ve sayısal değerleri değişmemiştir.
/// </summary>
public enum AllocationStatus
{
    Proposed,
    Accepted,
    Assigned,
    PickedUp,
    AwaitingConfirmation,
    Delivered,
    Rejected,
    Cancelled,
    Expired,

    /// <summary>
    /// Teslimat tamamlanamadı (DD-39): terminal durum. Aktif rezervasyon değildir; kalem miktarı tüketilmiş sayılır ve
    /// stok iadesi yapılmaz; kurumca onaylanmış teslim sayılmaz. Fiziksel sonucu (kayıp, hasar vb.) durum değil,
    /// <c>AuditEvent</c> açıklaması taşır.
    /// </summary>
    DeliveryFailed
}
