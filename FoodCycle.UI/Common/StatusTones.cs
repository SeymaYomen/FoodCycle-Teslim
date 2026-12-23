using FoodCycle.Business.Accounting;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Requests;

namespace FoodCycle.UI.Common;

/// <summary>Durum rozetinin anlam grubu. Renk her zaman durumun metniyle birlikte gösterilir; durum yalnızca renkle ayırt edilmez.</summary>
public enum StatusTone
{
    /// <summary>Karar veya yanıt bekleniyor (ör. önerildi).</summary>
    Pending,

    /// <summary>Kabul edildi, sıradaki adım bekleniyor.</summary>
    Info,

    /// <summary>Gönüllü atandı.</summary>
    Assigned,

    /// <summary>Gıda yolda veya onay bekliyor.</summary>
    Progress,

    /// <summary>Olumlu sonuç veya etkin kayıt (teslim edildi, açık, aktif).</summary>
    Success,

    /// <summary>Başarısız sonuç.</summary>
    Danger,

    /// <summary>Kapanmış veya etkin olmayan kayıt (reddedildi, iptal, süresi doldu, kapalı, pasif).</summary>
    Neutral
}

/// <summary>Durumunu rozetle gösteren tablo satırı. Ton, Türkçe metinden değil durum değerinden türetilir.</summary>
public interface IStatusRow
{
    StatusTone Tone { get; }
}

/// <summary>Durum değerlerinden rozet tonuna eşleme. Yalnızca görünümdür; durum kararı vermez.</summary>
public static class StatusTones
{
    public static StatusTone Of(AllocationStatus status) => status switch
    {
        AllocationStatus.Proposed => StatusTone.Pending,
        AllocationStatus.Accepted => StatusTone.Info,
        AllocationStatus.Assigned => StatusTone.Assigned,
        AllocationStatus.PickedUp or AllocationStatus.AwaitingConfirmation => StatusTone.Progress,
        AllocationStatus.Delivered => StatusTone.Success,
        AllocationStatus.DeliveryFailed => StatusTone.Danger,
        _ => StatusTone.Neutral
    };

    public static StatusTone Of(DonationDisplayStatus status) => status switch
    {
        DonationDisplayStatus.Open or DonationDisplayStatus.Completed => StatusTone.Success,
        DonationDisplayStatus.InProgress => StatusTone.Info,
        DonationDisplayStatus.PartiallyDelivered => StatusTone.Progress,
        _ => StatusTone.Neutral
    };

    public static StatusTone Of(NeedRequestStatus status) => status == NeedRequestStatus.Open ? StatusTone.Success : StatusTone.Neutral;

    public static StatusTone OfActive(bool isActive) => isActive ? StatusTone.Success : StatusTone.Neutral;

    /// <summary>
    /// Yalnızca durum değeri taşımayan yerler için (ör. özet kartındaki durum adı): metin, durum değerlerinin görünen adlarıyla karşılaştırılır.
    /// Tanınmayan metin nötr gösterilir.
    /// </summary>
    public static StatusTone OfDisplayName(string? text)
    {
        foreach (var status in Enum.GetValues<AllocationStatus>())
        {
            if (DisplayNames.Of(status) == text)
            {
                return Of(status);
            }
        }

        foreach (var status in Enum.GetValues<DonationDisplayStatus>())
        {
            if (DisplayNames.Of(status) == text)
            {
                return Of(status);
            }
        }

        foreach (var status in Enum.GetValues<NeedRequestStatus>())
        {
            if (DisplayNames.Of(status) == text)
            {
                return Of(status);
            }
        }

        return StatusTone.Neutral;
    }
}
