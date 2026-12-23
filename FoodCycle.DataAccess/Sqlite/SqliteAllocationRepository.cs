using System.Globalization;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using Microsoft.Data.Sqlite;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// <see cref="IAllocationRepository"/> SQLite uygulaması. <c>TryUpdate</c>, durum koşullu tek <c>UPDATE ... WHERE Id = ? AND Status = ?</c> ile
/// yapılır; etkilenen satır sayısı sıfırsa (durum uyuşmuyor veya kayıt yok) <c>false</c> döner (DD-24).
/// </summary>
internal sealed class SqliteAllocationRepository(SqliteUnitOfWork unitOfWork) : SqliteRepositoryBase(unitOfWork), IAllocationRepository
{
    private const string Columns = "Id, DonationItemId, NeedRequestId, Quantity, CreatedAt, ReservedUntil, Status";

    public Allocation Add(Allocation allocation)
    {
        ArgumentNullException.ThrowIfNull(allocation);

        if (allocation.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) tahsis eklenebilir.", nameof(allocation));
        }

        Uow.RequireWritable();
        var record = EntityRebuilder.ToRecord(allocation);

        var id = Insert(
            """
            INSERT INTO Allocations (DonationItemId, NeedRequestId, Quantity, Status, CreatedAt, ReservedUntil)
            VALUES ($item, $need, $quantity, $status, $created, $reserved);
            """,
            p =>
            {
                p.AddWithValue("$item", record.DonationItemId);
                p.AddWithValue("$need", record.NeedRequestId);
                p.AddWithValue("$quantity", SqliteValues.ToDb(record.Quantity));
                p.AddWithValue("$status", SqliteValues.ToDb(record.Status));
                p.AddWithValue("$created", SqliteValues.ToDb(record.CreatedAt));
                p.AddWithValue("$reserved", SqliteValues.ToDb(record.ReservedUntil));
            });

        return GetById(id) ?? throw new InvalidOperationException("Eklenen tahsis okunamadı.");
    }

    public Allocation? GetById(int id) =>
        Query($"SELECT {Columns} FROM Allocations WHERE Id = $id;", p => p.AddWithValue("$id", id), Map).FirstOrDefault() is { } record
            ? EntityRebuilder.Rebuild(record)
            : null;

    public IReadOnlyList<Allocation> GetByDonationItem(int donationItemId) =>
        Query($"SELECT {Columns} FROM Allocations WHERE DonationItemId = $id ORDER BY Id;", p => p.AddWithValue("$id", donationItemId), Map)
            .Select(EntityRebuilder.Rebuild).ToList();

    public IReadOnlyList<Allocation> GetByNeedRequest(int needRequestId) =>
        Query($"SELECT {Columns} FROM Allocations WHERE NeedRequestId = $id ORDER BY Id;", p => p.AddWithValue("$id", needRequestId), Map)
            .Select(EntityRebuilder.Rebuild).ToList();

    public IReadOnlyList<Allocation> GetByStatuses(IReadOnlyCollection<AllocationStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);

        var distinct = statuses.Distinct().ToArray();
        if (distinct.Length == 0)
        {
            Uow.RequireUsable();
            return [];
        }

        // Yalnızca üretilmiş parametre adları SQL'e eklenir ($s0, $s1, ...); değerler parametre olarak bağlanır.
        var names = distinct.Select((_, index) => string.Create(CultureInfo.InvariantCulture, $"$s{index}")).ToArray();
        var sql = $"SELECT {Columns} FROM Allocations WHERE Status IN ({string.Join(", ", names)}) ORDER BY Id;";

        return Query(
                sql,
                p =>
                {
                    for (var i = 0; i < distinct.Length; i++)
                    {
                        p.AddWithValue(names[i], SqliteValues.ToDb(distinct[i]));
                    }
                },
                Map)
            .Select(EntityRebuilder.Rebuild).ToList();
    }

    public IReadOnlyList<Allocation> GetAll() =>
        Query($"SELECT {Columns} FROM Allocations ORDER BY Id;", null, Map).Select(EntityRebuilder.Rebuild).ToList();

    public bool TryUpdate(Allocation allocation, AllocationStatus expectedStatus)
    {
        ArgumentNullException.ThrowIfNull(allocation);

        // Tahsisin değişebilir tek alanı durumdur; durum koşulu aynı UPDATE içindedir (okuma ile yazma arasında boşluk yoktur).
        return Execute(
            "UPDATE Allocations SET Status = $new WHERE Id = $id AND Status = $expected;",
            p =>
            {
                p.AddWithValue("$new", SqliteValues.ToDb(allocation.Status));
                p.AddWithValue("$id", allocation.Id);
                p.AddWithValue("$expected", SqliteValues.ToDb(expectedStatus));
            }) > 0;
    }

    private static AllocationRecord Map(SqliteDataReader reader) => new(
        reader.GetInt32(0),
        reader.GetInt32(1),
        reader.GetInt32(2),
        SqliteValues.ParseDecimal(reader.GetString(3), "Allocations.Quantity"),
        SqliteValues.ParseUtc(reader.GetString(4), "Allocations.CreatedAt"),
        SqliteValues.ParseUtc(reader.GetString(5), "Allocations.ReservedUntil"),
        SqliteValues.ParseEnum<AllocationStatus>(reader.GetString(6), "Allocations.Status"));
}
