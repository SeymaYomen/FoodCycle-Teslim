using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using Microsoft.Data.Sqlite;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// <see cref="IDeliveryRepository"/> SQLite uygulaması. Aynı tahsis için ikinci teslimat <c>UNIQUE (AllocationId)</c> kısıtıyla engellenir (DD-37).
/// <c>Update</c> yalnızca gönüllü ve zaman alanlarını yazar; tahsis bağlantısı sabittir.
/// </summary>
internal sealed class SqliteDeliveryRepository(SqliteUnitOfWork unitOfWork) : SqliteRepositoryBase(unitOfWork), IDeliveryRepository
{
    private const string Columns = "Id, AllocationId, VolunteerId, AssignedAt, PickedUpAt, DropOffAt, ConfirmedAt";

    public Delivery Add(Delivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        if (delivery.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) teslimat eklenebilir.", nameof(delivery));
        }

        Uow.RequireWritable();
        var record = EntityRebuilder.ToRecord(delivery);

        var id = Insert(
            """
            INSERT INTO Deliveries (AllocationId, VolunteerId, AssignedAt, PickedUpAt, DropOffAt, ConfirmedAt)
            VALUES ($allocation, $volunteer, $assigned, $pickedUp, $dropOff, $confirmed);
            """,
            p => Bind(p, record));

        return GetById(id) ?? throw new InvalidOperationException("Eklenen teslimat okunamadı.");
    }

    public Delivery? GetByAllocationId(int allocationId) =>
        Query($"SELECT {Columns} FROM Deliveries WHERE AllocationId = $id ORDER BY Id LIMIT 1;", p => p.AddWithValue("$id", allocationId), Map)
            .FirstOrDefault() is { } record
            ? EntityRebuilder.Rebuild(record)
            : null;

    public IReadOnlyList<Delivery> GetUnassigned() =>
        Query($"SELECT {Columns} FROM Deliveries WHERE VolunteerId IS NULL ORDER BY Id;", null, Map).Select(EntityRebuilder.Rebuild).ToList();

    public IReadOnlyList<Delivery> GetByVolunteer(int volunteerId) =>
        Query($"SELECT {Columns} FROM Deliveries WHERE VolunteerId = $id ORDER BY Id;", p => p.AddWithValue("$id", volunteerId), Map)
            .Select(EntityRebuilder.Rebuild).ToList();

    public IReadOnlyList<Delivery> GetAll() =>
        Query($"SELECT {Columns} FROM Deliveries ORDER BY Id;", null, Map).Select(EntityRebuilder.Rebuild).ToList();

    public void Update(Delivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        var record = EntityRebuilder.ToRecord(delivery);
        var affected = Execute(
            """
            UPDATE Deliveries
               SET VolunteerId = $volunteer, AssignedAt = $assigned, PickedUpAt = $pickedUp, DropOffAt = $dropOff, ConfirmedAt = $confirmed
             WHERE Id = $id;
            """,
            p =>
            {
                Bind(p, record, includeAllocation: false);
                p.AddWithValue("$id", record.Id);
            });

        if (affected == 0)
        {
            throw new InvalidOperationException($"{delivery.Id} kimlikli teslimat bulunamadı.");
        }
    }

    private Delivery? GetById(int id) =>
        Query($"SELECT {Columns} FROM Deliveries WHERE Id = $id;", p => p.AddWithValue("$id", id), Map).FirstOrDefault() is { } record
            ? EntityRebuilder.Rebuild(record)
            : null;

    private static void Bind(SqliteParameterCollection p, DeliveryRecord record, bool includeAllocation = true)
    {
        if (includeAllocation)
        {
            p.AddWithValue("$allocation", record.AllocationId);
        }

        p.AddWithValue("$volunteer", (object?)record.VolunteerId ?? DBNull.Value);
        p.AddWithValue("$assigned", SqliteValues.ToDbOrNull(record.AssignedAt));
        p.AddWithValue("$pickedUp", SqliteValues.ToDbOrNull(record.PickedUpAt));
        p.AddWithValue("$dropOff", SqliteValues.ToDbOrNull(record.DropOffAt));
        p.AddWithValue("$confirmed", SqliteValues.ToDbOrNull(record.ConfirmedAt));
    }

    private static DeliveryRecord Map(SqliteDataReader reader) => new(
        reader.GetInt32(0),
        reader.GetInt32(1),
        reader.IsDBNull(2) ? null : reader.GetInt32(2),
        NullableUtc(reader, 3, "Deliveries.AssignedAt"),
        NullableUtc(reader, 4, "Deliveries.PickedUpAt"),
        NullableUtc(reader, 5, "Deliveries.DropOffAt"),
        NullableUtc(reader, 6, "Deliveries.ConfirmedAt"));
}
