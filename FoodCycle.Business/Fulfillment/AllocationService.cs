using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.Fulfillment;

/// <summary>
/// Önerinin kabulü, reddi, Admin iptali, teslimat sorunu kaydı ve başarısız teslimatın kapatılması (FR-15…FR-17, FR-23, FR-28, BR-10…BR-12,
/// BR-15, BR-16, DD-02, DD-13, DD-15, DD-24, DD-39, DD-40, DD-42 P-5/P-6, DD-45).
/// </summary>
/// <remarks>
/// <para>
/// Her işlem aktörü depodan yeniden yükler (aktiflik, <see cref="Permission"/> ve gerekirse sahiplik), tek <c>nowUtc</c> kullanır ve tek
/// <c>Write</c> iş biriminde, tahsis/teslimat değişikliğini ve <c>AuditEvent</c> kaydını tek <c>Commit</c> ile yazar. Kabulde, önce
/// <see cref="ExpirationService"/> aynı <c>nowUtc</c> ile kendi transaction'ında çalışır; süresi dolmuş öneri <c>Expired</c> olur ve kabul
/// reddedilir. Yalnızca <see cref="Allocation"/> durum makinesindeki geçişler kullanılır; yeni durum, geçiş veya izin yoktur.
/// </para>
/// <para>
/// <b>Reddetme:</b> DD-24'ün süre aşımı çağrı noktaları arasında olmadığından (kabul, görev üstlenme, teslim alma) <c>RejectProposal</c>
/// süre aşımı adımı çalıştırmaz; süresi dolmuş ama işlenmemiş bir öneri reddedilirse tahsis <c>Rejected</c> olur ve P-4 gereği ikili yeniden
/// önerilmez. <b>Başarısız teslimat (DD-39):</b> <c>DeliveryFailed</c> miktarı stoğa döndürmez ve talebi karşılamaz; <c>Delivery</c> kaydı
/// ve zamanları değişmez, <c>ConfirmedAt</c> doldurulmaz. <b>Sorun kaydı (P-5):</b> yalnızca denetim kaydı yazar; tahsis, miktar ve
/// teslimat değişmez. Yöneticinin yazdığı serbest metin (gerekçe, açıklama, bilgi kaynağı) denetim kaydına olduğu gibi yazılır ve
/// yazılım tarafından doğrulanmaz.
/// </para>
/// </remarks>
public sealed class AllocationService
{
    private const string AcceptDenied = "Öneriyi kabul etme yetkiniz yok.";
    private const string RejectDenied = "Öneriyi reddetme yetkiniz yok.";
    private const string CancelDenied = "Tahsisi iptal etme yetkiniz yok.";
    private const string ProblemDenied = "Teslimat sorunu kaydetme yetkiniz yok.";
    private const string CloseDenied = "Teslimatı tamamlanamadı olarak kapatma yetkiniz yok.";
    private const string NotOwnerMessage = "Bu öneri sizin kurumunuzun talebine ait değil.";

    private static readonly AllocationStatus[] CancellableStatuses =
        [AllocationStatus.Proposed, AllocationStatus.Accepted, AllocationStatus.Assigned];

    private static readonly AllocationStatus[] StuckStatuses =
        [AllocationStatus.PickedUp, AllocationStatus.AwaitingConfirmation];

    private readonly AllocationWorkflowRunner _runner;

    public AllocationService(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider, ExpirationService expirationService)
    {
        _runner = new AllocationWorkflowRunner(uowFactory, timeProvider, expirationService);
    }

    /// <summary>
    /// Talebin sahibi Recipient kendi <c>Proposed</c> önerisini kabul eder: tahsis <c>Accepted</c> olur ve gönüllüsüz bir <c>Delivery</c>
    /// oluşturulur (DD-13). Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>NotFound</c>, <c>NotOwner</c>, <c>Expired</c>
    /// (süresi dolmuş; <c>Expired</c> geçişi kalır), <c>InvalidState</c>, <c>Conflict</c>, <c>StoreBusy</c>.
    /// </summary>
    public OperationResult AcceptProposal(int actorId, int allocationId) =>
        ToResult(_runner.Run(
            actorId,
            allocationId,
            Permission.AcceptProposal,
            AcceptDenied,
            expireFirst: true,
            RecipientOwnsNeed,
            (_, context, _) =>
                AllocationWorkflowRunner.RequireStatus(context.Allocation, AllocationStatus.Proposed)
                ?? (context.Delivery is not null
                    ? new BusinessError(BusinessErrorCode.InvalidState, "Bu öneri için zaten bir teslimat kaydı var; işlem yapılamadı.")
                    : null),
            (unitOfWork, actor, context, nowUtc) =>
            {
                var allocation = context.Allocation;
                if (!AllocationWorkflowRunner.TryTransition(unitOfWork, allocation, allocation.Accept))
                {
                    return OperationResult<bool>.Failure(AllocationWorkflowRunner.Conflict());
                }

                // Delivery, kabulle aynı transaction'da ve gönüllüsüz oluşturulur (DD-13); kaydedilmemiş (Id = 0) örnek verilir.
                var delivery = unitOfWork.Deliveries.Add(new Delivery(allocation.Id));
                unitOfWork.AuditEvents.Add(AllocationWorkflowRunner.AllocationEvent(
                    allocation, AuditActions.Accept, actor, nowUtc,
                    $"Öneri kabul edildi ({Ids(allocation)}, teslimat: {delivery.Id})."));
                return OperationResult<bool>.Success(true);
            }));

    /// <summary>
    /// Talebin sahibi Recipient kendi <c>Proposed</c> önerisini reddeder: tahsis <c>Rejected</c> olur ve rezervasyon düşer; aynı kalem–talep
    /// ikilisi yeniden önerilmez (DD-44, P-4). Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>NotFound</c>, <c>NotOwner</c>,
    /// <c>InvalidState</c>, <c>Expired</c>, <c>Conflict</c>, <c>StoreBusy</c>.
    /// </summary>
    public OperationResult RejectProposal(int actorId, int allocationId) =>
        ToResult(_runner.Run(
            actorId,
            allocationId,
            Permission.RejectProposal,
            RejectDenied,
            expireFirst: false,
            RecipientOwnsNeed,
            (_, context, _) => AllocationWorkflowRunner.RequireStatus(context.Allocation, AllocationStatus.Proposed),
            (unitOfWork, actor, context, nowUtc) =>
            {
                var allocation = context.Allocation;
                if (!AllocationWorkflowRunner.TryTransition(unitOfWork, allocation, allocation.Reject))
                {
                    return OperationResult<bool>.Failure(AllocationWorkflowRunner.Conflict());
                }

                unitOfWork.AuditEvents.Add(AllocationWorkflowRunner.AllocationEvent(
                    allocation, AuditActions.Reject, actor, nowUtc, $"Öneri reddedildi ({Ids(allocation)})."));
                return OperationResult<bool>.Success(true);
            }));

    /// <summary>
    /// Admin <c>Proposed</c>, <c>Accepted</c> veya <c>Assigned</c> tahsisi boş olmayan bir gerekçeyle iptal eder (DD-02); gerekçe denetim
    /// kaydına yazılır. <c>PickedUp</c> ve sonrasında iptal yoktur. Teslimat kaydı değişmez. Hata kodları: <c>PermissionDenied</c>,
    /// <c>InactiveUser</c>, <c>NotFound</c>, <c>Validation</c> (gerekçe), <c>InvalidState</c>, <c>Expired</c>, <c>Conflict</c>, <c>StoreBusy</c>.
    /// </summary>
    public OperationResult CancelAllocation(int actorId, int allocationId, string? reason)
    {
        var normalized = string.Empty;
        return ToResult(_runner.Run(
            actorId,
            allocationId,
            Permission.CancelAllocation,
            CancelDenied,
            expireFirst: false,
            (_, _) => null,
            (_, context, _) =>
                FreeText.TryNormalize(reason, "Reason", "Gerekçe", FreeText.MaxReasonLength, required: true, out normalized)
                ?? AllocationWorkflowRunner.RequireStatus(context.Allocation, CancellableStatuses),
            (unitOfWork, actor, context, nowUtc) =>
            {
                var allocation = context.Allocation;
                var previous = allocation.Status;
                if (!AllocationWorkflowRunner.TryTransition(unitOfWork, allocation, allocation.Cancel))
                {
                    return OperationResult<bool>.Failure(AllocationWorkflowRunner.Conflict());
                }

                unitOfWork.AuditEvents.Add(AllocationWorkflowRunner.AllocationEvent(
                    allocation, AuditActions.Cancel, actor, nowUtc,
                    $"Tahsis iptal edildi ({Ids(allocation)}, önceki durum: {previous}). Gerekçe: {normalized}"));
                return OperationResult<bool>.Success(true);
            }));
    }

    /// <summary>
    /// Admin, <c>PickedUp</c> veya <c>AwaitingConfirmation</c> durumundaki tahsis için bir sorun kaydı girer (UC-19, P-5). Yalnızca
    /// <c>ReportDeliveryProblem</c> denetim kaydı yazar; tahsisin durumu, miktar hesapları ve <c>Delivery</c> değişmez. Hata kodları:
    /// <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>NotFound</c>, <c>Validation</c> (açıklama), <c>InvalidState</c>, <c>StoreBusy</c>.
    /// </summary>
    public OperationResult ReportDeliveryProblem(int actorId, int allocationId, string? description)
    {
        var normalized = string.Empty;
        return ToResult(_runner.Run(
            actorId,
            allocationId,
            Permission.CloseFailedDelivery,
            ProblemDenied,
            expireFirst: false,
            (_, _) => null,
            (_, context, _) =>
                FreeText.TryNormalize(description, "Description", "Sorun açıklaması", FreeText.MaxReasonLength, required: true, out normalized)
                ?? AllocationWorkflowRunner.RequireStatus(context.Allocation, StuckStatuses),
            (unitOfWork, actor, context, nowUtc) =>
            {
                unitOfWork.AuditEvents.Add(AllocationWorkflowRunner.AllocationEvent(
                    context.Allocation, AuditActions.ReportDeliveryProblem, actor, nowUtc,
                    $"Teslimat sorunu kaydedildi ({Ids(context.Allocation)}, durum: {context.Allocation.Status}). Açıklama: {normalized}"));
                return OperationResult<bool>.Success(true);
            }));
    }

    /// <summary>
    /// Admin, <c>PickedUp</c> veya <c>AwaitingConfirmation</c> durumundaki tahsisi <c>DeliveryFailed</c> olarak kapatır (UC-18, DD-39). Gerekçe
    /// zorunludur. <c>AwaitingConfirmation</c> için ayrıca kurumun teslim almadığını bildirdiğine ilişkin açık onay
    /// (<paramref name="recipientReportedNotReceived"/>) ve bu bilginin kaynağı zorunludur; üçü de denetim kaydına yazılır (P-6). Beyanın
    /// gerçekliği doğrulanmaz. Miktar stoğa dönmez, talep karşılanmış sayılmaz, <c>Delivery</c> değişmez. Hata kodları: <c>PermissionDenied</c>,
    /// <c>InactiveUser</c>, <c>NotFound</c>, <c>Validation</c>, <c>InvalidState</c>, <c>Conflict</c>, <c>StoreBusy</c>.
    /// </summary>
    public OperationResult CloseFailedDelivery(
        int actorId,
        int allocationId,
        string? reason,
        bool recipientReportedNotReceived = false,
        string? informationSource = null)
    {
        string normalizedReason = string.Empty, normalizedSource = string.Empty;
        return ToResult(_runner.Run(
            actorId,
            allocationId,
            Permission.CloseFailedDelivery,
            CloseDenied,
            expireFirst: false,
            (_, _) => null,
            (_, context, _) =>
            {
                if (AllocationWorkflowRunner.RequireStatus(context.Allocation, StuckStatuses) is { } statusError)
                {
                    return statusError;
                }

                var errors = new List<ValidationError>();
                Collect(FreeText.TryNormalize(reason, "Reason", "Gerekçe", FreeText.MaxReasonLength, required: true, out normalizedReason), errors);

                var awaiting = context.Allocation.Status == AllocationStatus.AwaitingConfirmation;
                Collect(
                    FreeText.TryNormalize(informationSource, "InformationSource", "Bilgi kaynağı", FreeText.MaxSourceLength, required: awaiting, out normalizedSource),
                    errors);
                if (awaiting && !recipientReportedNotReceived)
                {
                    errors.Add(new ValidationError(
                        "RecipientReportedNotReceived",
                        "Kurumun teslim almadığını bildirdiği açıkça onaylanmalıdır."));
                }

                return errors.Count == 0
                    ? null
                    : new BusinessError(BusinessErrorCode.Validation, "Girilen bilgiler geçersiz. Lütfen işaretli alanları düzeltin.", errors);
            },
            (unitOfWork, actor, context, nowUtc) =>
            {
                var allocation = context.Allocation;
                var previous = allocation.Status;
                if (!AllocationWorkflowRunner.TryTransition(unitOfWork, allocation, allocation.FailDelivery))
                {
                    return OperationResult<bool>.Failure(AllocationWorkflowRunner.Conflict());
                }

                var description = $"Teslimat tamamlanamadı olarak kapatıldı ({Ids(allocation)}, önceki durum: {previous}). Gerekçe: {normalizedReason}";
                if (previous == AllocationStatus.AwaitingConfirmation)
                {
                    description += " Kurum teslim almadığını bildirdi: evet.";
                }

                if (normalizedSource.Length > 0)
                {
                    description += $" Bilgi kaynağı: {normalizedSource}";
                }

                unitOfWork.AuditEvents.Add(AllocationWorkflowRunner.AllocationEvent(
                    allocation, AuditActions.CloseFailedDelivery, actor, nowUtc, description));
                return OperationResult<bool>.Success(true);
            }));
    }

    private static BusinessError? RecipientOwnsNeed(User actor, AllocationContext context) =>
        context.Need.RecipientId == actor.Id ? null : new BusinessError(BusinessErrorCode.NotOwner, NotOwnerMessage);

    private static string Ids(Allocation allocation) =>
        $"tahsis: {allocation.Id}, kalem: {allocation.DonationItemId}, talep: {allocation.NeedRequestId}";

    private static void Collect(BusinessError? error, List<ValidationError> errors)
    {
        if (error is not null)
        {
            errors.AddRange(error.FieldErrors);
        }
    }

    private static OperationResult ToResult(OperationResult<bool> result) =>
        result.IsSuccess ? OperationResult.Success() : OperationResult.Failure(result.Error!);
}
