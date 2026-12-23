using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;

namespace FoodCycle.Tests.Support.InMemory;

internal sealed class InMemoryDeliveryRepository : IDeliveryRepository
{
    private readonly InMemoryUnitOfWork _uow;

    public InMemoryDeliveryRepository(InMemoryUnitOfWork uow)
    {
        _uow = uow;
    }

    public Delivery Add(Delivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        if (delivery.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) teslimat eklenebilir.", nameof(delivery));
        }

        var state = _uow.RequireWritable("Deliveries.Add");

        var saklanan = EntityRebuilder.ToRecord(delivery) with { Id = state.NextDeliveryId++ };
        state.Deliveries[saklanan.Id] = saklanan;
        return EntityRebuilder.Rebuild(saklanan);
    }

    public Delivery? GetByAllocationId(int allocationId)
    {
        var kayit = _uow.RequireUsable().Deliveries.Values
            .OrderBy(k => k.Id)
            .FirstOrDefault(k => k.AllocationId == allocationId);

        return kayit is null ? null : EntityRebuilder.Rebuild(kayit);
    }

    public IReadOnlyList<Delivery> GetUnassigned() =>
        _uow.RequireUsable().Deliveries.Values
            .Where(k => k.VolunteerId is null)
            .OrderBy(k => k.Id)
            .Select(EntityRebuilder.Rebuild)
            .ToList();

    public IReadOnlyList<Delivery> GetByVolunteer(int volunteerId) =>
        _uow.RequireUsable().Deliveries.Values
            .Where(k => k.VolunteerId == volunteerId)
            .OrderBy(k => k.Id)
            .Select(EntityRebuilder.Rebuild)
            .ToList();

    public IReadOnlyList<Delivery> GetAll() =>
        _uow.RequireUsable().Deliveries.Values.OrderBy(k => k.Id).Select(EntityRebuilder.Rebuild).ToList();

    public void Update(Delivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        var state = _uow.RequireWritable("Deliveries.Update");
        if (!state.Deliveries.TryGetValue(delivery.Id, out var saklanan))
        {
            throw new InvalidOperationException($"{delivery.Id} kimlikli teslimat bulunamadı.");
        }

        // Yalnızca gönüllü ve zaman alanları değişebilir; tahsis bağlantısı sabittir.
        state.Deliveries[delivery.Id] = saklanan with
        {
            VolunteerId = delivery.VolunteerId,
            AssignedAt = delivery.AssignedAt,
            PickedUpAt = delivery.PickedUpAt,
            DropOffAt = delivery.DropOffAt,
            ConfirmedAt = delivery.ConfirmedAt
        };
    }
}
