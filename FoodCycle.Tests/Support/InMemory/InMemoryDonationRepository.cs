using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Donations;

namespace FoodCycle.Tests.Support.InMemory;

internal sealed class InMemoryDonationRepository : IDonationRepository
{
    private readonly InMemoryUnitOfWork _uow;

    public InMemoryDonationRepository(InMemoryUnitOfWork uow)
    {
        _uow = uow;
    }

    public Donation Add(Donation donation)
    {
        ArgumentNullException.ThrowIfNull(donation);

        if (donation.Id != 0 || donation.Items.Any(kalem => kalem.Id != 0))
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) bağış ve kalemler eklenebilir.", nameof(donation));
        }

        var state = _uow.RequireWritable("Donations.Add");

        var id = state.NextDonationId++;
        var kayit = EntityRebuilder.ToRecord(donation);
        var kalemler = kayit.Items
            .Select(kalem => kalem with { Id = state.NextDonationItemId++, DonationId = id })
            .ToArray();
        var saklanan = kayit with { Id = id, Items = kalemler };

        state.Donations[id] = saklanan;
        return EntityRebuilder.Rebuild(saklanan);
    }

    public Donation? GetById(int id) =>
        _uow.RequireUsable().Donations.TryGetValue(id, out var kayit) ? EntityRebuilder.Rebuild(kayit) : null;

    public Donation? GetByItemId(int itemId)
    {
        var kayit = _uow.RequireUsable().Donations.Values
            .OrderBy(k => k.Id)
            .FirstOrDefault(k => k.Items.Any(kalem => kalem.Id == itemId));

        return kayit is null ? null : EntityRebuilder.Rebuild(kayit);
    }

    public IReadOnlyList<Donation> GetByDonor(int donorId) =>
        _uow.RequireUsable().Donations.Values
            .Where(k => k.DonorId == donorId)
            .OrderBy(k => k.Id)
            .Select(EntityRebuilder.Rebuild)
            .ToList();

    public IReadOnlyList<Donation> GetAll() =>
        _uow.RequireUsable().Donations.Values.OrderBy(k => k.Id).Select(EntityRebuilder.Rebuild).ToList();
}
