namespace FoodCycle.DataAccess.Rebuilding;

/// <summary>Bir denetim olayının depolamadan bağımsız kaydı (DD-41). Metinler olduğu gibi saklanır.</summary>
public sealed record AuditEventRecord(
    int Id,
    string EntityType,
    int EntityId,
    string Action,
    int ActorId,
    DateTime Timestamp,
    string Description);
