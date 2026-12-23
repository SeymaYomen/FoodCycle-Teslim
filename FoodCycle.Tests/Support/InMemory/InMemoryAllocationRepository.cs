using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;

namespace FoodCycle.Tests.Support.InMemory;

internal sealed class InMemoryAllocationRepository : IAllocationRepository
{
    private readonly InMemoryUnitOfWork _uow;

    public InMemoryAllocationRepository(InMemoryUnitOfWork uow)
    {
        _uow = uow;
    }

    public Allocation Add(Allocation allocation)
    {
        ArgumentNullException.ThrowIfNull(allocation);

        if (allocation.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) tahsis eklenebilir.", nameof(allocation));
        }

        var state = _uow.RequireWritable("Allocations.Add");

        var saklanan = EntityRebuilder.ToRecord(allocation) with { Id = state.NextAllocationId++ };
        state.Allocations[saklanan.Id] = saklanan;
        return EntityRebuilder.Rebuild(saklanan);
    }

    public Allocation? GetById(int id) =>
        _uow.RequireUsable().Allocations.TryGetValue(id, out var kayit) ? EntityRebuilder.Rebuild(kayit) : null;

    public IReadOnlyList<Allocation> GetByDonationItem(int donationItemId) =>
        _uow.RequireUsable().Allocations.Values
            .Where(k => k.DonationItemId == donationItemId)
            .OrderBy(k => k.Id)
            .Select(EntityRebuilder.Rebuild)
            .ToList();

    public IReadOnlyList<Allocation> GetByNeedRequest(int needRequestId) =>
        _uow.RequireUsable().Allocations.Values
            .Where(k => k.NeedRequestId == needRequestId)
            .OrderBy(k => k.Id)
            .Select(EntityRebuilder.Rebuild)
            .ToList();

    public IReadOnlyList<Allocation> GetByStatuses(IReadOnlyCollection<AllocationStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);

        return _uow.RequireUsable().Allocations.Values
            .Where(k => statuses.Contains(k.Status))
            .OrderBy(k => k.Id)
            .Select(EntityRebuilder.Rebuild)
            .ToList();
    }

    public IReadOnlyList<Allocation> GetAll() =>
        _uow.RequireUsable().Allocations.Values.OrderBy(k => k.Id).Select(EntityRebuilder.Rebuild).ToList();

    public bool TryUpdate(Allocation allocation, AllocationStatus expectedStatus)
    {
        ArgumentNullException.ThrowIfNull(allocation);

        var state = _uow.RequireWritable("Allocations.TryUpdate");

        // Kayıt yoksa veya saklanan durum beklenenden farklıysa hiçbir şey yazılmaz (SQL'de etkilenen satır sayısı 0).
        if (!state.Allocations.TryGetValue(allocation.Id, out var saklanan) || saklanan.Status != expectedStatus)
        {
            return false;
        }

        // Tahsisin değişebilir tek alanı durumdur.
        state.Allocations[allocation.Id] = saklanan with { Status = allocation.Status };
        return true;
    }
}
