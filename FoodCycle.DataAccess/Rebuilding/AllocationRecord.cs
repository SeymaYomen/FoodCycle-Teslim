using FoodCycle.Entities.Allocations;

namespace FoodCycle.DataAccess.Rebuilding;

/// <summary>Bir tahsisin depolamadan bağımsız kaydı (DD-41).</summary>
public sealed record AllocationRecord(
    int Id,
    int DonationItemId,
    int NeedRequestId,
    decimal Quantity,
    DateTime CreatedAt,
    DateTime ReservedUntil,
    AllocationStatus Status);
