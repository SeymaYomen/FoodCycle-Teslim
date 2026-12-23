using FoodCycle.Business.Common;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Users;

namespace FoodCycle.Business.Auditing;

/// <summary>Bir denetim kaydının salt okunur görünümü (FR-25, UC-14).</summary>
/// <param name="ActorName">İşlemi yapan kullanıcının adı; kayıtlı aktör bulunamazsa boş.</param>
public sealed record AuditEventView(
    int Id,
    string EntityType,
    int EntityId,
    string Action,
    int ActorId,
    string? ActorName,
    DateTime Timestamp,
    string Description);

/// <summary>
/// İşlem geçmişinin salt okunur görüntülenmesi (Faz 5 hazırlığı; FR-25, UC-14, DD-47). Yalnızca <see cref="Permission.ViewAllRecords"/>
/// (Admin) kullanabilir.
/// </summary>
/// <remarks>
/// Denetim kayıtları değiştirilemez ve silinemez (DD-31); bu servis yalnızca okur ve hiçbir şey yazmaz. Aktör her çağrıda <c>Read</c> iş
/// biriminde yeniden yüklenir.
/// </remarks>
public sealed class AuditLogService
{
    private const string ViewDeniedMessage = "İşlem geçmişini görüntüleme yetkiniz yok.";
    private const string UnknownEntityTypeMessage = "Tanımsız kayıt türü.";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;

    public AuditLogService(IUnitOfWorkFactory uowFactory)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        _unitOfWorkFactory = uowFactory;
    }

    /// <summary>Bütün denetim kayıtlarını kimlik sırasıyla listeler. Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>StoreBusy</c>.</summary>
    public OperationResult<IReadOnlyList<AuditEventView>> ListEvents(int actorId) =>
        Read(actorId, unitOfWork => unitOfWork.AuditEvents.GetAll());

    /// <summary>
    /// Bir kaydın geçmişini listeler (ör. <c>Allocation</c>, 7). Hata kodları: <c>Validation</c> (tanımsız kayıt türü), <c>PermissionDenied</c>,
    /// <c>InactiveUser</c>, <c>StoreBusy</c>. Kaydı olmayan kimlik için boş liste döner.
    /// </summary>
    public OperationResult<IReadOnlyList<AuditEventView>> ListEntityHistory(int actorId, string? entityType, int entityId)
    {
        if (!AuditEntityTypes.IsDefined(entityType))
        {
            return OperationResult<IReadOnlyList<AuditEventView>>.Failure(BusinessErrorCode.Validation, UnknownEntityTypeMessage);
        }

        return Read(actorId, unitOfWork => unitOfWork.AuditEvents.GetByEntity(entityType!, entityId));
    }

    private OperationResult<IReadOnlyList<AuditEventView>> Read(int actorId, Func<IUnitOfWork, IReadOnlyList<AuditEvent>> load)
    {
        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);

            var actor = unitOfWork.Users.GetById(actorId);
            if (ActorAuthorization.Check(actor, Permission.ViewAllRecords, ViewDeniedMessage) is { } error)
            {
                return OperationResult<IReadOnlyList<AuditEventView>>.Failure(error);
            }

            var names = unitOfWork.Users.GetAll().ToDictionary(user => user.Id, user => user.Name);
            IReadOnlyList<AuditEventView> views = load(unitOfWork)
                .OrderBy(auditEvent => auditEvent.Id)
                .Select(auditEvent => new AuditEventView(
                    auditEvent.Id,
                    auditEvent.EntityType,
                    auditEvent.EntityId,
                    auditEvent.Action,
                    auditEvent.ActorId,
                    names.GetValueOrDefault(auditEvent.ActorId),
                    auditEvent.Timestamp,
                    auditEvent.Description))
                .ToList()
                .AsReadOnly();

            return OperationResult<IReadOnlyList<AuditEventView>>.Success(views);
        }
        catch (StoreBusyException)
        {
            return OperationResult<IReadOnlyList<AuditEventView>>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }
}
