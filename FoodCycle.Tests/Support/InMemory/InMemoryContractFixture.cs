using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Contracts;

namespace FoodCycle.Tests.Support.InMemory;

/// <summary>Sözleşme testlerini sahte depoya karşı çalıştıran fixture (DD-41).</summary>
internal sealed class InMemoryContractFixture : IRepositoryContractFixture
{
    private readonly InMemoryStore _store = new(TimeSpan.FromMilliseconds(100));

    public InMemoryContractFixture()
    {
        Factory = new InMemoryUnitOfWorkFactory(_store);
    }

    public IUnitOfWorkFactory Factory { get; }

    public void SeedUsers(params User[] users) => _store.SeedUsers(users);

    public void SeedReferenceData(ReferenceData data)
    {
        // Sahte depo kimlik ilişkilerini doğrulamaz; hazırlık gerekmez.
    }

    public void Dispose()
    {
    }
}
