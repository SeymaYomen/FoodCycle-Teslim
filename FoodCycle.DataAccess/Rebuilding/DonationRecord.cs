using FoodCycle.Entities.Food;

namespace FoodCycle.DataAccess.Rebuilding;

/// <summary>Bir bağış kaleminin depolamadan bağımsız kaydı (DD-41).</summary>
public sealed record DonationItemRecord(
    int Id,
    int DonationId,
    FoodCategory? Category,
    string? ProductName,
    decimal TotalQuantity,
    Unit? Unit,
    DateTime? ExpiryAt,
    DateTime? DeliveryDeadline,
    StorageCondition? StorageCondition,
    bool IsShelfStable,
    string? PackagingInfo);

/// <summary>
/// Bir bağışın ve kalemlerinin depolamadan bağımsız kaydı (DD-41). Kalemler sıralıdır; her kalemin
/// <see cref="DonationItemRecord.DonationId"/> değeri <see cref="Id"/> ile eşleşmelidir.
/// </summary>
public sealed record DonationRecord(
    int Id,
    int DonorId,
    DateTime CreatedAt,
    IReadOnlyList<DonationItemRecord> Items);
