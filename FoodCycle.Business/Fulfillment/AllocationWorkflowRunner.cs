using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;

namespace FoodCycle.Business.Fulfillment;

/// <summary>Bir tahsisin, işlemin dayandığı kayıtlarla birlikte güncel görünümü. Nesneler iş birimi içinde yeniden kurulmuş kopyalardır.</summary>
internal sealed record AllocationContext(Allocation Allocation, NeedRequest Need, Delivery? Delivery);

/// <summary>
/// Tahsis ve teslimat iş akışlarının ortak çatısı (FR-15…FR-23, FR-28, DD-24, DD-40, DD-41, DD-43, DD-45): tek <c>nowUtc</c>, aktörün
/// her işlemde depodan yeniden yüklenmesi, izin ve sahiplik denetimi, gerektiğinde süre aşımı adımı ve tek <c>Write</c> iş biriminde
/// uygulama. Kural ve yazım ayrıntıları servislerdedir; bu sınıf yalnızca sırayı ve hata çevirisini sağlar.
/// </summary>
/// <remarks>
/// <para>
/// <b>Sıra:</b> (1) isteğin tek <c>nowUtc</c> değeri <c>TimeProvider</c>'dan alınır; (2) süre aşımı gerektiren işlemlerde (kabul, görev
/// üstlenme, teslim alma) yetki ve sahiplik <c>Read</c> iş biriminde denetlenir (yetkisiz kullanıcı süre aşımını tetikleyemesin) ve
/// <see cref="ExpirationService"/> aynı <c>nowUtc</c> ile kendi transaction'ında çalışır; başarısızsa işlem başlamaz, tahsis bu adımda
/// <c>Expired</c> olduysa işlem reddedilir ve <c>Expired</c> geçişi kalır (AT-09); (3) tek <c>Write</c> iş biriminde aktör ve tahsis yeniden
/// yüklenip yeniden denetlenir, ön koşullar kontrol edilir, değişiklik ve olaylar yazılır ve tek <c>Commit</c> yapılır.
/// </para>
/// <para>
/// Hata veya reddedilen işlemde <c>Commit</c> yapılmaz; iş birimi atıldığında hiçbir kayıt kalıcı olmaz. Durum koşullu güncelleme
/// (<c>TryUpdate</c>) reddedilirse işlem başarı sayılmaz (<c>Conflict</c>).
/// </para>
/// </remarks>
internal sealed class AllocationWorkflowRunner
{
    private const string NotFoundMessage = "Tahsis bulunamadı.";
    private const string ExpiredMessage = "Tahsisin süresi dolmuştur; işlem yapılamaz.";
    private const string InvalidStateMessage = "Bu işlem tahsisin mevcut durumunda yapılamaz.";
    private const string InconsistentMessage = "Teslimat kaydı tahsisin durumuyla uyumlu değil; işlem yapılamadı.";
    private const string ConflictMessage = "Tahsis başka bir işlemle değişti; işlem artık geçerli değil. Lütfen yenileyip yeniden deneyin.";
    private const string ChronologyMessage = "İşlem zamanı, önceki teslimat kaydının zamanından önce olamaz.";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ExpirationService _expirationService;

    public AllocationWorkflowRunner(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider, ExpirationService expirationService)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(expirationService);

        _unitOfWorkFactory = uowFactory;
        _timeProvider = timeProvider;
        _expirationService = expirationService;
    }

    /// <param name="checkOwnership">Kayıt sahipliği; hata yoksa <c>null</c>. Yazma yapmaz.</param>
    /// <param name="checkPreconditions">Durum, teslimat tutarlılığı, kronoloji ve girdi denetimi; hata yoksa <c>null</c>. Yazma yapmaz.</param>
    /// <param name="apply">Tahsis, teslimat ve olay yazımları; başarısızsa <c>Commit</c> yapılmaz.</param>
    public OperationResult<T> Run<T>(
        int actorId,
        int allocationId,
        Permission permission,
        string deniedMessage,
        bool expireFirst,
        Func<User, AllocationContext, BusinessError?> checkOwnership,
        Func<User, AllocationContext, DateTime, BusinessError?> checkPreconditions,
        Func<IUnitOfWork, User, AllocationContext, DateTime, OperationResult<T>> apply)
        where T : notnull
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            if (expireFirst)
            {
                using (var readUnitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read))
                {
                    var early = Authorize(readUnitOfWork, actorId, allocationId, permission, deniedMessage, checkOwnership);
                    if (early.Error is not null)
                    {
                        return OperationResult<T>.Failure(early.Error);
                    }
                }

                var expiration = _expirationService.ExpireIfOverdue(actorId, allocationId, nowUtc);
                if (!expiration.IsSuccess)
                {
                    return OperationResult<T>.Failure(expiration.Error!);
                }

                if (expiration.Value.Expired.Count > 0)
                {
                    return OperationResult<T>.Failure(BusinessErrorCode.Expired, ExpiredMessage);
                }
            }

            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Write);

            var authorized = Authorize(unitOfWork, actorId, allocationId, permission, deniedMessage, checkOwnership);
            if (authorized.Error is not null)
            {
                return OperationResult<T>.Failure(authorized.Error);
            }

            if (checkPreconditions(authorized.Actor!, authorized.Context!, nowUtc) is { } preconditionError)
            {
                return OperationResult<T>.Failure(preconditionError);
            }

            var result = apply(unitOfWork, authorized.Actor!, authorized.Context!, nowUtc);
            if (!result.IsSuccess)
            {
                return result;
            }

            unitOfWork.Commit();
            return result;
        }
        catch (StoreBusyException)
        {
            return OperationResult<T>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>Beklenen durumdan geçişi uygular ve durum koşullu yazar; saklanan durum değişmişse <c>false</c> döner (hiçbir şey yazılmaz).</summary>
    public static bool TryTransition(IUnitOfWork unitOfWork, Allocation allocation, Action transition)
    {
        var expected = allocation.Status;
        transition();
        return unitOfWork.Allocations.TryUpdate(allocation, expected);
    }

    public static BusinessError Conflict() => new(BusinessErrorCode.Conflict, ConflictMessage);

    /// <summary>Tahsis izinli durumlardan birinde değilse hata: <c>Expired</c> durumu <c>Expired</c>, diğerleri <c>InvalidState</c> olarak bildirilir.</summary>
    public static BusinessError? RequireStatus(Allocation allocation, params AllocationStatus[] allowed) =>
        allowed.Contains(allocation.Status)
            ? null
            : allocation.Status == AllocationStatus.Expired
                ? new BusinessError(BusinessErrorCode.Expired, ExpiredMessage)
                : new BusinessError(BusinessErrorCode.InvalidState, InvalidStateMessage);

    /// <summary>Teslimat kaydı tahsisin durumuyla uyumsuzsa (eksik kayıt veya beklenmeyen alan durumu) hata; kayıt onarılmaz veya uydurulmaz (DD-45).</summary>
    public static BusinessError? RequireDelivery(Delivery? delivery, Func<Delivery, bool> isConsistent) =>
        delivery is not null && isConsistent(delivery)
            ? null
            : new BusinessError(BusinessErrorCode.InvalidState, InconsistentMessage);

    /// <summary>P-8 (DD-45): yeni olay zamanı bir önceki olayın zamanından erken olamaz; eşitlik kabul edilir.</summary>
    public static BusinessError? RequireNotBefore(DateTime? previousEventUtc, DateTime nowUtc) =>
        previousEventUtc is { } previous && nowUtc >= previous
            ? null
            : new BusinessError(BusinessErrorCode.InvalidState, previousEventUtc is null ? InconsistentMessage : ChronologyMessage);

    public static AuditEvent AllocationEvent(Allocation allocation, string action, User actor, DateTime nowUtc, string description) =>
        AuditEventFactory.Create(AuditEntityTypes.Allocation, allocation.Id, action, actor.Id, nowUtc, description);

    private (BusinessError? Error, User? Actor, AllocationContext? Context) Authorize(
        IUnitOfWork unitOfWork,
        int actorId,
        int allocationId,
        Permission permission,
        string deniedMessage,
        Func<User, AllocationContext, BusinessError?> checkOwnership)
    {
        var actor = unitOfWork.Users.GetById(actorId);
        if (ActorAuthorization.Check(actor, permission, deniedMessage) is { } actorError)
        {
            return (actorError, null, null);
        }

        var allocation = unitOfWork.Allocations.GetById(allocationId);
        if (allocation is null)
        {
            return (new BusinessError(BusinessErrorCode.NotFound, NotFoundMessage), null, null);
        }

        // Kalıcı bir tahsisin talebi her zaman vardır; yoksa veri bütünlüğü bozuktur ve istisna doğaldır (kullanıcıya teknik ayrıntı gösterilmez).
        var need = unitOfWork.NeedRequests.GetById(allocation.NeedRequestId)
            ?? throw new InvalidOperationException($"{allocation.Id} kimlikli tahsisin talebi bulunamadı; veri bütünlüğü bozuk.");
        var context = new AllocationContext(allocation, need, unitOfWork.Deliveries.GetByAllocationId(allocation.Id));

        return checkOwnership(actor!, context) is { } ownershipError
            ? (ownershipError, null, null)
            : (null, actor, context);
    }
}
