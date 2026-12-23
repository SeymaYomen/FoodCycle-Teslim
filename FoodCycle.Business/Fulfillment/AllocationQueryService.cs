using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;

namespace FoodCycle.Business.Fulfillment;

/// <summary>
/// Bir tahsisin salt okunur görünümü (FR-07, FR-14, UC-07, UC-08, UC-10, UC-14; DD-24, DD-47). Durum değeri kayıtlı durumdur; süresi dolmuş
/// ama henüz işlenmemiş tahsis <see cref="IsOverdueUnprocessed"/> ile işaretlenir ve terminal duruma geçene kadar aktif rezervasyondur (DD-05).
/// </summary>
/// <param name="Distance">Bağışçı ile alıcı kurumun X/Y düzlemindeki uzaklığı (birimsiz; "km" değildir, FR-12).</param>
/// <param name="EffectiveDeadline">En erken geçerli son tarih: <c>ReservedUntil</c>, kalemin teslim son tarihi veya son kullanma zamanı (DD-40).</param>
/// <param name="IsOverdueUnprocessed">
/// <c>Proposed</c>, <c>Accepted</c> veya <c>Assigned</c> durumunda olup son tarihi geçmiş ve henüz <c>Expired</c> yapılmamış tahsis ("süresi
/// doldu, işlenmedi"). Listeleme bu tahsisi değiştirmez.
/// </param>
/// <param name="PickupAddress">
/// Bağışçı kurumun adresi (DD-49): Admin, kendisine atanmış teslimatı gören gönüllü ve bağışçının kendisi için doludur; alıcı kurum ve açık
/// görev listesi için <c>null</c>.
/// </param>
/// <param name="DropOffAddress">
/// Alıcı kurumun adresi (DD-49): Admin, kendisine atanmış teslimatı gören gönüllü ve alıcı kurumun kendisi için doludur; bağışçı ve açık görev
/// listesi için <c>null</c>.
/// </param>
/// <param name="HasProblemReport">Admin bu tahsis için durumu değiştirmeyen bir sorun kaydı girmiştir (DD-04, FR-28); denetim kaydından okunur.
/// Sorun kaydı yöneticinin iç notudur: yalnızca <c>ViewAllRecords</c> kapsamında doldurulur, diğer rollerde her zaman <c>false</c>'tur.</param>
/// <param name="AcceptedAt">Teklifin kabul edildiği an; yalnızca <c>Accept</c> denetim kaydı varsa doludur (varlık bu anı ayrıca tutmaz).</param>
/// <param name="EndedAt">
/// Tahsisin <c>Rejected</c>, <c>Cancelled</c>, <c>Expired</c> veya <c>DeliveryFailed</c> olarak kapandığı an; yalnızca ilgili denetim kaydı
/// varsa doludur. Teslim onayının anı <see cref="ConfirmedAt"/>'tedir.
/// </param>
/// <remarks>Son üç alan görünüm içindir (süreç çizelgesi); durum veya miktar hesabında kullanılmaz.</remarks>
public sealed record AllocationView(
    int Id,
    AllocationStatus Status,
    decimal Quantity,
    Unit Unit,
    FoodCategory Category,
    string ProductName,
    int DonationId,
    int DonationItemId,
    int DonorId,
    string DonorOrganizationName,
    int NeedRequestId,
    int RecipientId,
    string RecipientOrganizationName,
    Priority Priority,
    DateTime NeedCreatedAt,
    double Distance,
    DateTime CreatedAt,
    DateTime ReservedUntil,
    DateTime EffectiveDeadline,
    bool IsOverdueUnprocessed,
    int? VolunteerId,
    DateTime? AssignedAt,
    DateTime? PickedUpAt,
    DateTime? DroppedOffAt,
    DateTime? ConfirmedAt,
    string? PickupAddress,
    string? DropOffAddress,
    bool HasProblemReport = false,
    DateTime? AcceptedAt = null,
    DateTime? EndedAt = null);

/// <summary>
/// Tahsis ve teslimat görevlerinin rol kapsamlı, salt okunur listelenmesi (Faz 5 hazırlığı; FR-07, UC-07, UC-08, UC-10, UC-11, UC-12, UC-14;
/// DD-24, DD-47).
/// </summary>
/// <remarks>
/// <para>
/// Aktör her çağrıda <c>Read</c> iş biriminde yeniden yüklenir; kapsam yalnızca yüklenen kullanıcının izinlerinden çıkarılır. Hiçbir durum, tahsis
/// veya denetim kaydı yazılmaz; süre aşımı işlemi çağrılmaz (NFR-12, AT-25). Saat bir kez okunur ve yalnızca "süresi doldu, işlenmedi" işareti
/// için kullanılır.
/// </para>
/// <para>
/// Kapsam (<see cref="ListAllocations"/>): <c>ViewAllRecords</c> (Admin) bütün tahsisler; Recipient kendi taleplerinin tahsisleri; Donor kendi
/// kalemlerinin tahsisleri; Volunteer kendisine atanmış teslimatların tahsisleri. Açık görevler (<see cref="ListOpenDeliveryTasks"/>)
/// <c>ClaimDeliveryTask</c> izni ister.
/// </para>
/// <para>
/// Adres gizliliği (DD-49) sonuç modelinde uygulanır, yalnızca arayüzde gizlenmez: Admin ve atanmış gönüllü iki adresi, bağışçı yalnızca kendi
/// teslim alma adresini, alıcı yalnızca kendi teslim adresini görür; açık görev listesi hiçbir adres içermez (görev üstlenilene kadar gönüllüye
/// adres verilmez).
/// </para>
/// </remarks>
public sealed class AllocationQueryService
{
    private const string ViewDeniedMessage = "Tahsisleri görüntüleme yetkiniz yok.";
    private const string TasksDeniedMessage = "Açık teslimat görevlerini görüntüleme yetkiniz yok.";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly TimeProvider _timeProvider;

    public AllocationQueryService(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _unitOfWorkFactory = uowFactory;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Aktörün görebildiği tahsisleri kimlik sırasıyla listeler. Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Kayıtlı veri bozuksa (tahsisin kalemi, talebi veya kurumu yoksa); teknik hatadır.</exception>
    public OperationResult<IReadOnlyList<AllocationView>> ListAllocations(int actorId)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);

            var actor = unitOfWork.Users.GetById(actorId);
            if (ActorAuthorization.CheckActive(actor) is { } inactive)
            {
                return OperationResult<IReadOnlyList<AllocationView>>.Failure(inactive);
            }

            IEnumerable<Allocation> allocations;
            AddressScope addresses;

            if (actor!.CanPerform(Permission.ViewAllRecords))
            {
                allocations = unitOfWork.Allocations.GetAll();
                addresses = AddressScope.Both;
            }
            else if (actor.CanPerform(Permission.ViewOwnNeedRequests))
            {
                allocations = unitOfWork.NeedRequests.GetByRecipient(actor.Id)
                    .SelectMany(need => unitOfWork.Allocations.GetByNeedRequest(need.Id));
                addresses = AddressScope.DropOffOnly;
            }
            else if (actor.CanPerform(Permission.ViewOwnDonations))
            {
                allocations = unitOfWork.Donations.GetByDonor(actor.Id)
                    .SelectMany(donation => donation.Items)
                    .SelectMany(item => unitOfWork.Allocations.GetByDonationItem(item.Id));
                addresses = AddressScope.PickupOnly;
            }
            else if (actor.CanPerform(Permission.ReportPickedUp))
            {
                allocations = unitOfWork.Deliveries.GetByVolunteer(actor.Id)
                    .Select(delivery => unitOfWork.Allocations.GetById(delivery.AllocationId)
                        ?? throw Corrupt($"Teslimatın tahsisi (Id = {delivery.AllocationId}) bulunamadı."));
                addresses = AddressScope.Both;
            }
            else
            {
                return OperationResult<IReadOnlyList<AllocationView>>.Failure(BusinessErrorCode.PermissionDenied, ViewDeniedMessage);
            }

            return OperationResult<IReadOnlyList<AllocationView>>.Success(
                new ViewBuilder(unitOfWork, nowUtc, addresses, actor.CanPerform(Permission.ViewAllRecords)).Build(allocations));
        }
        catch (StoreBusyException)
        {
            return OperationResult<IReadOnlyList<AllocationView>>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>
    /// Üstlenilebilecek teslimat görevlerini listeler: <c>Accepted</c> durumundaki ve gönüllüsü olmayan teslimata bağlı tahsisler (UC-10).
    /// Süresi dolmuş ama işlenmemiş görev işaretli döner; üstlenme girişiminde süre aşımı işlemi çalışır (FR-19). Hata kodları:
    /// <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Kayıtlı veri bozuksa; teknik hatadır.</exception>
    public OperationResult<IReadOnlyList<AllocationView>> ListOpenDeliveryTasks(int actorId)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);

            var actor = unitOfWork.Users.GetById(actorId);
            if (ActorAuthorization.Check(actor, Permission.ClaimDeliveryTask, TasksDeniedMessage) is { } error)
            {
                return OperationResult<IReadOnlyList<AllocationView>>.Failure(error);
            }

            var allocations = unitOfWork.Deliveries.GetUnassigned()
                .Select(delivery => unitOfWork.Allocations.GetById(delivery.AllocationId)
                    ?? throw Corrupt($"Teslimatın tahsisi (Id = {delivery.AllocationId}) bulunamadı."))
                .Where(allocation => allocation.Status == AllocationStatus.Accepted);

            return OperationResult<IReadOnlyList<AllocationView>>.Success(
                new ViewBuilder(unitOfWork, nowUtc, AddressScope.None, includeProblemReports: false).Build(allocations));
        }
        catch (StoreBusyException)
        {
            return OperationResult<IReadOnlyList<AllocationView>>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    private static InvalidOperationException Corrupt(string message) => new($"Kayıtlı veri tutarsız: {message}");

    /// <summary>Görünümde hangi kurum adreslerinin doldurulacağı (DD-49).</summary>
    private enum AddressScope
    {
        None,
        PickupOnly,
        DropOffOnly,
        Both
    }

    /// <summary>Tek çağrı içinde bağış, talep ve kurum kayıtlarını bir kez okuyarak görünümleri kurar.</summary>
    private sealed class ViewBuilder(IUnitOfWork unitOfWork, DateTime nowUtc, AddressScope addresses, bool includeProblemReports)
    {
        private readonly Dictionary<int, Donation> _donationsByItem = [];
        private readonly Dictionary<int, NeedRequest> _needs = [];
        private readonly Dictionary<int, OrganizationUser> _organizations = [];

        public IReadOnlyList<AllocationView> Build(IEnumerable<Allocation> allocations) =>
            allocations
                .DistinctBy(allocation => allocation.Id)
                .OrderBy(allocation => allocation.Id)
                .Select(BuildView)
                .ToList()
                .AsReadOnly();

        private AllocationView BuildView(Allocation allocation)
        {
            var donation = DonationOf(allocation.DonationItemId);
            var item = donation.Items.Single(candidate => candidate.Id == allocation.DonationItemId);
            var need = Need(allocation.NeedRequestId);
            var donor = Organization(donation.DonorId);
            var recipient = Organization(need.RecipientId);
            var delivery = unitOfWork.Deliveries.GetByAllocationId(allocation.Id);
            var assessment = ReservationPolicy.Assess(allocation, item, nowUtc);
            var events = unitOfWork.AuditEvents.GetByEntity(AuditEntityTypes.Allocation, allocation.Id);

            // Kayıtlı kalem ve talepler oluşturulurken doğrulandığından zorunlu alanlar doludur; boşsa veri bozuktur ve istisna doğaldır.
            return new AllocationView(
                allocation.Id,
                allocation.Status,
                allocation.Quantity,
                item.Unit!.Value,
                item.Category!.Value,
                item.ProductName!,
                donation.Id,
                item.Id,
                donor.Id,
                donor.OrganizationName,
                need.Id,
                recipient.Id,
                recipient.OrganizationName,
                need.Priority!.Value,
                need.CreatedAt,
                donor.Location.DistanceTo(recipient.Location),
                allocation.CreatedAt,
                allocation.ReservedUntil,
                assessment.EffectiveDeadlineUtc,
                assessment.IsExpirable,
                delivery?.VolunteerId,
                delivery?.AssignedAt,
                delivery?.PickedUpAt,
                delivery?.DropOffAt,
                delivery?.ConfirmedAt,
                addresses is AddressScope.Both or AddressScope.PickupOnly ? donor.Address : null,
                addresses is AddressScope.Both or AddressScope.DropOffOnly ? recipient.Address : null,
                includeProblemReports && events.Any(auditEvent => auditEvent.Action == AuditActions.ReportDeliveryProblem),
                LastTime(events, AuditActions.Accept),
                allocation.Status switch
                {
                    AllocationStatus.Rejected => LastTime(events, AuditActions.Reject),
                    AllocationStatus.Cancelled => LastTime(events, AuditActions.Cancel),
                    AllocationStatus.Expired => LastTime(events, AuditActions.Expire),
                    AllocationStatus.DeliveryFailed => LastTime(events, AuditActions.CloseFailedDelivery),
                    _ => null
                });
        }

        private static DateTime? LastTime(IReadOnlyList<AuditEvent> events, string action) =>
            events.Where(auditEvent => auditEvent.Action == action).Select(auditEvent => (DateTime?)auditEvent.Timestamp).Max();

        private Donation DonationOf(int itemId)
        {
            if (!_donationsByItem.TryGetValue(itemId, out var donation))
            {
                donation = unitOfWork.Donations.GetByItemId(itemId) ?? throw Corrupt($"Kalem (Id = {itemId}) bulunamadı.");
                _donationsByItem[itemId] = donation;
            }

            return donation;
        }

        private NeedRequest Need(int needId)
        {
            if (!_needs.TryGetValue(needId, out var need))
            {
                need = unitOfWork.NeedRequests.GetById(needId) ?? throw Corrupt($"Talep (Id = {needId}) bulunamadı.");
                _needs[needId] = need;
            }

            return need;
        }

        private OrganizationUser Organization(int userId)
        {
            if (!_organizations.TryGetValue(userId, out var organization))
            {
                organization = unitOfWork.Users.GetById(userId) as OrganizationUser
                    ?? throw Corrupt($"Kurum kullanıcısı (Id = {userId}) bulunamadı.");
                _organizations[userId] = organization;
            }

            return organization;
        }
    }
}
