using FoodCycle.Business.Accounting;
using FoodCycle.Business.Common;
using FoodCycle.Business.Matching;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.Reporting;

/// <summary>
/// Rol kapsamlı, salt okunur raporlar (F3-9; FR-26, AT-28, AT-39 (a), NFR-12, DD-50).
/// </summary>
/// <remarks>
/// <para>
/// Aktör her çağrıda <c>Read</c> iş biriminde yeniden yüklenir; aktif olmalı ve <see cref="Permission.ViewStatistics"/> iznine sahip olmalıdır.
/// Kapsam izinlerden çıkarılır: <c>ViewAllRecords</c> (Admin) bütün kayıtlar; bağışçı kendi bağışları; alıcı kendi talepleri; gönüllü
/// kendisine atanmış teslimatlar. Başka bir kullanıcının raporu istenemez (aktör kimliği dışında parametre yoktur).
/// </para>
/// <para>
/// Stok ve kapasite <see cref="QuantityLedger"/> ile hesaplanır ve <see cref="QuantityLedger.EnsureConsistent(ItemQuantities)"/> ile
/// denetlenir: tanımsız durumlu tahsis veya bozulmuş değişmez varsa rapor yanlış sayı göstermek yerine <see cref="QuantityInvariantException"/>
/// fırlatır. Rapor hiçbir kayıt, durum veya denetim olayı yazmaz, <c>Commit</c> çağırmaz ve süre aşımı işlemini çalıştırmaz; süresi dolmuş
/// ama işlenmemiş tahsisler yalnızca sayılır (AT-25). Adres ve e-posta rapora girmez.
/// </para>
/// </remarks>
public sealed class ReportingService
{
    private const string DeniedMessage = "Rapor görüntüleme yetkiniz yok.";
    private const string PeriodMessage = "Tarih aralığı geçersiz.";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly TimeProvider _timeProvider;

    public ReportingService(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _unitOfWorkFactory = uowFactory;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Aktörün kapsamındaki raporu üretir. Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>Validation</c> (aralık UTC değilse
    /// veya başlangıç bitişten önce değilse; alanlar <c>from</c>, <c>to</c>), <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="QuantityInvariantException">Kayıtlı tahsisler stok veya kapasite değişmezini bozuyorsa.</exception>
    /// <exception cref="InvalidOperationException">Kayıtlı veri bozuksa (tahsisin kalemi, talebi veya kurumu yoksa).</exception>
    public OperationResult<ActivityReport> GetReport(int actorId, ReportPeriod? period = null)
    {
        period ??= ReportPeriod.All;
        if (ValidatePeriod(period) is { Count: > 0 } periodErrors)
        {
            return OperationResult<ActivityReport>.Failure(BusinessErrorCode.Validation, PeriodMessage, periodErrors);
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);

            var actor = unitOfWork.Users.GetById(actorId);
            if (ActorAuthorization.Check(actor, Permission.ViewStatistics, DeniedMessage) is { } error)
            {
                return OperationResult<ActivityReport>.Failure(error);
            }

            if (ResolveScope(actor!) is not { } scope)
            {
                return OperationResult<ActivityReport>.Failure(BusinessErrorCode.PermissionDenied, DeniedMessage);
            }

            return OperationResult<ActivityReport>.Success(new ReportBuilder(unitOfWork, actor!, scope, period, nowUtc).Build());
        }
        catch (StoreBusyException)
        {
            return OperationResult<ActivityReport>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    private static List<ValidationError> ValidatePeriod(ReportPeriod period)
    {
        var errors = new List<ValidationError>();
        if (period.FromUtc is { Kind: not DateTimeKind.Utc })
        {
            errors.Add(new ValidationError("from", "Başlangıç zamanı UTC olmalıdır."));
        }

        if (period.ToUtc is { Kind: not DateTimeKind.Utc })
        {
            errors.Add(new ValidationError("to", "Bitiş zamanı UTC olmalıdır."));
        }

        if (errors.Count == 0 && period is { FromUtc: { } from, ToUtc: { } to } && from >= to)
        {
            errors.Add(new ValidationError("to", "Bitiş zamanı başlangıçtan sonra olmalıdır."));
        }

        return errors;
    }

    // Sıra AllocationQueryService ile aynıdır: genel görünüm, alıcı, bağışçı, gönüllü.
    private static ReportScope? ResolveScope(User actor)
    {
        if (actor.CanPerform(Permission.ViewAllRecords))
        {
            return ReportScope.All;
        }

        if (actor.CanPerform(Permission.ViewOwnNeedRequests))
        {
            return ReportScope.OwnNeedRequests;
        }

        if (actor.CanPerform(Permission.ViewOwnDonations))
        {
            return ReportScope.OwnDonations;
        }

        return actor.CanPerform(Permission.ReportPickedUp) ? ReportScope.OwnDeliveries : null;
    }

    private static InvalidOperationException Corrupt(string message) => new($"Kayıtlı veri tutarsız: {message}");

    /// <summary>Tek okuma iş biriminde kapsamdaki kayıtları bir kez okuyarak raporu kurar.</summary>
    private sealed class ReportBuilder(IUnitOfWork unitOfWork, User actor, ReportScope scope, ReportPeriod period, DateTime nowUtc)
    {
        private readonly Dictionary<int, Donation> _donationsByItem = [];
        private readonly Dictionary<int, NeedRequest> _needs = [];
        private readonly Dictionary<int, User?> _users = [];

        public ActivityReport Build()
        {
            var donations = Donations();
            var needs = Needs();
            var allocations = Allocations().Where(a => period.Contains(a.CreatedAt)).OrderBy(a => a.Id).ToList();
            var statusCounts = allocations
                .GroupBy(a => a.Status)
                .OrderBy(g => g.Key)
                .Select(g => new AllocationStatusCount(g.Key, g.Count()))
                .ToList();

            return new ActivityReport(
                scope,
                nowUtc,
                period,
                donations.Count,
                ProductTotals(donations),
                needs.Select(NeedRow).ToList(),
                statusCounts,
                allocations.Where(a => a.Status == AllocationStatus.Delivered).Select(DeliveryRow).ToList(),
                allocations.Count(a => a.Status == AllocationStatus.AwaitingConfirmation),
                allocations.Count(a => a.Status == AllocationStatus.DeliveryFailed),
                allocations.Count(a => ReservationPolicy.Assess(a, ItemOf(a.DonationItemId), nowUtc).IsExpirable),
                scope == ReportScope.OwnDeliveries ? unitOfWork.Deliveries.GetByVolunteer(actor.Id).Count : null,
                scope == ReportScope.All ? UserCounts() : []);
        }

        private List<Donation> Donations()
        {
            IEnumerable<Donation> source = scope switch
            {
                ReportScope.All => unitOfWork.Donations.GetAll(),
                ReportScope.OwnDonations => unitOfWork.Donations.GetByDonor(actor.Id),
                _ => []
            };
            return source.Where(d => period.Contains(d.CreatedAt)).OrderBy(d => d.Id).ToList();
        }

        private List<NeedRequest> Needs()
        {
            IEnumerable<NeedRequest> source = scope switch
            {
                ReportScope.All => unitOfWork.NeedRequests.GetAll(),
                ReportScope.OwnNeedRequests => unitOfWork.NeedRequests.GetByRecipient(actor.Id),
                _ => []
            };
            return source.Where(n => period.Contains(n.CreatedAt)).OrderBy(n => n.Id).ToList();
        }

        private IEnumerable<Allocation> Allocations() => scope switch
        {
            ReportScope.All => unitOfWork.Allocations.GetAll(),
            ReportScope.OwnDonations => unitOfWork.Donations.GetByDonor(actor.Id)
                .SelectMany(d => d.Items)
                .SelectMany(item => unitOfWork.Allocations.GetByDonationItem(item.Id)),
            ReportScope.OwnNeedRequests => unitOfWork.NeedRequests.GetByRecipient(actor.Id)
                .SelectMany(need => unitOfWork.Allocations.GetByNeedRequest(need.Id)),
            _ => unitOfWork.Deliveries.GetByVolunteer(actor.Id)
                .Select(delivery => unitOfWork.Allocations.GetById(delivery.AllocationId)
                    ?? throw Corrupt($"Teslimatın tahsisi (Id = {delivery.AllocationId}) bulunamadı."))
        };

        private List<ProductTotalsRow> ProductTotals(IEnumerable<Donation> donations)
        {
            // Kayıtlı kalemler oluşturulurken doğrulandığından kategori, ad ve birim doludur.
            var rows = new Dictionary<(Entities.Food.FoodCategory, string, Entities.Food.Unit), ProductTotalsRow>();
            foreach (var item in donations.SelectMany(d => d.Items).OrderBy(i => i.Id))
            {
                var quantities = QuantityLedger.ForItem(item, unitOfWork.Allocations.GetByDonationItem(item.Id));
                QuantityLedger.EnsureConsistent(quantities);

                var key = (item.Category!.Value, ProductNameNormalizer.Normalize(item.ProductName), item.Unit!.Value);
                rows[key] = rows.TryGetValue(key, out var row)
                    ? row with
                    {
                        ItemCount = row.ItemCount + 1,
                        Donated = row.Donated + quantities.Total,
                        ActiveReserved = row.ActiveReserved + quantities.Active,
                        Delivered = row.Delivered + quantities.Delivered,
                        DeliveryFailed = row.DeliveryFailed + quantities.DeliveryFailed,
                        Available = row.Available + quantities.Remaining
                    }
                    : new ProductTotalsRow(key.Item1, item.ProductName!.Trim(), key.Item3, 1, quantities.Total, quantities.Active,
                        quantities.Delivered, quantities.DeliveryFailed, quantities.Remaining);
            }

            return rows.Values.OrderBy(r => r.Category).ThenBy(r => r.ProductName, StringComparer.Ordinal).ThenBy(r => r.Unit).ToList();
        }

        private NeedReportRow NeedRow(NeedRequest need)
        {
            var quantities = QuantityLedger.ForNeed(need, unitOfWork.Allocations.GetByNeedRequest(need.Id));
            QuantityLedger.EnsureConsistent(quantities);
            var recipient = Organization(need.RecipientId);

            return new NeedReportRow(
                need.Id,
                recipient.Id,
                recipient.OrganizationName,
                need.Category!.Value,
                need.ProductName!,
                need.Unit!.Value,
                need.Priority!.Value,
                need.CreatedAt,
                need.Status,
                quantities.Requested,
                quantities.Delivered,
                quantities.DeliveryFailed,
                quantities.Active,
                quantities.Unmet,
                quantities.OpenCapacity);
        }

        private ConfirmedDeliveryRow DeliveryRow(Allocation allocation)
        {
            var item = ItemOf(allocation.DonationItemId);
            var need = Need(allocation.NeedRequestId);
            var recipient = Organization(need.RecipientId);
            var delivery = unitOfWork.Deliveries.GetByAllocationId(allocation.Id);
            var volunteerId = delivery?.VolunteerId;

            // Gönüllü adı yalnızca Admin'e ve gönüllünün kendisine gösterilir; bağışçı ve alıcı yalnızca kimliği görür.
            var volunteerName = volunteerId is { } id && (scope == ReportScope.All || id == actor.Id) ? UserOf(id)?.Name : null;

            return new ConfirmedDeliveryRow(
                allocation.Id,
                recipient.Id,
                recipient.OrganizationName,
                item.Category!.Value,
                item.ProductName!,
                allocation.Quantity,
                item.Unit!.Value,
                volunteerId,
                volunteerName,
                delivery?.ConfirmedAt);
        }

        private List<UserCountRow> UserCounts() =>
            unitOfWork.Users.GetAll()
                .GroupBy(u => u.Role)
                .OrderBy(g => g.Key)
                .Select(g => new UserCountRow(g.Key, g.Count(u => u.IsActive), g.Count(u => !u.IsActive)))
                .ToList();

        private DonationItem ItemOf(int itemId)
        {
            if (!_donationsByItem.TryGetValue(itemId, out var donation))
            {
                donation = unitOfWork.Donations.GetByItemId(itemId) ?? throw Corrupt($"Kalem (Id = {itemId}) bulunamadı.");
                _donationsByItem[itemId] = donation;
            }

            return donation.Items.Single(candidate => candidate.Id == itemId);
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

        private User? UserOf(int userId)
        {
            if (!_users.TryGetValue(userId, out var user))
            {
                user = unitOfWork.Users.GetById(userId);
                _users[userId] = user;
            }

            return user;
        }

        private OrganizationUser Organization(int userId) =>
            UserOf(userId) as OrganizationUser ?? throw Corrupt($"Kurum (Id = {userId}) bulunamadı.");
    }
}
