using FoodCycle.Business.Accounting;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Entities.Food;

namespace FoodCycle.Business.DonationManagement;

/// <summary>
/// Bir bağış kaleminin görünümü: kayıtlı alanlar ve her gösterimde hesaplanan miktarlar (BR-07, DD-05, DD-39). Miktarlar
/// saklanmaz; <see cref="Quantities"/> <see cref="QuantityLedger"/> sonucudur ve hiçbir değeri negatif değildir.
/// </summary>
/// <param name="Quantities">Toplam, aktif (A), teslim edilen (D), teslim edilemeyen (F) ve kalan miktar.</param>
public sealed record DonationItemView(
    int Id,
    FoodCategory Category,
    string ProductName,
    decimal TotalQuantity,
    Unit Unit,
    DateTime? ExpiryAt,
    DateTime? DeliveryDeadline,
    StorageCondition StorageCondition,
    bool IsShelfStable,
    string? PackagingInfo,
    ItemQuantities Quantities)
{
    /// <summary>Kullanılabilir miktar = Toplam − A − D − F (DD-39).</summary>
    public decimal AvailableQuantity => Quantities.Remaining;

    /// <summary>Kalemin tahsisleri, kimlik sırasıyla; her biri kendi durumu ve işaretleriyle (FR-07, AT-25).</summary>
    public IReadOnlyList<AllocationLine> Allocations { get; init; } = [];
}

/// <summary>
/// Bir bağışın değiştirilemez görünümü (FR-07). <see cref="DisplayStatus"/> saklanmaz; DD-23 karar tablosuyla her gösterimde
/// hesaplanır. Entities nesnesi (<c>Donation</c>) dışarı verilmez.
/// </summary>
public sealed record DonationView(
    int Id,
    int DonorId,
    DateTime CreatedAt,
    DonationDisplayStatus DisplayStatus,
    IReadOnlyList<DonationItemView> Items);
