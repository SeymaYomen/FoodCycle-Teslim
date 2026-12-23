using FoodCycle.Entities.Allocations;

namespace FoodCycle.Business.Reservations;

/// <summary>Süre aşımıyla <c>Expired</c> yapılan bir tahsis (DD-24, DD-40).</summary>
/// <param name="AllocationId">Kalıcı tahsis kimliği.</param>
/// <param name="PreviousStatus">Geçişten önceki durum (<c>Proposed</c>, <c>Accepted</c> veya <c>Assigned</c>).</param>
/// <param name="Trigger">Süreyi dolduran etkin son tarihin kaynağı.</param>
/// <param name="DeadlineUtc">Dolan etkin son tarih (UTC).</param>
public sealed record ExpiredAllocation(
    int AllocationId,
    AllocationStatus PreviousStatus,
    ExpirationTrigger Trigger,
    DateTime DeadlineUtc);

/// <summary>
/// Bir süre aşımı işleminin sonucu. İşlenecek tahsis yoksa (veya süre dolmamışsa) iki liste de boştur; bu başarılı bir sonuçtur
/// ve işlem tekrar çalıştırılabilir (DD-24).
/// </summary>
/// <param name="Expired">Bu çalıştırmada <c>Expired</c> yapılan ve olayı yazılan tahsisler, kimlik sırasıyla.</param>
/// <param name="SkippedAllocationIds">
/// Süresi dolmuş görünen ama durum koşullu güncelleme reddedildiği için (başka bir işlem tahsisi ilerletmiş) atlanan tahsisler;
/// bunlar için olay yazılmaz.
/// </param>
public sealed record ExpirationResult(
    IReadOnlyList<ExpiredAllocation> Expired,
    IReadOnlyList<int> SkippedAllocationIds);
