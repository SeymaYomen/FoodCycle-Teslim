using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Audit;
using Microsoft.Data.Sqlite;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// <see cref="IAuditEventRepository"/> SQLite uygulaması. Kayıtlar değişmezdir: yalnızca <c>INSERT</c> ve <c>SELECT</c> vardır; şemadaki
/// tetikleyiciler <c>UPDATE</c> ve <c>DELETE</c> girişimlerini veri tabanı düzeyinde de reddeder (DD-38).
/// </summary>
internal sealed class SqliteAuditEventRepository(SqliteUnitOfWork unitOfWork) : SqliteRepositoryBase(unitOfWork), IAuditEventRepository
{
    private const string Columns = "Id, EntityType, EntityId, Action, ActorId, Timestamp, Description";

    public AuditEvent Add(AuditEvent auditEvent)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        if (auditEvent.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) denetim olayı eklenebilir.", nameof(auditEvent));
        }

        Uow.RequireWritable();
        var record = EntityRebuilder.ToRecord(auditEvent);

        var id = Insert(
            """
            INSERT INTO AuditEvents (EntityType, EntityId, Action, ActorId, Timestamp, Description)
            VALUES ($type, $entity, $action, $actor, $timestamp, $description);
            """,
            p =>
            {
                p.AddWithValue("$type", record.EntityType);
                p.AddWithValue("$entity", record.EntityId);
                p.AddWithValue("$action", record.Action);
                p.AddWithValue("$actor", record.ActorId);
                p.AddWithValue("$timestamp", SqliteValues.ToDb(record.Timestamp));
                p.AddWithValue("$description", record.Description);
            });

        return Query($"SELECT {Columns} FROM AuditEvents WHERE Id = $id;", p => p.AddWithValue("$id", id), Map)
            .Select(EntityRebuilder.Rebuild).Single();
    }

    public IReadOnlyList<AuditEvent> GetByEntity(string entityType, int entityId)
    {
        ArgumentNullException.ThrowIfNull(entityType);

        return Query(
                $"SELECT {Columns} FROM AuditEvents WHERE EntityType = $type AND EntityId = $id ORDER BY Id;",
                p =>
                {
                    p.AddWithValue("$type", entityType);
                    p.AddWithValue("$id", entityId);
                },
                Map)
            .Select(EntityRebuilder.Rebuild).ToList();
    }

    public IReadOnlyList<AuditEvent> GetAll() =>
        Query($"SELECT {Columns} FROM AuditEvents ORDER BY Id;", null, Map).Select(EntityRebuilder.Rebuild).ToList();

    private static AuditEventRecord Map(SqliteDataReader reader) => new(
        reader.GetInt32(0),
        reader.GetString(1),
        reader.GetInt32(2),
        reader.GetString(3),
        reader.GetInt32(4),
        SqliteValues.ParseUtc(reader.GetString(5), "AuditEvents.Timestamp"),
        reader.GetString(6));
}
