using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Audit;

namespace FoodCycle.Tests.Support.InMemory;

internal sealed class InMemoryAuditEventRepository : IAuditEventRepository
{
    private readonly InMemoryUnitOfWork _uow;

    public InMemoryAuditEventRepository(InMemoryUnitOfWork uow)
    {
        _uow = uow;
    }

    public AuditEvent Add(AuditEvent auditEvent)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        if (auditEvent.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) denetim olayı eklenebilir.", nameof(auditEvent));
        }

        var state = _uow.RequireWritable("AuditEvents.Add");

        var saklanan = EntityRebuilder.ToRecord(auditEvent) with { Id = state.NextAuditEventId++ };
        state.AuditEvents[saklanan.Id] = saklanan;
        return EntityRebuilder.Rebuild(saklanan);
    }

    public IReadOnlyList<AuditEvent> GetByEntity(string entityType, int entityId)
    {
        ArgumentNullException.ThrowIfNull(entityType);

        return _uow.RequireUsable().AuditEvents.Values
            .Where(k => k.EntityId == entityId && string.Equals(k.EntityType, entityType, StringComparison.Ordinal))
            .OrderBy(k => k.Id)
            .Select(EntityRebuilder.Rebuild)
            .ToList();
    }

    public IReadOnlyList<AuditEvent> GetAll() =>
        _uow.RequireUsable().AuditEvents.Values.OrderBy(k => k.Id).Select(EntityRebuilder.Rebuild).ToList();
}
