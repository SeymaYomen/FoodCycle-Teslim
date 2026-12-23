using FoodCycle.Entities.Allocations;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Common;

/// <summary>
/// Tahsisin kayıtlı durumundan ve kayıtlı zamanlarından süreç çizelgesi üretir. Bu bir görselleştirmedir, durum makinesi değildir: yeni durum veya
/// geçiş üretmez, kaydedilmemiş bir adımı gerçekleşmiş göstermez. Ret, iptal, süre dolması ve başarısız teslimat olağan yolun dışında ayrı bir
/// kapanış adımı olarak gösterilir; sonraki adımlar "kaydedilmedi" olarak işaretlenir. Yazılım fiziksel olayları doğrulamadığından (R-11) not,
/// adımın gerçekleşmediğini değil, kaydının bulunmadığını söyler.
/// </summary>
public static class DeliveryTimeline
{
    public const string ProposedStep = "Öneri oluşturuldu";
    public const string AcceptedStep = "Teklif kabul edildi";
    public const string AssignedStep = "Gönüllü atandı";
    public const string PickedUpStep = "Gıda teslim alındı";
    public const string DroppedOffStep = "Gıda alıcıya bırakıldı";
    public const string ConfirmedStep = "Alıcı teslimi onayladı";

    public const string WaitingNote = "Bekleniyor";
    public const string NotReachedNote = "Kaydedilmedi";
    public const string OverdueNote = "Rezervasyon süresi doldu, henüz işlenmedi";

    public static IReadOnlyList<TimelineStep> For(AllocationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        var accepted = row.AcceptedAt is not null || row.AssignedAt is not null || row.Status is AllocationStatus.Accepted
            or AllocationStatus.Assigned or AllocationStatus.PickedUp or AllocationStatus.AwaitingConfirmation or AllocationStatus.Delivered
            or AllocationStatus.DeliveryFailed;
        var main = new (string Label, bool Done, DateTime? Time)[]
        {
            (ProposedStep, true, row.CreatedAt),
            (AcceptedStep, accepted, row.AcceptedAt),
            (AssignedStep, row.AssignedAt is not null, row.AssignedAt),
            (PickedUpStep, row.PickedUpAt is not null, row.PickedUpAt),
            (DroppedOffStep, row.DroppedOffAt is not null, row.DroppedOffAt),
            (ConfirmedStep, row.ConfirmedAt is not null, row.ConfirmedAt)
        };

        // Kayıtlar sırayla oluştuğundan gerçekleşen adımlar baştan kesintisiz bir dizidir.
        var doneCount = 0;
        while (doneCount < main.Length && main[doneCount].Done)
        {
            doneCount++;
        }

        var steps = main.Take(doneCount).Select(step => new TimelineStep(step.Label, TimelineState.Done, step.Time)).ToList();
        if (EndedLabel(row.Status) is { } ended)
        {
            steps.Add(new TimelineStep(ended, TimelineState.Ended, row.EndedAt, Failed: row.Status == AllocationStatus.DeliveryFailed));
            steps.AddRange(main.Skip(doneCount).Select(step => new TimelineStep(step.Label, TimelineState.NotReached, null, NotReachedNote)));
            return steps;
        }

        for (var index = doneCount; index < main.Length; index++)
        {
            var current = index == doneCount;
            var note = current ? (row.IsOverdueUnprocessed ? OverdueNote : WaitingNote) : null;
            steps.Add(new TimelineStep(main[index].Label, current ? TimelineState.Current : TimelineState.Pending, null, note));
        }

        return steps;
    }

    /// <summary>Kayıtlı duruma göre sıradaki işlemin açıklaması. Yetkiyi ve geçerliliği Business denetler; metin yalnızca yol gösterir.</summary>
    public static string NextStep(AllocationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        var text = row.Status switch
        {
            AllocationStatus.Proposed or AllocationStatus.Accepted or AllocationStatus.Assigned when row.IsOverdueUnprocessed =>
                "Rezervasyon süresi doldu. Tahsis; eşleştirme çalıştırıldığında veya bu tahsis kabul edilmek, üstlenilmek ya da teslim alınmak "
                + "istendiğinde \"Süresi doldu\" olarak işlenir.",
            AllocationStatus.Proposed => "Alıcı kurumun teklifi kabul etmesi veya reddetmesi bekleniyor.",
            AllocationStatus.Accepted => "Bir gönüllünün teslimat görevini üstlenmesi bekleniyor.",
            AllocationStatus.Assigned =>
                "Gönüllünün gıdayı bağışçıdan alıp \"Teslim aldım\" kaydını yapması bekleniyor. Bu kayıt rezervasyon sonundan önce yapılmazsa "
                + "tahsisin süresi dolabilir (R-11).",
            AllocationStatus.PickedUp => "Gönüllünün gıdayı alıcı kuruma bırakıp \"Teslim ettim\" kaydını yapması bekleniyor.",
            AllocationStatus.AwaitingConfirmation => "Alıcı kurumun teslimi onaylaması bekleniyor.",
            AllocationStatus.Delivered => "Süreç tamamlandı; onaylanan miktar talepten düşüldü.",
            AllocationStatus.Rejected => "İşlem yok. Teklif reddedildi; aynı bağış kalemi ve talep yeniden önerilmez.",
            AllocationStatus.Cancelled => "İşlem yok. Tahsis iptal edildi; rezerve edilen miktar yeniden kullanılabilir.",
            AllocationStatus.Expired => "İşlem yok. Rezervasyon süresi doldu; rezerve edilen miktar yeniden kullanılabilir.",
            AllocationStatus.DeliveryFailed =>
                "İşlem yok. Başarısız teslimat kapatıldı; miktar stoğa dönmez ve talebin açık kapasitesi yeniden açılır.",
            _ => "Bu durum için açıklama yok."
        };

        return row.HasProblemReport && row.Status is AllocationStatus.PickedUp or AllocationStatus.AwaitingConfirmation
            ? text + " Bu teslimat için sorun kaydı var; gerekirse yönetici başarısız teslimatı kapatabilir."
            : text;
    }

    private static string? EndedLabel(AllocationStatus status) => status switch
    {
        AllocationStatus.Rejected => "Teklif reddedildi",
        AllocationStatus.Cancelled => "Tahsis iptal edildi",
        AllocationStatus.Expired => "Rezervasyon süresi doldu",
        AllocationStatus.DeliveryFailed => "Teslimat başarısız olarak kapatıldı",
        _ => null
    };
}
