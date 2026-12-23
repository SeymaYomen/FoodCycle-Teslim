using FoodCycle.Business.Reservations;
using FoodCycle.Entities.Requests;

namespace FoodCycle.Business.Matching;

/// <summary>
/// Kaydedilmiş bir eşleştirme önerisi (<c>Proposed</c> tahsis) ve gerekçesi (FR-14): gerekçe değerleri sıralamada kullanılan
/// değerlerin aynısıdır.
/// </summary>
/// <param name="AllocationId">Kaydedilen tahsisin kalıcı kimliği.</param>
/// <param name="Distance">Bağışçı ile alıcı arasındaki X/Y düzlemsel uzaklık; kilometre değildir.</param>
/// <param name="NeedCreatedAt">Talebin oluşturulma zamanı (UTC).</param>
/// <param name="ReservedUntil">Rezervasyonun sonu: <c>nowUtc + 24 saat</c> (DD-40).</param>
public sealed record MatchProposal(
    int AllocationId,
    int DonationItemId,
    int NeedRequestId,
    decimal Quantity,
    Priority Priority,
    double Distance,
    DateTime NeedCreatedAt,
    DateTime ReservedUntil);

/// <summary>Bir eşleştirme çalıştırmasının sonucu.</summary>
/// <param name="Proposals">Bu çalıştırmada oluşturulan öneriler, değerlendirme sırasıyla. Boş olabilir (uygun aday veya miktar yok).</param>
/// <param name="ExpiredBeforeMatching">Eşleştirmeden önce süre aşımı işlemiyle <c>Expired</c> yapılan tahsisler (DD-24).</param>
public sealed record MatchingResult(
    IReadOnlyList<MatchProposal> Proposals,
    IReadOnlyList<ExpiredAllocation> ExpiredBeforeMatching);
