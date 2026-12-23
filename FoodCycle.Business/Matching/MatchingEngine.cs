using FoodCycle.Business.Accounting;
using FoodCycle.Entities.Allocations;

namespace FoodCycle.Business.Matching;

/// <summary>
/// Saf eşleştirme motoru (baseline §7, FR-11…FR-13, DD-26, DD-41, DD-44): uygun adayları kurallarla eler, sıralar ve her aday için
/// önerilen miktarı belirler. Depo okumaz, saat okumaz, hiçbir nesneyi değiştirmez; aynı girdiyle aynı sonucu verir.
/// </summary>
/// <remarks>
/// <para>
/// <b>Sıra:</b> uygunluk kuralları <see cref="IEligibilityRule"/>, sıralama ölçütleri <see cref="IRankingRule"/> ile uygulanır;
/// varsayılan sıra öncelik, X/Y mesafe, talep zamanı, talep kimliği, kalem kimliğidir. Ölçütler eşit kalırsa deterministik olması
/// için talep ve kalem kimlikleri her zaman son eşitlik bozucu olarak uygulanır. Sonuç, girdi koleksiyonlarının sırasından bağımsızdır.
/// </para>
/// <para>
/// <b>Miktar:</b> her aday için miktar, adayın değerlendirildiği anda <see cref="QuantityLedger"/> ile hesaplanır:
/// <c>min(kalemin kalanı, talebin açık kapasitesi)</c> (DD-05, DD-06, DD-39). Aynı çalıştırmada önerilmiş miktarlar sonraki aday
/// hesaplarına anında girer; aynı stok iki kez önerilmez. Kalem veya talep tutarsızsa (BR-06 veya BR-08 ihlali, tanımsız durum)
/// <see cref="QuantityInvariantException"/> verilir; bu hata sessizce yutulmaz.
/// </para>
/// </remarks>
public sealed class MatchingEngine
{
    private readonly IReadOnlyList<IEligibilityRule> _eligibilityRules;
    private readonly IReadOnlyList<IRankingRule> _rankingRules;

    public MatchingEngine(IEnumerable<IEligibilityRule> eligibilityRules, IEnumerable<IRankingRule> rankingRules)
    {
        ArgumentNullException.ThrowIfNull(eligibilityRules);
        ArgumentNullException.ThrowIfNull(rankingRules);

        _eligibilityRules = eligibilityRules.ToArray();
        _rankingRules = rankingRules.ToArray();
    }

    /// <summary>Onaylı kural kümesi: FR-11 uygunluk sırası ve FR-12 sıralama sırası (DD-44).</summary>
    public static MatchingEngine CreateDefault() => new(
        [
            new ValidRecordsEligibilityRule(),
            new ProductEligibilityRule(),
            new UnitEligibilityRule(),
            new TimeWindowEligibilityRule(),
            new StorageConditionEligibilityRule(),
            new RejectedPairEligibilityRule(),
            new ActiveParticipantsEligibilityRule()
        ],
        [
            new PriorityRankingRule(),
            new DistanceRankingRule(),
            new NeedCreatedAtRankingRule(),
            new NeedIdRankingRule(),
            new ItemIdRankingRule()
        ]);

    /// <summary>
    /// Önerileri üretir.
    /// </summary>
    /// <param name="items">Eşleştirmeye giren kalemler (kaydedilmiş).</param>
    /// <param name="needs">Eşleştirmeye giren açık talepler (kaydedilmiş).</param>
    /// <param name="existingAllocations">Bütün mevcut tahsisler (her durumda): aktif, teslim edilen ve başarısız miktarlar ile reddedilmiş ikililer buradan çıkarılır.</param>
    /// <param name="nowUtc">İşlemin tek <c>nowUtc</c> değeri; UTC olmalıdır.</param>
    /// <returns>Sıralama düzeninde, miktarı sıfırdan büyük öneriler.</returns>
    /// <exception cref="ArgumentException"><paramref name="nowUtc"/> UTC değilse.</exception>
    /// <exception cref="QuantityInvariantException">Bir aday için kalem veya talep miktarı tutarsızsa.</exception>
    public IReadOnlyList<MatchProposalDraft> Match(
        IReadOnlyCollection<MatchingItem> items,
        IReadOnlyCollection<MatchingNeed> needs,
        IEnumerable<AllocationEntry> existingAllocations,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(needs);
        ArgumentNullException.ThrowIfNull(existingAllocations);

        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("nowUtc UTC olmalıdır; tarih dönüştürülmez.", nameof(nowUtc));
        }

        var entries = existingAllocations.ToList();
        var context = new MatchingContext(
            nowUtc,
            entries.Where(e => e.Status == AllocationStatus.Rejected)
                .Select(e => (e.DonationItemId, e.NeedRequestId))
                .ToHashSet());

        var candidates = needs
            .SelectMany(_ => items, (need, item) => new MatchCandidate(item, need))
            .Where(candidate => _eligibilityRules.All(rule => rule.IsEligible(candidate, context)))
            .ToList();
        candidates.Sort(CompareCandidates);

        var proposals = new List<MatchProposalDraft>();
        foreach (var candidate in candidates)
        {
            var item = candidate.Item.Item;
            var need = candidate.Need.Need;

            var itemQuantities = QuantityLedger.ForItem(item.Id, item.TotalQuantity, entries);
            QuantityLedger.EnsureConsistent(itemQuantities);
            var needQuantities = QuantityLedger.ForNeed(need.Id, need.RequestedQuantity, entries);
            QuantityLedger.EnsureConsistent(needQuantities);

            var quantity = Math.Min(itemQuantities.Remaining, needQuantities.OpenCapacity);
            if (quantity <= 0)
            {
                continue;
            }

            proposals.Add(new MatchProposalDraft(
                item.Id, need.Id, quantity, need.Priority!.Value, candidate.Distance, need.CreatedAt));

            // Aynı çalıştırmada önerilen miktar sonraki adayların hesabında anında düşülür (kaydedilmemiş aday: Id = 0).
            entries.Add(new AllocationEntry(0, item.Id, need.Id, quantity, AllocationStatus.Proposed));
        }

        return proposals.AsReadOnly();
    }

    private int CompareCandidates(MatchCandidate x, MatchCandidate y)
    {
        foreach (var rule in _rankingRules)
        {
            var result = rule.Compare(x, y);
            if (result != 0)
            {
                return result;
            }
        }

        // Kural kümesi ne olursa olsun sonuç deterministik kalsın: kalıcı kimlikler son eşitlik bozucudur (NFR-04).
        var byNeed = x.Need.Need.Id.CompareTo(y.Need.Need.Id);
        return byNeed != 0 ? byNeed : x.Item.Item.Id.CompareTo(y.Item.Item.Id);
    }
}
