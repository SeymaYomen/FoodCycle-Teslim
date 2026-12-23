using FoodCycle.Business.Auditing;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;

namespace FoodCycle.Business.Fulfillment;

/// <summary>
/// Bağış kalemi ve ihtiyaç talebi görünümlerinde her tahsisin kendi durumunu gösteren salt okunur satır (FR-07, AT-25).
/// Kurum adı, adres veya sorun açıklaması taşımaz; yalnızca durum ve işaretleri taşır (DD-49).
/// </summary>
/// <param name="AllocationId">Tahsis kimliği.</param>
/// <param name="Status">Kayıtlı durum; listeleme durumu değiştirmez (NFR-12).</param>
/// <param name="Quantity">Tahsis miktarı (kalemin birimiyle).</param>
/// <param name="ReservedUntil">Rezervasyon sonu (UTC).</param>
/// <param name="IsOverdueUnprocessed">
/// Son tarih geçmiş, durum otomatik süre aşımına tabi, ama süre aşımı işlemi henüz çalışmamış (<see cref="ReservationPolicy.Assess"/>).
/// </param>
/// <param name="IsInDelivery">Gıda gönüllüde veya kurumda, onay bekleniyor (<c>PickedUp</c> veya <c>AwaitingConfirmation</c>).</param>
/// <param name="HasProblemReport">Admin tahsis için durumu değiştirmeyen bir sorun kaydı girmiştir (DD-04, FR-28).</param>
public sealed record AllocationLine(
    int AllocationId,
    AllocationStatus Status,
    decimal Quantity,
    DateTime ReservedUntil,
    bool IsOverdueUnprocessed,
    bool IsInDelivery,
    bool HasProblemReport);

/// <summary>Tahsis satırlarını, süre aşımı politikasını yeniden yazmadan <see cref="ReservationPolicy"/> ile üretir.</summary>
internal static class AllocationLines
{
    public static IReadOnlyList<AllocationLine> For(
        IEnumerable<Allocation> allocations,
        Func<int, DonationItem> itemOf,
        IAuditEventRepository auditEvents,
        DateTime nowUtc) =>
        allocations
            .OrderBy(allocation => allocation.Id)
            .Select(allocation => new AllocationLine(
                allocation.Id,
                allocation.Status,
                allocation.Quantity,
                allocation.ReservedUntil,
                ReservationPolicy.Assess(allocation, itemOf(allocation.DonationItemId), nowUtc).IsExpirable,
                allocation.Status is AllocationStatus.PickedUp or AllocationStatus.AwaitingConfirmation,
                auditEvents.GetByEntity(AuditEntityTypes.Allocation, allocation.Id)
                    .Any(auditEvent => auditEvent.Action == AuditActions.ReportDeliveryProblem)))
            .ToList()
            .AsReadOnly();
}
