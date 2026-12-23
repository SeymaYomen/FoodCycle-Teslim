using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;

namespace FoodCycle.DataAccess.Rebuilding;

/// <summary>Bir ihtiyaç talebinin depolamadan bağımsız kaydı (DD-41).</summary>
public sealed record NeedRequestRecord(
    int Id,
    int RecipientId,
    DateTime CreatedAt,
    FoodCategory? Category,
    string? ProductName,
    decimal RequestedQuantity,
    Unit? Unit,
    Priority? Priority,
    DateTime? RequiredBy,
    StorageCondition? AcceptedStorageCondition,
    NeedRequestStatus Status);
