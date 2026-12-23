using System.Globalization;
using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Users;

namespace FoodCycle.Business.Matching;

/// <summary>
/// Eşleştirme çalıştırması (FR-11…FR-14, BR-02…BR-10, BR-16, DD-01, DD-24, DD-26, DD-39, DD-40, DD-41, DD-44).
/// </summary>
/// <remarks>
/// <para>
/// <b>Akış:</b> (1) isteğin tek <c>nowUtc</c> değeri <c>TimeProvider</c>'dan alınır; (2) aktörün <see cref="Permission.RunMatching"/>
/// yetkisi, hiçbir şey yazılmadan önce <c>Read</c> iş biriminde denetlenir; (3) <see cref="ExpirationService"/> aynı <c>nowUtc</c> ile
/// kendi transaction'ında süresi dolmuş tahsisleri <c>Expired</c> yapar ve commit eder (DD-24); başarısız olursa eşleştirme
/// <b>başlamaz</b>; (4) tek <c>Write</c> iş birimi açılır (yazma kilidi, hiçbir veri okunmadan önce; DD-26), aktör yeniden yüklenip
/// yeniden denetlenir, süre aşımından <b>sonraki</b> güncel veriler okunur, <see cref="MatchingEngine"/> önerileri üretir,
/// <c>Proposed</c> tahsisler ve <c>Propose</c> olayları tek <c>Commit</c> ile yazılır.
/// </para>
/// <para>
/// <b>Hesap:</b> stok ve kapasite yalnızca <see cref="QuantityLedger"/> ile tahsis durumlarından hesaplanır; ayrı sayaç yoktur.
/// Süresi dolmuş ama henüz <c>Expired</c> yapılmamış tahsis, süre aşımı adımı onu işlemedikçe aktif rezervasyondur (DD-05); bu servis
/// onu kullanılabilir stok saymaz. Her tahsis için <c>CreatedAt = nowUtc</c> ve <c>ReservedUntil = nowUtc + 24 saat</c> (DD-40).
/// </para>
/// <para>
/// <b>Atomiklik:</b> tahsis yazımı, olay yazımı veya <c>Commit</c> hata verirse hiçbir tahsis ve olay kalıcı olmaz. Olay, <c>Add</c>'den
/// dönen kalıcı kimlikle oluşturulur. Hiçbir öneri yoksa <c>Commit</c> yapılmaz. Eş zamanlı iki çalıştırmanın aynı stoğu ayıramaması
/// yazma kilidine dayanır; gerçek SQLite kilidi ve eşzamanlılık testi Faz 4 kabul gereksinimidir (AT-32). Süre aşımı adımı eşleştirme
/// transaction'ından önce ayrı commit edildiği için eşleştirme başarısız olsa da <c>Expired</c> geçişleri kalır.
/// </para>
/// </remarks>
public sealed class MatchingService
{
    private const string DeniedMessage = "Eşleştirmeyi başlatma yetkiniz yok.";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ExpirationService _expirationService;
    private readonly MatchingEngine _engine;

    public MatchingService(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider, ExpirationService expirationService)
        : this(uowFactory, timeProvider, expirationService, MatchingEngine.CreateDefault())
    {
    }

    public MatchingService(
        IUnitOfWorkFactory uowFactory,
        TimeProvider timeProvider,
        ExpirationService expirationService,
        MatchingEngine engine)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(expirationService);
        ArgumentNullException.ThrowIfNull(engine);

        _unitOfWorkFactory = uowFactory;
        _timeProvider = timeProvider;
        _expirationService = expirationService;
        _engine = engine;
    }

    /// <summary>
    /// Eşleştirmeyi çalıştırır (Admin başlatır, DD-01). Hata kodları: <c>PermissionDenied</c> (aktör yok veya <c>RunMatching</c> izni
    /// yok), <c>InactiveUser</c>, <c>StoreBusy</c>. Uygun aday veya miktar yoksa başarılı ve boş bir sonuç döner.
    /// </summary>
    /// <exception cref="QuantityInvariantException">Kayıtlı veri stok veya kapasite değişmezini bozuyorsa (BR-06, BR-08); hiçbir kayıt yazılmaz.</exception>
    public OperationResult<MatchingResult> RunMatching(int actorId)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            // Yetkisiz kullanıcı süre aşımı işlemini tetikleyemesin: yazmadan önce yetki denetimi.
            using (var readUnitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read))
            {
                var early = ActorAuthorization.Check(readUnitOfWork.Users.GetById(actorId), Permission.RunMatching, DeniedMessage);
                if (early is not null)
                {
                    return OperationResult<MatchingResult>.Failure(early);
                }
            }

            // Süre aşımı: kendi transaction'ında, aynı nowUtc ile. Başarısızsa eski veriyle eşleştirme yapılmaz (istisna yayılır).
            var expiration = _expirationService.ExpireOverdueAllocations(actorId, nowUtc);
            if (!expiration.IsSuccess)
            {
                return OperationResult<MatchingResult>.Failure(expiration.Error!);
            }

            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Write);

            var actor = unitOfWork.Users.GetById(actorId);
            if (ActorAuthorization.Check(actor, Permission.RunMatching, DeniedMessage) is { } actorError)
            {
                return OperationResult<MatchingResult>.Failure(actorError);
            }

            // Kilit altında, süre aşımından sonraki güncel veri.
            var allocations = unitOfWork.Allocations.GetAll();
            var drafts = _engine.Match(
                LoadItems(unitOfWork),
                LoadNeeds(unitOfWork),
                allocations.Select(AllocationEntry.From),
                nowUtc);

            var proposals = new List<MatchProposal>(drafts.Count);
            foreach (var draft in drafts)
            {
                // Kalıcı kimlik yalnızca Add'den dönen örnekte vardır; olay bu kimlikle üretilir (EntityId > 0).
                var saved = unitOfWork.Allocations.Add(new Allocation(
                    draft.DonationItemId,
                    draft.NeedRequestId,
                    draft.Quantity,
                    nowUtc,
                    ReservationPolicy.ReservedUntilFor(nowUtc)));

                unitOfWork.AuditEvents.Add(AuditEventFactory.Create(
                    AuditEntityTypes.Allocation,
                    saved.Id,
                    AuditActions.Propose,
                    actor!.Id,
                    nowUtc,
                    Describe(draft)));

                proposals.Add(new MatchProposal(
                    saved.Id,
                    draft.DonationItemId,
                    draft.NeedRequestId,
                    draft.Quantity,
                    draft.Priority,
                    draft.Distance,
                    draft.NeedCreatedAt,
                    saved.ReservedUntil));
            }

            if (proposals.Count > 0)
            {
                unitOfWork.Commit();
            }

            return OperationResult<MatchingResult>.Success(new MatchingResult(proposals.AsReadOnly(), expiration.Value.Expired));
        }
        catch (StoreBusyException)
        {
            return OperationResult<MatchingResult>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>
    /// Bağış kalemlerini bağışçı bilgisiyle birleştirir. Bağışçısı bulunamayan veya bağışçı kurum olmayan bağışın kalemleri
    /// konumlandırılamadığı için eşleştirmeye alınmaz (hatalı kayıt; işlem durmaz).
    /// </summary>
    private static List<MatchingItem> LoadItems(IUnitOfWork unitOfWork)
    {
        var users = unitOfWork.Users.GetAll().ToDictionary(user => user.Id);

        return unitOfWork.Donations.GetAll()
            .Where(donation => users.GetValueOrDefault(donation.DonorId) is Donor)
            .SelectMany(donation =>
            {
                var donor = (Donor)users[donation.DonorId];
                return donation.Items.Select(item => new MatchingItem(item, donor.Id, donor.Location, donor.IsActive));
            })
            .ToList();
    }

    /// <summary>Açık talepleri alıcı bilgisiyle birleştirir; alıcısı bulunamayan veya kurum olmayan talep eşleştirmeye alınmaz.</summary>
    private static List<MatchingNeed> LoadNeeds(IUnitOfWork unitOfWork)
    {
        var users = unitOfWork.Users.GetAll().ToDictionary(user => user.Id);

        return unitOfWork.NeedRequests.GetOpen()
            .Where(need => users.GetValueOrDefault(need.RecipientId) is Recipient)
            .Select(need =>
            {
                var recipient = (Recipient)users[need.RecipientId];
                return new MatchingNeed(need, recipient.Location, recipient.IsActive);
            })
            .ToList();
    }

    // Sabit şablon: kimlikler ve miktar; ad, e-posta veya parola özeti içermez.
    private static string Describe(MatchProposalDraft draft) =>
        $"Eşleştirme önerisi oluşturuldu (kalem: {draft.DonationItemId}, talep: {draft.NeedRequestId}, " +
        $"miktar: {draft.Quantity.ToString(CultureInfo.InvariantCulture)}).";
}
