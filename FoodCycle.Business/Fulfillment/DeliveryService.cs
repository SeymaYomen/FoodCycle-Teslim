using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;

namespace FoodCycle.Business.Fulfillment;

/// <summary>Teslim onayının sonucu: talebin bu onayla tamamen karşılanıp kapanıp kapanmadığı (DD-14).</summary>
public sealed record DeliveryConfirmationResult(bool NeedRequestClosed);

/// <summary>
/// Gönüllü ataması, teslim alma, bırakma ve alıcı doğrulaması (FR-19…FR-22, BR-03, BR-12, BR-13, BR-15, BR-16, DD-13, DD-14, DD-24, DD-37,
/// DD-40, DD-43, DD-45).
/// </summary>
/// <remarks>
/// <para>
/// Her işlem aktörü depodan yeniden yükler, izni ve sahipliği denetler, tek <c>nowUtc</c> kullanır ve tek <c>Write</c> iş biriminde tahsisi
/// (durum koşullu), <c>Delivery</c>'yi ve <c>AuditEvent</c>'i tek <c>Commit</c> ile yazar. Görev üstlenme ve teslim alma öncesinde
/// <see cref="ExpirationService"/> aynı <c>nowUtc</c> ile kendi transaction'ında çalışır (DD-24); süresi dolmuş tahsis <c>Expired</c> olur ve
/// işlem reddedilir. <c>PickedUp</c> ve sonrasında otomatik <c>Expired</c> yoktur.
/// </para>
/// <para>
/// <b>Kronoloji (DD-45, P-8):</b> teslimat zamanları yalnızca <c>TimeProvider</c>'dan gelir; yeni olay bir önceki olaydan önce olamaz
/// (eşitlik kabul), ihlal <c>InvalidState</c> ile reddedilir. Tahsis ve teslimat kaydı uyumsuzsa işlem reddedilir; eksik olay uydurulmaz.
/// <b>R-11:</b> <c>Assigned</c> durumunda fiziksel alım <c>PickedUp</c> olarak kaydedilmeden süre dolarsa tahsis <c>Expired</c> olur ve miktar
/// stoğa döner; bu ilk sürüm sınırlamasıdır, gerçek kullanım öncesi ek doğrulama gerekir.
/// </para>
/// </remarks>
public sealed class DeliveryService
{
    private const string ClaimDenied = "Teslimat görevi üstlenme yetkiniz yok.";
    private const string PickUpDenied = "Teslim alma bildirme yetkiniz yok.";
    private const string DropOffDenied = "Teslim etme bildirme yetkiniz yok.";
    private const string ConfirmDenied = "Teslim onaylama yetkiniz yok.";
    private const string NotAssignedMessage = "Bu teslimat size atanmamış.";
    private const string NotOwnerMessage = "Bu teslimat sizin kurumunuzun talebine ait değil.";

    private readonly AllocationWorkflowRunner _runner;

    public DeliveryService(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider, ExpirationService expirationService)
    {
        _runner = new AllocationWorkflowRunner(uowFactory, timeProvider, expirationService);
    }

    /// <summary>
    /// Volunteer, <c>Accepted</c> tahsise bağlı ve gönüllüsü olmayan teslimatı üstlenir: gönüllü ve atama zamanı yazılır, tahsis <c>Assigned</c>
    /// olur (FR-19). Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>NotFound</c>, <c>Expired</c>, <c>InvalidState</c>,
    /// <c>Conflict</c>, <c>StoreBusy</c>.
    /// </summary>
    public OperationResult ClaimTask(int actorId, int allocationId) =>
        ToResult(_runner.Run(
            actorId,
            allocationId,
            Permission.ClaimDeliveryTask,
            ClaimDenied,
            expireFirst: true,
            (_, _) => null,
            (_, context, _) =>
                AllocationWorkflowRunner.RequireStatus(context.Allocation, AllocationStatus.Accepted)
                ?? AllocationWorkflowRunner.RequireDelivery(context.Delivery, d => d.VolunteerId is null && d.AssignedAt is null),
            (unitOfWork, actor, context, nowUtc) => Apply(
                unitOfWork, actor, context, nowUtc, context.Allocation.Assign, AuditActions.Assign, "Gönüllü görevi üstlendi",
                delivery => delivery.AssignVolunteer(actor.Id, nowUtc))));

    /// <summary>
    /// Atanmış gönüllü fiziksel teslim aldığını bildirir: tahsis <c>PickedUp</c> olur (FR-20). Hata kodları: <c>PermissionDenied</c>,
    /// <c>InactiveUser</c>, <c>NotFound</c>, <c>NotOwner</c> (atanmış gönüllü değil), <c>Expired</c>, <c>InvalidState</c> (durum, kayıt veya
    /// zaman sırası), <c>Conflict</c>, <c>StoreBusy</c>.
    /// </summary>
    public OperationResult ReportPickedUp(int actorId, int allocationId) =>
        ToResult(_runner.Run(
            actorId,
            allocationId,
            Permission.ReportPickedUp,
            PickUpDenied,
            expireFirst: true,
            AssignedVolunteer,
            (_, context, nowUtc) =>
                AllocationWorkflowRunner.RequireStatus(context.Allocation, AllocationStatus.Assigned)
                ?? AllocationWorkflowRunner.RequireDelivery(context.Delivery, d => d.AssignedAt is not null && d.PickedUpAt is null)
                ?? AllocationWorkflowRunner.RequireNotBefore(context.Delivery!.AssignedAt, nowUtc),
            (unitOfWork, actor, context, nowUtc) => Apply(
                unitOfWork, actor, context, nowUtc, context.Allocation.MarkPickedUp, AuditActions.PickUp, "Teslim alma kaydedildi",
                delivery => delivery.RecordPickUp(nowUtc))));

    /// <summary>
    /// Atanmış gönüllü kuruma ulaştırdığını bildirir: tahsis <c>AwaitingConfirmation</c> olur (FR-21). Süre aşımı uygulanmaz (<c>PickedUp</c>
    /// sonrası). Hata kodları <see cref="ReportPickedUp"/> ile aynıdır (<c>Expired</c> hariç değil: terminal <c>Expired</c> durumu bildirilir).
    /// </summary>
    public OperationResult ReportDroppedOff(int actorId, int allocationId) =>
        ToResult(_runner.Run(
            actorId,
            allocationId,
            Permission.ReportDroppedOff,
            DropOffDenied,
            expireFirst: false,
            AssignedVolunteer,
            (_, context, nowUtc) =>
                AllocationWorkflowRunner.RequireStatus(context.Allocation, AllocationStatus.PickedUp)
                ?? AllocationWorkflowRunner.RequireDelivery(context.Delivery, d => d.PickedUpAt is not null && d.DropOffAt is null)
                ?? AllocationWorkflowRunner.RequireNotBefore(context.Delivery!.PickedUpAt, nowUtc),
            (unitOfWork, actor, context, nowUtc) => Apply(
                unitOfWork, actor, context, nowUtc, context.Allocation.MarkDroppedOff, AuditActions.DropOff, "Teslim etme kaydedildi",
                delivery => delivery.RecordDropOff(nowUtc))));

    /// <summary>
    /// Talebin sahibi Recipient teslimi onaylar: tahsis <c>Delivered</c> olur, onay zamanı yazılır ve talep tamamen karşılandıysa (karşılanmamış
    /// = 0) aynı transaction'da kapanır ve ayrı bir <c>CloseNeedRequest</c> olayı yazılır (FR-22, DD-14). Admin Recipient adına onaylayamaz
    /// (DD-15). Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>NotFound</c>, <c>NotOwner</c>, <c>InvalidState</c>,
    /// <c>Conflict</c>, <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="QuantityInvariantException">Onaydan sonra talep miktarı değişmezi bozuluyorsa; hiçbir kayıt yazılmaz.</exception>
    public OperationResult<DeliveryConfirmationResult> ConfirmDelivery(int actorId, int allocationId) =>
        _runner.Run(
            actorId,
            allocationId,
            Permission.ConfirmDelivery,
            ConfirmDenied,
            expireFirst: false,
            (actor, context) => context.Need.RecipientId == actor.Id ? null : new BusinessError(BusinessErrorCode.NotOwner, NotOwnerMessage),
            (_, context, nowUtc) =>
                AllocationWorkflowRunner.RequireStatus(context.Allocation, AllocationStatus.AwaitingConfirmation)
                ?? AllocationWorkflowRunner.RequireDelivery(context.Delivery, d => d.DropOffAt is not null && d.ConfirmedAt is null)
                ?? AllocationWorkflowRunner.RequireNotBefore(context.Delivery!.DropOffAt, nowUtc),
            (unitOfWork, actor, context, nowUtc) =>
            {
                var result = Apply(
                    unitOfWork, actor, context, nowUtc, context.Allocation.Confirm, AuditActions.Confirm, "Teslim onaylandı",
                    delivery => delivery.RecordConfirmation(nowUtc));
                if (!result.IsSuccess)
                {
                    return OperationResult<DeliveryConfirmationResult>.Failure(result.Error!);
                }

                return OperationResult<DeliveryConfirmationResult>.Success(
                    new DeliveryConfirmationResult(CloseNeedIfFulfilled(unitOfWork, actor, context, nowUtc)));
            });

    private static OperationResult<bool> Apply(
        IUnitOfWork unitOfWork,
        User actor,
        AllocationContext context,
        DateTime nowUtc,
        Action transition,
        string action,
        string description,
        Action<Delivery> updateDelivery)
    {
        var allocation = context.Allocation;
        if (!AllocationWorkflowRunner.TryTransition(unitOfWork, allocation, transition))
        {
            return OperationResult<bool>.Failure(AllocationWorkflowRunner.Conflict());
        }

        var delivery = context.Delivery!;
        updateDelivery(delivery);
        unitOfWork.Deliveries.Update(delivery);
        unitOfWork.AuditEvents.Add(AllocationWorkflowRunner.AllocationEvent(
            allocation, action, actor, nowUtc,
            $"{description} (tahsis: {allocation.Id}, kalem: {allocation.DonationItemId}, talep: {allocation.NeedRequestId}, teslimat: {delivery.Id})."));
        return OperationResult<bool>.Success(true);
    }

    /// <summary>
    /// DD-14: onaylanmış teslimler talebi tamamen karşıladıysa (karşılanmamış = 0) talebi kapatır ve ayrı <c>CloseNeedRequest</c> olayı yazar.
    /// Hesap, iş biriminin kendi yazımını (yeni <c>Delivered</c> durumunu) okuyan tahsis listesiyle <see cref="QuantityLedger"/> ile yapılır.
    /// </summary>
    private static bool CloseNeedIfFulfilled(IUnitOfWork unitOfWork, User actor, AllocationContext context, DateTime nowUtc)
    {
        var need = context.Need;
        if (need.Status != NeedRequestStatus.Open)
        {
            return false;
        }

        // Aynı iş birimi kendi yazımlarını okur: yeni Delivered durumu bu listede zaten bulunur.
        var entries = unitOfWork.Allocations.GetByNeedRequest(need.Id).Select(AllocationEntry.From).ToList();
        var quantities = QuantityLedger.ForNeed(need.Id, need.RequestedQuantity, entries);
        QuantityLedger.EnsureConsistent(quantities);

        if (quantities.Unmet != 0)
        {
            return false;
        }

        need.Close();
        unitOfWork.NeedRequests.Update(need);
        unitOfWork.AuditEvents.Add(AuditEventFactory.Create(
            AuditEntityTypes.NeedRequest,
            need.Id,
            AuditActions.CloseNeedRequest,
            actor.Id,
            nowUtc,
            $"Talep teslim onayıyla tamamen karşılandı ve kapandı (talep: {need.Id}, tahsis: {context.Allocation.Id})."));
        return true;
    }

    private static BusinessError? AssignedVolunteer(User actor, AllocationContext context) =>
        context.Delivery?.VolunteerId == actor.Id ? null : new BusinessError(BusinessErrorCode.NotOwner, NotAssignedMessage);

    private static OperationResult ToResult(OperationResult<bool> result) =>
        result.IsSuccess ? OperationResult.Success() : OperationResult.Failure(result.Error!);
}
