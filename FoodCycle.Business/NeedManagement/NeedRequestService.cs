using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Fulfillment;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.NeedManagement;

/// <summary>
/// İhtiyaç talebi oluşturma, listeleme ve ayrıntı görüntüleme (FR-09, FR-10, BR-01, BR-08, BR-15, DD-06, DD-35, DD-39, DD-41, DD-42).
/// </summary>
/// <remarks>
/// <para>
/// Aktör her işlemde kendi iş birimi içinde yeniden yüklenir; yetki yalnızca yüklenen kullanıcıdan (aktiflik ve
/// <see cref="Permission"/>) çıkarılır. Oluşturma tek <c>Write</c> iş biriminde yapılır: talep ve <c>Create</c> denetim olayı tek
/// <c>Commit</c> ile kalıcılaşır; reddedilen işlem hiçbir şey yazmaz. Listeleme ve ayrıntı <c>Read</c> iş birimi kullanır ve hiçbir
/// şey yazmaz (NFR-12). Her işlem saati bir kez okur.
/// </para>
/// <para>
/// Talep <see cref="NeedRequest.Validate"/> ile doğrulanır; ayrıca <c>nowUtc &gt;= RequiredBy</c> olan talep reddedilir (P-2). Miktarlar
/// <see cref="QuantityLedger"/> ile hesaplanır. Kayıtlı talep düzenlenemez ve silinemez (P-3). Talebin kapanması (DD-14) teslim onayı
/// işleminin parçasıdır (F3-7); kullanıcıya açık bir elle kapatma işlevi tanımlı değildir ve bu serviste yoktur.
/// </para>
/// </remarks>
public sealed class NeedRequestService
{
    private const string CreateDeniedMessage = "İhtiyaç talebi oluşturma yetkiniz yok.";
    private const string ViewDeniedMessage = "İhtiyaç taleplerini görüntüleme yetkiniz yok.";
    private const string NotFoundMessage = "İhtiyaç talebi bulunamadı.";
    private const string NotOwnerMessage = "Bu ihtiyaç talebi size ait değil.";
    private const string ValidationMessage = "İhtiyaç talebi bilgileri geçersiz. Lütfen işaretli alanları düzeltin.";
    private const string RequiredByElapsedMessage = "Gerekli tarih gelecekte olmalıdır.";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly TimeProvider _timeProvider;

    public NeedRequestService(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _unitOfWorkFactory = uowFactory;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Aktörün (Recipient) ihtiyaç talebini oluşturur. Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>Validation</c>
    /// (alan bazlı; <c>RequiredBy</c> geçmiş veya tam şu an ise de), <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> null ise.</exception>
    public OperationResult<NeedRequestView> CreateNeedRequest(int actorId, NeedRequestInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Write);

            var actor = unitOfWork.Users.GetById(actorId);
            if (ActorAuthorization.Check(actor, Permission.CreateNeedRequest, CreateDeniedMessage) is { } actorError)
            {
                return OperationResult<NeedRequestView>.Failure(actorError);
            }

            var draft = BuildDraft(actor!.Id, input, nowUtc);
            var errors = Validate(draft, nowUtc);
            if (errors.Count > 0)
            {
                return OperationResult<NeedRequestView>.Failure(BusinessErrorCode.Validation, ValidationMessage, errors);
            }

            // Kalıcı kimlik yalnızca Add'den dönen örnekte vardır; denetim olayı bu kimlikle üretilir.
            var saved = unitOfWork.NeedRequests.Add(draft);
            var view = BuildView(saved, []);
            unitOfWork.AuditEvents.Add(AuditEventFactory.Create(
                AuditEntityTypes.NeedRequest,
                saved.Id,
                AuditActions.Create,
                actor.Id,
                nowUtc,
                "İhtiyaç talebi oluşturuldu."));
            unitOfWork.Commit();

            return OperationResult<NeedRequestView>.Success(view);
        }
        catch (StoreBusyException)
        {
            return OperationResult<NeedRequestView>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>
    /// İhtiyaç taleplerini kimlik sırasıyla listeler: <see cref="Permission.ViewAllRecords"/> (Admin) bütün talepleri, Recipient
    /// yalnızca kendi taleplerini görür (kapalı talepler dahil). Salt okunurdur. Hata kodları: <c>PermissionDenied</c>,
    /// <c>InactiveUser</c>, <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="QuantityInvariantException">Kayıtlı veri kapasite değişmezini bozuyorsa (BR-08); teknik hatadır.</exception>
    public OperationResult<IReadOnlyList<NeedRequestView>> ListNeedRequests(int actorId)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);

            var actor = unitOfWork.Users.GetById(actorId);
            var (scopeError, scope) = ActorAuthorization.ResolveReadScope(actor, Permission.ViewOwnNeedRequests, ViewDeniedMessage);
            if (scopeError is not null)
            {
                return OperationResult<IReadOnlyList<NeedRequestView>>.Failure(scopeError);
            }

            var needs = scope == RecordScope.All
                ? unitOfWork.NeedRequests.GetAll()
                : unitOfWork.NeedRequests.GetByRecipient(actor!.Id);

            IReadOnlyList<NeedRequestView> views = needs
                .Select(need => WithAllocationLines(unitOfWork, need, nowUtc))
                .ToList()
                .AsReadOnly();

            return OperationResult<IReadOnlyList<NeedRequestView>>.Success(views);
        }
        catch (StoreBusyException)
        {
            return OperationResult<IReadOnlyList<NeedRequestView>>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>
    /// Bir talebin ayrıntısını gösterir. Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>NotFound</c>, <c>NotOwner</c>
    /// (Recipient başkasının talebini isterse), <c>StoreBusy</c>. Salt okunurdur.
    /// </summary>
    public OperationResult<NeedRequestView> GetNeedRequest(int actorId, int needRequestId)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);

            var actor = unitOfWork.Users.GetById(actorId);
            var (scopeError, scope) = ActorAuthorization.ResolveReadScope(actor, Permission.ViewOwnNeedRequests, ViewDeniedMessage);
            if (scopeError is not null)
            {
                return OperationResult<NeedRequestView>.Failure(scopeError);
            }

            var need = unitOfWork.NeedRequests.GetById(needRequestId);
            if (need is null)
            {
                return OperationResult<NeedRequestView>.Failure(BusinessErrorCode.NotFound, NotFoundMessage);
            }

            if (scope == RecordScope.Own && need.RecipientId != actor!.Id)
            {
                return OperationResult<NeedRequestView>.Failure(BusinessErrorCode.NotOwner, NotOwnerMessage);
            }

            return OperationResult<NeedRequestView>.Success(
                WithAllocationLines(unitOfWork, need, nowUtc));
        }
        catch (StoreBusyException)
        {
            return OperationResult<NeedRequestView>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    private static NeedRequest BuildDraft(int recipientId, NeedRequestInput input, DateTime nowUtc) =>
        new(recipientId, nowUtc)
        {
            Category = input.Category,
            ProductName = input.ProductName,
            RequestedQuantity = input.RequestedQuantity,
            Unit = input.Unit,
            Priority = input.Priority,
            RequiredBy = input.RequiredBy,
            AcceptedStorageCondition = input.AcceptedStorageCondition
        };

    /// <summary>FR-09 doğrulaması (<c>NeedRequest.Validate</c>) ve P-2: <c>nowUtc &gt;= RequiredBy</c> olan talep reddedilir.</summary>
    private static List<ValidationError> Validate(NeedRequest draft, DateTime nowUtc)
    {
        var errors = draft.Validate().Errors.ToList();

        // UTC olmayan değer Validate tarafından zaten reddedilir; karşılaştırma yalnızca UTC değerle yapılır, dönüştürme yoktur.
        if (draft.RequiredBy is { Kind: DateTimeKind.Utc } requiredBy && nowUtc >= requiredBy)
        {
            errors.Add(new ValidationError(nameof(NeedRequest.RequiredBy), RequiredByElapsedMessage));
        }

        return errors;
    }

    /// <summary>Miktarları <see cref="QuantityLedger"/> ile hesaplayıp görünümü kurar; kapasite değişmezi bozuksa istisna verir.</summary>
    private static NeedRequestView WithAllocationLines(IUnitOfWork unitOfWork, NeedRequest need, DateTime nowUtc)
    {
        var allocations = unitOfWork.Allocations.GetByNeedRequest(need.Id);

        // Tahsisin kalemi kayıtlı bir bağışta bulunur (yabancı anahtar); bulunamazsa veri bozuktur ve istisna doğaldır.
        DonationItem ItemOf(int itemId) =>
            unitOfWork.Donations.GetByItemId(itemId)!.Items.Single(item => item.Id == itemId);

        return BuildView(need, allocations) with
        {
            Allocations = AllocationLines.For(allocations, ItemOf, unitOfWork.AuditEvents, nowUtc)
        };
    }

    private static NeedRequestView BuildView(NeedRequest need, IReadOnlyList<Allocation> allocations)
    {
        var quantities = QuantityLedger.ForNeed(need, allocations);
        QuantityLedger.EnsureConsistent(quantities);

        // Kayıtlı talepler oluşturulurken doğrulandığından zorunlu alanlar doludur; boşsa veri bozuktur ve istisna doğaldır.
        return new NeedRequestView(
            need.Id,
            need.RecipientId,
            need.CreatedAt,
            need.Category!.Value,
            need.ProductName!,
            need.RequestedQuantity,
            need.Unit!.Value,
            need.Priority!.Value,
            need.RequiredBy!.Value,
            need.AcceptedStorageCondition!.Value,
            need.Status,
            quantities);
    }
}
