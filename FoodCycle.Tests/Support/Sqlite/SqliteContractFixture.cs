using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Contracts;

namespace FoodCycle.Tests.Support.Sqlite;

/// <summary>
/// Sözleşme testlerinin gerçek SQLite'a karşı çalışan düzeni (Faz 4). Yabancı anahtarlar zorunlu olduğundan, testlerin kullandığı sabit kimliklerin
/// (kullanıcı 1…12, kalem 1…12, talep 1…12, tahsis 1…12) var olması <see cref="SeedReferenceData"/> ile sağlanır.
/// </summary>
internal sealed class SqliteContractFixture : IRepositoryContractFixture
{
    private readonly SqliteTestDatabase _database = new();

    public IUnitOfWorkFactory Factory => _database.Store;

    public SqliteTestDatabase Database => _database;

    public void SeedUsers(params User[] users) => _database.Store.SeedUsersIfMissing(users);

    public void SeedReferenceData(ReferenceData data)
    {
        if (data.HasFlag(ReferenceData.Users))
        {
            SeedUsers(Enumerable.Range(1, 12).Select(id => TestData.NewUser((UserRole)((id - 1) % 4), id, isActive: true)).ToArray());
        }

        using var uow = Factory.Begin(UnitOfWorkMode.Write);

        if (data.HasFlag(ReferenceData.DonationItems))
        {
            uow.Donations.Add(TestData.NewDonation(1, 12));
        }

        if (data.HasFlag(ReferenceData.NeedRequests))
        {
            for (var i = 0; i < 12; i++)
            {
                uow.NeedRequests.Add(TestData.NewNeed());
            }
        }

        if (data.HasFlag(ReferenceData.Allocations))
        {
            for (var i = 1; i <= 12; i++)
            {
                uow.Allocations.Add(new Allocation(i, i, 1m, TestData.T0, TestData.T0.AddHours(24)));
            }
        }

        uow.Commit();
    }

    public void Dispose() => _database.Dispose();
}
