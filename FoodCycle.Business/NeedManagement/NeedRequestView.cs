using FoodCycle.Business.Accounting;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;

namespace FoodCycle.Business.NeedManagement;

/// <summary>
/// Bir ihtiyaç talebinin değiştirilemez görünümü (FR-10). Miktarlar saklanmaz; <see cref="Quantities"/> her gösterimde
/// <see cref="QuantityLedger"/> ile hesaplanır: karşılanmamış = talep − teslim edilen (D), açık kapasite = karşılanmamış − aktif (A);
/// teslim edilemeyen (F) miktar karşılanmış sayılmaz (DD-39). Entities nesnesi (<c>NeedRequest</c>) dışarı verilmez.
/// </summary>
public sealed record NeedRequestView(
    int Id,
    int RecipientId,
    DateTime CreatedAt,
    FoodCategory Category,
    string ProductName,
    decimal RequestedQuantity,
    Unit Unit,
    Priority Priority,
    DateTime RequiredBy,
    StorageCondition AcceptedStorageCondition,
    NeedRequestStatus Status,
    NeedQuantities Quantities)
{
    /// <summary>Karşılanmamış miktar = Talep − Delivered.</summary>
    public decimal UnmetQuantity => Quantities.Unmet;

    /// <summary>Açık kapasite = Karşılanmamış − Aktif rezervasyon.</summary>
    public decimal OpenCapacity => Quantities.OpenCapacity;

    /// <summary>Talebin tahsisleri, kimlik sırasıyla; her biri kendi durumu ve işaretleriyle (AT-25).</summary>
    public IReadOnlyList<AllocationLine> Allocations { get; init; } = [];
}
