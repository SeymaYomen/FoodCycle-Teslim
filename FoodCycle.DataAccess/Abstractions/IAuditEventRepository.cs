using FoodCycle.Entities.Audit;

namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Denetim kaydı erişimi (DD-16, DD-38, DD-41). Kayıtlar değişmezdir; <c>Update</c> ve <c>Delete</c> tanımlanmamıştır.
/// </summary>
public interface IAuditEventRepository
{
    /// <summary>
    /// Olayı kaydeder (<c>Id</c> 0 olmalı) ve kalıcı kimlikli (<c>Id &gt; 0</c>) <b>yeni</b> bir örnek döndürür.
    /// <see cref="AuditEvent.EntityId"/> pozitif olmak zorunda olduğundan, olay ilgili varlığın kalıcı kimliği
    /// belli olduktan sonra (varlığın <c>Add</c> çağrısının dönüşüyle) oluşturulur.
    /// </summary>
    AuditEvent Add(AuditEvent auditEvent);

    IReadOnlyList<AuditEvent> GetByEntity(string entityType, int entityId);

    IReadOnlyList<AuditEvent> GetAll();
}
