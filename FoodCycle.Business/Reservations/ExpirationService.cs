using System.Globalization;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;

namespace FoodCycle.Business.Reservations;

/// <summary>
/// Süresi dolmuş rezervasyonları <c>Expired</c> yapan ayrı, atomik Business işlemi (FR-18, BR-03, BR-11, BR-16, DD-03, DD-24, DD-40).
/// </summary>
/// <remarks>
/// <para>
/// <b>Kapsam:</b> yalnızca <c>Proposed</c>, <c>Accepted</c> ve <c>Assigned</c> durumundaki, etkin son tarihi (<c>ReservedUntil</c> ile
/// kalemin dolu <c>ExpiryAt</c>/<c>DeliveryDeadline</c> değerlerinin en erkeni) <c>nowUtc &gt;= son tarih</c> olan tahsisler
/// işlenir (<see cref="ReservationPolicy.Assess"/>). <c>PickedUp</c>, <c>AwaitingConfirmation</c> ve terminal durumlar hiçbir
/// zaman değişmez; <c>DeliveryFailed</c> üretilmez. Süre aşımı yalnızca tahsisin durumunu değiştirir: stok ve kapasite sayaç
/// olarak tutulmaz, <c>QuantityLedger</c> ile durumdan hesaplanır; <c>Expired</c> miktarı serbest bırakan durumdur (DD-05).
/// Bağış, talep ve teslimat kayıtlarına dokunulmaz.
/// </para>
/// <para>
/// <b>Atomiklik ve tekrar:</b> her çağrı tek bir <c>Write</c> iş birimidir; durum değişiklikleri ve <c>Expire</c> olayları tek
/// <c>Commit</c> ile yazılır, hata halinde hiçbiri kalıcı olmaz. Güncelleme durum koşulludur (<c>TryUpdate</c>); başka bir işlem
/// tahsisi ilerlettiyse o tahsis atlanır ve olay yazılmaz. İşlenecek bir şey yoksa <c>Commit</c> yapılmaz; işlem tekrar
/// çalıştırılabilir. Çağıran servis bu işlemi kullanıcının asıl işleminden <b>önce, ayrı olarak</b> çağırır; asıl işlem reddedilse de
/// <c>Expired</c> geçişi kalır (AT-09).
/// </para>
/// <para>
/// <b>Zaman:</b> servis saati okumaz. Çağıran, isteğin tek <c>nowUtc</c> değerini verir; süre aşımı adımı ve asıl işlem aynı
/// değeri kullanır (DD-40). Değer UTC olmalıdır.
/// </para>
/// <para>
/// <b>Yetki:</b> DD-24 gereği ayrı bir izin veya Admin komutu yoktur ve kullanıcı arayüzü bu işlemi doğrudan çağırmaz; tetikleyici,
/// kendi izniyle başka bir işlemi yürüten kullanıcıdır. Bu servis yalnızca <c>actorId</c>'nin var olan ve aktif bir kullanıcı olduğunu
/// denetler (FR-03); <c>AuditEvent.ActorId</c> bu kullanıcıdır (DD-38). R-11: <c>Assigned</c>'da fiziksel alım <c>PickedUp</c>
/// olarak kaydedilmeden süre dolarsa tahsis <c>Expired</c> olur; olay açıklaması gönüllünün atanmış olduğunu ve teslim alma kaydı
/// bulunmadığını belirtir.
/// </para>
/// </remarks>
public sealed class ExpirationService
{
    private static readonly AllocationStatus[] ExpirableStatuses =
        [AllocationStatus.Proposed, AllocationStatus.Accepted, AllocationStatus.Assigned];

    private const string AllocationNotFoundMessage = "Tahsis bulunamadı.";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;

    public ExpirationService(IUnitOfWorkFactory uowFactory)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);

        _unitOfWorkFactory = uowFactory;
    }

    /// <summary>
    /// Genel süre aşımı (eşleştirme başlangıcı): süresi dolmuş bütün uygun tahsisleri tek işlemde <c>Expired</c> yapar. Hata
    /// kodları: <c>PermissionDenied</c> (aktör yok), <c>InactiveUser</c>, <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="nowUtc"/> UTC değilse.</exception>
    public OperationResult<ExpirationResult> ExpireOverdueAllocations(int actorId, DateTime nowUtc)
    {
        RequireUtc(nowUtc);

        return Run(actorId, nowUtc, unitOfWork => (unitOfWork.Allocations.GetByStatuses(ExpirableStatuses), null));
    }

    /// <summary>
    /// Tek tahsis için süre aşımı (kabul, görev üstlenme ve teslim alma öncesi): tahsis süresi dolmuş ve uygun durumdaysa
    /// <c>Expired</c> yapar; aksi halde hiçbir şey değiştirmez ve başarılı, boş bir sonuç döner. Hata kodları: <c>PermissionDenied</c>,
    /// <c>InactiveUser</c>, <c>NotFound</c> (tahsis yok), <c>StoreBusy</c>.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="nowUtc"/> UTC değilse.</exception>
    public OperationResult<ExpirationResult> ExpireIfOverdue(int actorId, int allocationId, DateTime nowUtc)
    {
        RequireUtc(nowUtc);

        return Run(actorId, nowUtc, unitOfWork =>
        {
            var allocation = unitOfWork.Allocations.GetById(allocationId);
            return allocation is null
                ? (null, new BusinessError(BusinessErrorCode.NotFound, AllocationNotFoundMessage))
                : ([allocation], null);
        });
    }

    private OperationResult<ExpirationResult> Run(
        int actorId,
        DateTime nowUtc,
        Func<IUnitOfWork, (IReadOnlyList<Allocation>? Candidates, BusinessError? Error)> selectCandidates)
    {
        try
        {
            // Yazma kilidi, hiçbir veri okunmadan önce alınır (DD-26, DD-41); commit edilmeyen her yol geri alınır.
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Write);

            if (ActorAuthorization.CheckActive(unitOfWork.Users.GetById(actorId)) is { } actorError)
            {
                return OperationResult<ExpirationResult>.Failure(actorError);
            }

            var (candidates, error) = selectCandidates(unitOfWork);
            if (error is not null)
            {
                return OperationResult<ExpirationResult>.Failure(error);
            }

            var expired = new List<ExpiredAllocation>();
            var skipped = new List<int>();
            var itemsById = new Dictionary<int, DonationItem>();

            foreach (var allocation in candidates!.OrderBy(a => a.Id))
            {
                var assessment = ReservationPolicy.Assess(allocation, FindItem(unitOfWork, allocation, itemsById), nowUtc);
                if (!assessment.IsExpirable)
                {
                    continue;
                }

                var previousStatus = allocation.Status;
                var description = Describe(previousStatus, assessment, GetAssignmentNote(unitOfWork, allocation));

                allocation.Expire();
                if (!unitOfWork.Allocations.TryUpdate(allocation, previousStatus))
                {
                    skipped.Add(allocation.Id);
                    continue;
                }

                unitOfWork.AuditEvents.Add(AuditEventFactory.Create(
                    AuditEntityTypes.Allocation,
                    allocation.Id,
                    AuditActions.Expire,
                    actorId,
                    nowUtc,
                    description));
                expired.Add(new ExpiredAllocation(allocation.Id, previousStatus, assessment.Trigger, assessment.EffectiveDeadlineUtc));
            }

            if (expired.Count > 0)
            {
                unitOfWork.Commit();
            }

            return OperationResult<ExpirationResult>.Success(new ExpirationResult(expired.AsReadOnly(), skipped.AsReadOnly()));
        }
        catch (StoreBusyException)
        {
            return OperationResult<ExpirationResult>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>Tahsisin kalemini bulur (aynı kalem için tek okuma). Kalem yoksa veri bütünlüğü bozuktur: teknik hata.</summary>
    private static DonationItem FindItem(IUnitOfWork unitOfWork, Allocation allocation, Dictionary<int, DonationItem> cache)
    {
        if (cache.TryGetValue(allocation.DonationItemId, out var cached))
        {
            return cached;
        }

        var item = unitOfWork.Donations.GetByItemId(allocation.DonationItemId)?.Items
            .FirstOrDefault(candidate => candidate.Id == allocation.DonationItemId);

        if (item is null)
        {
            throw new InvalidOperationException(
                $"{allocation.Id} kimlikli tahsisin bağış kalemi bulunamadı; veri bütünlüğü bozuk.");
        }

        cache[allocation.DonationItemId] = item;
        return item;
    }

    /// <summary>R-11 izlenebilirliği: <c>Assigned</c> tahsiste gönüllünün atanmış olduğunu ve teslim alma kaydı bulunmadığını belirtir.</summary>
    private static string GetAssignmentNote(IUnitOfWork unitOfWork, Allocation allocation)
    {
        if (allocation.Status != AllocationStatus.Assigned)
        {
            return string.Empty;
        }

        var delivery = unitOfWork.Deliveries.GetByAllocationId(allocation.Id);
        return delivery is { VolunteerId: not null, PickedUpAt: null }
            ? " Gönüllü atanmıştı; teslim alma kaydı yoktu."
            : " Teslimat kaydında gönüllü ataması veya teslim alma durumu beklenenden farklıydı.";
    }

    // Açıklama sabit şablondur: eski durum, süreyi dolduran kaynak ve son tarih (DD-24, DD-40); kullanıcı verisi içermez.
    private static string Describe(AllocationStatus previousStatus, ExpirationAssessment assessment, string assignmentNote)
    {
        var source = assessment.Trigger switch
        {
            ExpirationTrigger.ReservedUntil => "rezervasyon süresi",
            ExpirationTrigger.ItemDeliveryDeadline => "kalem teslim son tarihi",
            ExpirationTrigger.ItemExpiryAt => "kalem son kullanma tarihi",
            _ => "son tarih"
        };

        var deadline = assessment.EffectiveDeadlineUtc.ToString("O", CultureInfo.InvariantCulture);
        return $"Süre aşımı: tahsis {previousStatus} durumundan Expired durumuna geçirildi ({source}: {deadline}).{assignmentNote}";
    }

    private static void RequireUtc(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("nowUtc UTC olmalıdır; tarih dönüştürülmez.", nameof(nowUtc));
        }
    }
}
