using FoodCycle.Entities.Allocations;

namespace FoodCycle.Business.Accounting;

/// <summary>Bir tahsis durumunun stok ve kapasite hesabındaki karşılığı (DD-05, DD-06, DD-39).</summary>
public enum AllocationQuantityKind
{
    /// <summary>Aktif rezervasyon (A): miktarı tutar, henüz teslim edilmemiştir.</summary>
    Active,

    /// <summary>Kurumca onaylanmış teslim (D): <c>Delivered</c>.</summary>
    Delivered,

    /// <summary>Teslimatı tamamlanamadı (F): <c>DeliveryFailed</c>; kalemde tüketilmiş sayılır, stok iadesi yoktur (DD-39).</summary>
    DeliveryFailed,

    /// <summary>Miktarı serbest bırakır: <c>Rejected</c>, <c>Cancelled</c>, <c>Expired</c> (DD-39 güvenli varsayılan listesi).</summary>
    Released,

    /// <summary>
    /// Tanımsız durum (U): hiçbir terimde sayılamayan bozuk veya yeni bir değer. Stok serbest bırakılmaz; miktar tüketilmiş
    /// sayılır ve <see cref="QuantityLedger.EnsureConsistent(ItemQuantities)"/> hata verir.
    /// </summary>
    Unclassified
}

/// <summary>
/// <see cref="AllocationStatus"/> değerlerini miktar hesabı için sınıflandırır (DD-39). Tanımlı her değer açıkça
/// sınıflandırılmıştır; <c>AllocationStatus</c>'a yeni bir değer eklenirse, bu sınıf bilinçli olarak güncellenene kadar
/// <see cref="AllocationQuantityKind.Unclassified"/> döner ve testler kırılır.
/// </summary>
public static class AllocationStatusClassifier
{
    public static AllocationQuantityKind Classify(AllocationStatus status) => status switch
    {
        AllocationStatus.Proposed
            or AllocationStatus.Accepted
            or AllocationStatus.Assigned
            or AllocationStatus.PickedUp
            or AllocationStatus.AwaitingConfirmation => AllocationQuantityKind.Active,
        AllocationStatus.Delivered => AllocationQuantityKind.Delivered,
        AllocationStatus.DeliveryFailed => AllocationQuantityKind.DeliveryFailed,
        AllocationStatus.Rejected
            or AllocationStatus.Cancelled
            or AllocationStatus.Expired => AllocationQuantityKind.Released,
        _ => AllocationQuantityKind.Unclassified
    };
}
