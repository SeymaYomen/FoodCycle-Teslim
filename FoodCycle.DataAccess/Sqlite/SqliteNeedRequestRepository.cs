using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using Microsoft.Data.Sqlite;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary><see cref="INeedRequestRepository"/> SQLite uygulaması. Kayıttan sonra yalnızca durum (kapanış) değişir (DD-42, P-3).</summary>
internal sealed class SqliteNeedRequestRepository(SqliteUnitOfWork unitOfWork) : SqliteRepositoryBase(unitOfWork), INeedRequestRepository
{
    private const string Columns =
        "Id, RecipientId, CreatedAt, Category, ProductName, RequestedQuantity, Unit, Priority, RequiredBy, AcceptedStorageCondition, Status";

    public NeedRequest Add(NeedRequest need)
    {
        ArgumentNullException.ThrowIfNull(need);

        if (need.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) talep eklenebilir.", nameof(need));
        }

        Uow.RequireWritable();
        var record = EntityRebuilder.ToRecord(need);

        var id = Insert(
            """
            INSERT INTO NeedRequests (RecipientId, CreatedAt, Category, ProductName, RequestedQuantity, Unit, Priority, RequiredBy,
                                      AcceptedStorageCondition, Status)
            VALUES ($recipient, $created, $category, $name, $quantity, $unit, $priority, $required, $storage, $status);
            """,
            p =>
            {
                p.AddWithValue("$recipient", record.RecipientId);
                p.AddWithValue("$created", SqliteValues.ToDb(record.CreatedAt));
                p.AddWithValue("$category", SqliteValues.ToDbOrNull(record.Category));
                p.AddWithValue("$name", (object?)record.ProductName ?? DBNull.Value);
                p.AddWithValue("$quantity", SqliteValues.ToDb(record.RequestedQuantity));
                p.AddWithValue("$unit", SqliteValues.ToDbOrNull(record.Unit));
                p.AddWithValue("$priority", SqliteValues.ToDbOrNull(record.Priority));
                p.AddWithValue("$required", SqliteValues.ToDbOrNull(record.RequiredBy));
                p.AddWithValue("$storage", SqliteValues.ToDbOrNull(record.AcceptedStorageCondition));
                p.AddWithValue("$status", SqliteValues.ToDb(record.Status));
            });

        return GetById(id) ?? throw new InvalidOperationException("Eklenen talep okunamadı.");
    }

    public NeedRequest? GetById(int id) =>
        Query($"SELECT {Columns} FROM NeedRequests WHERE Id = $id;", p => p.AddWithValue("$id", id), Map).FirstOrDefault() is { } record
            ? EntityRebuilder.Rebuild(record)
            : null;

    public IReadOnlyList<NeedRequest> GetByRecipient(int recipientId) =>
        Query($"SELECT {Columns} FROM NeedRequests WHERE RecipientId = $id ORDER BY Id;", p => p.AddWithValue("$id", recipientId), Map)
            .Select(EntityRebuilder.Rebuild).ToList();

    public IReadOnlyList<NeedRequest> GetOpen() =>
        Query($"SELECT {Columns} FROM NeedRequests WHERE Status = $open ORDER BY Id;", p => p.AddWithValue("$open", nameof(NeedRequestStatus.Open)), Map)
            .Select(EntityRebuilder.Rebuild).ToList();

    public IReadOnlyList<NeedRequest> GetAll() =>
        Query($"SELECT {Columns} FROM NeedRequests ORDER BY Id;", null, Map).Select(EntityRebuilder.Rebuild).ToList();

    public void Update(NeedRequest need)
    {
        ArgumentNullException.ThrowIfNull(need);

        var affected = Execute(
            "UPDATE NeedRequests SET Status = $status WHERE Id = $id;",
            p =>
            {
                p.AddWithValue("$status", SqliteValues.ToDb(need.Status));
                p.AddWithValue("$id", need.Id);
            });

        if (affected == 0)
        {
            throw new InvalidOperationException($"{need.Id} kimlikli talep bulunamadı.");
        }
    }

    private static NeedRequestRecord Map(SqliteDataReader reader) => new(
        reader.GetInt32(0),
        reader.GetInt32(1),
        SqliteValues.ParseUtc(reader.GetString(2), "NeedRequests.CreatedAt"),
        SqliteValues.ParseEnum<FoodCategory>(reader.GetString(3), "NeedRequests.Category"),
        reader.GetString(4),
        SqliteValues.ParseDecimal(reader.GetString(5), "NeedRequests.RequestedQuantity"),
        SqliteValues.ParseEnum<Unit>(reader.GetString(6), "NeedRequests.Unit"),
        SqliteValues.ParseEnum<Priority>(reader.GetString(7), "NeedRequests.Priority"),
        SqliteValues.ParseUtc(reader.GetString(8), "NeedRequests.RequiredBy"),
        SqliteValues.ParseEnum<StorageCondition>(reader.GetString(9), "NeedRequests.AcceptedStorageCondition"),
        SqliteValues.ParseEnum<NeedRequestStatus>(reader.GetString(10), "NeedRequests.Status"));
}
