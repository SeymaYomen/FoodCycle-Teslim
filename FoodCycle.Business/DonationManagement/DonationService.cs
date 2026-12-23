using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.DonationManagement;

/// <summary>
/// Bağış oluşturma, listeleme ve ayrıntı görüntüleme (FR-05…FR-08, BR-01…BR-03, BR-14, BR-15, DD-23, DD-34, DD-39, DD-41, DD-42).
/// </summary>
/// <remarks>
/// <para>
/// Aktör her işlemde kendi iş birimi içinde yeniden yüklenir; yetki yalnızca yüklenen kullanıcıdan (aktiflik ve
/// <see cref="Permission"/>) çıkarılır. Oluşturma tek <c>Write</c> iş biriminde yapılır: bağış, kalemleri ve <c>Create</c>
/// denetim olayı tek <c>Commit</c> ile kalıcılaşır; reddedilen işlem hiçbir şey yazmaz. Listeleme ve ayrıntı <c>Read</c> iş birimi
/// kullanır ve hiçbir şey yazmaz (NFR-12). Her işlem saati bir kez okur.
/// </para>
/// <para>
/// Kalem doğrulaması Entities'teki <see cref="FoodProduct.ValidateItem"/> ile yapılır; stok <see cref="QuantityLedger"/>,
/// görünüm durumu <see cref="DonationStatusCalculator"/> ile hesaplanır. Kayıtlı bağış düzenlenemez ve silinemez (P-3).
/// </para>
/// </remarks>
public sealed class DonationService
{
    private const string CreateDeniedMessage = "Bağış oluşturma yetkiniz yok.";
    private const string ViewDeniedMessage = "Bağışları görüntüleme yetkiniz yok.";
    private const string NotFoundMessage = "Bağış bulunamadı.";
    private const string NotOwnerMessage = "Bu bağış size ait değil.";
    private const string ValidationMessage = "Bağış bilgileri geçersiz. Lütfen işaretli alanları düzeltin.";
    private const string NoItemsMessage = "Bağışta en az bir kalem bulunmalıdır.";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly TimeProvider _timeProvider;

    public DonationService(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _unitOfWorkFactory = uowFactory;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Aktörün (Donor) bir veya daha çok kalemli bağışını oluşturur. Her kalem <c>FoodProduct.ValidateItem</c> ile doğrulanır;
    /// hatalar <c>Items[i].Alan</c> biçiminde toplanır. Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>Validation</c>,
    /// <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> null ise.</exception>
    /// <exception cref="ArgumentException">Kalem listesinde null eleman varsa.</exception>
    public OperationResult<DonationView> CreateDonation(int actorId, IReadOnlyList<DonationItemInput> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Write);

            var actor = unitOfWork.Users.GetById(actorId);
            if (ActorAuthorization.Check(actor, Permission.CreateDonation, CreateDeniedMessage) is { } actorError)
            {
                return OperationResult<DonationView>.Failure(actorError);
            }

            var errors = new List<ValidationError>();
            var draft = BuildDraft(actor!.Id, items, nowUtc, errors);
            if (errors.Count > 0)
            {
                return OperationResult<DonationView>.Failure(BusinessErrorCode.Validation, ValidationMessage, errors);
            }

            // Kalıcı kimlikler yalnızca Add'den dönen örnekte vardır; denetim olayı bu kimlikle üretilir.
            var saved = unitOfWork.Donations.Add(draft);
            var view = BuildView(saved, _ => [], unitOfWork.AuditEvents, nowUtc);
            unitOfWork.AuditEvents.Add(AuditEventFactory.Create(
                AuditEntityTypes.Donation,
                saved.Id,
                AuditActions.Create,
                actor.Id,
                nowUtc,
                $"Bağış oluşturuldu (kalem sayısı: {saved.Items.Count})."));
            unitOfWork.Commit();

            return OperationResult<DonationView>.Success(view);
        }
        catch (StoreBusyException)
        {
            return OperationResult<DonationView>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>
    /// Bağışları kimlik sırasıyla listeler: <see cref="Permission.ViewAllRecords"/> (Admin) bütün bağışları, Donor yalnızca
    /// kendi bağışlarını görür. Salt okunurdur. Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="QuantityInvariantException">Kayıtlı veri stok değişmezini bozuyorsa (BR-06); teknik hatadır.</exception>
    public OperationResult<IReadOnlyList<DonationView>> ListDonations(int actorId)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);

            var actor = unitOfWork.Users.GetById(actorId);
            var (scopeError, scope) = ActorAuthorization.ResolveReadScope(actor, Permission.ViewOwnDonations, ViewDeniedMessage);
            if (scopeError is not null)
            {
                return OperationResult<IReadOnlyList<DonationView>>.Failure(scopeError);
            }

            var donations = scope == RecordScope.All
                ? unitOfWork.Donations.GetAll()
                : unitOfWork.Donations.GetByDonor(actor!.Id);

            IReadOnlyList<DonationView> views = donations
                .Select(donation => BuildView(donation, item => unitOfWork.Allocations.GetByDonationItem(item.Id), unitOfWork.AuditEvents, nowUtc))
                .ToList()
                .AsReadOnly();

            return OperationResult<IReadOnlyList<DonationView>>.Success(views);
        }
        catch (StoreBusyException)
        {
            return OperationResult<IReadOnlyList<DonationView>>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>
    /// Bir bağışın ayrıntısını ve kalemlerini gösterir. Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>NotFound</c>,
    /// <c>NotOwner</c> (Donor başkasının bağışını isterse), <c>StoreBusy</c>. Salt okunurdur.
    /// </summary>
    public OperationResult<DonationView> GetDonation(int actorId, int donationId)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);

            var actor = unitOfWork.Users.GetById(actorId);
            var (scopeError, scope) = ActorAuthorization.ResolveReadScope(actor, Permission.ViewOwnDonations, ViewDeniedMessage);
            if (scopeError is not null)
            {
                return OperationResult<DonationView>.Failure(scopeError);
            }

            var donation = unitOfWork.Donations.GetById(donationId);
            if (donation is null)
            {
                return OperationResult<DonationView>.Failure(BusinessErrorCode.NotFound, NotFoundMessage);
            }

            if (scope == RecordScope.Own && donation.DonorId != actor!.Id)
            {
                return OperationResult<DonationView>.Failure(BusinessErrorCode.NotOwner, NotOwnerMessage);
            }

            return OperationResult<DonationView>.Success(
                BuildView(donation, item => unitOfWork.Allocations.GetByDonationItem(item.Id), unitOfWork.AuditEvents, nowUtc));
        }
        catch (StoreBusyException)
        {
            return OperationResult<DonationView>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>Girdilerden kaydedilmemiş bağış taslağını kurar ve kalemlerini doğrular; hataları <paramref name="errors"/>'a ekler.</summary>
    private static Donation BuildDraft(int donorId, IReadOnlyList<DonationItemInput> items, DateTime nowUtc, List<ValidationError> errors)
    {
        var donation = new Donation(donorId, nowUtc);

        if (items.Count == 0)
        {
            errors.Add(new ValidationError("Items", NoItemsMessage));
        }

        for (var i = 0; i < items.Count; i++)
        {
            var input = items[i] ?? throw new ArgumentException("Kalem listesi null eleman içeremez.", nameof(items));

            var item = new DonationItem
            {
                Category = input.Category,
                ProductName = input.ProductName,
                TotalQuantity = input.TotalQuantity,
                Unit = input.Unit,
                ExpiryAt = input.ExpiryAt,
                DeliveryDeadline = input.DeliveryDeadline,
                StorageCondition = input.StorageCondition,
                IsShelfStable = input.IsShelfStable,
                PackagingInfo = input.PackagingInfo
            };

            errors.AddRange(FoodProduct.ValidateItem(item, nowUtc).Errors
                .Select(error => new ValidationError($"Items[{i}].{error.Field}", error.Message)));
            donation.AddItem(item);
        }

        return donation;
    }

    /// <summary>
    /// Kalemlerin miktarlarını <see cref="QuantityLedger"/> ile, bağışın durumunu <see cref="DonationStatusCalculator"/> ile
    /// hesaplayıp görünümü kurar. Stok değişmezi bozuksa istisna verir; negatif miktar üretilmez.
    /// </summary>
    private static DonationView BuildView(
        Donation donation,
        Func<DonationItem, IEnumerable<Allocation>> allocationsFor,
        IAuditEventRepository auditEvents,
        DateTime nowUtc)
    {
        var itemViews = new List<DonationItemView>(donation.Items.Count);
        var flags = new List<ItemStatusFlags>(donation.Items.Count);

        foreach (var item in donation.Items)
        {
            var allocations = allocationsFor(item).ToList();
            var quantities = QuantityLedger.ForItem(item, allocations);
            QuantityLedger.EnsureConsistent(quantities);

            flags.Add(DonationStatusCalculator.FlagsFor(quantities, ReservationPolicy.ItemDeadline(item), nowUtc));
            itemViews.Add(ToItemView(item, quantities) with
            {
                Allocations = AllocationLines.For(allocations, _ => item, auditEvents, nowUtc)
            });
        }

        return new DonationView(
            donation.Id,
            donation.DonorId,
            donation.CreatedAt,
            DonationStatusCalculator.Calculate(flags),
            itemViews.AsReadOnly());
    }

    // Kayıtlı kalemler oluşturulurken doğrulandığından zorunlu alanlar doludur; boşsa veri bozuktur ve istisna doğaldır.
    private static DonationItemView ToItemView(DonationItem item, ItemQuantities quantities) =>
        new(
            item.Id,
            item.Category!.Value,
            item.ProductName!,
            item.TotalQuantity,
            item.Unit!.Value,
            item.ExpiryAt,
            item.DeliveryDeadline,
            item.StorageCondition!.Value,
            item.IsShelfStable,
            item.PackagingInfo,
            quantities);
}
