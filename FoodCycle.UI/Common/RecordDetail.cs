namespace FoodCycle.UI.Common;

/// <summary>Ayrıntı panelindeki bir alan: başlık ve değer.</summary>
public sealed record DetailField(string Label, string Value);

/// <summary>Süreç çizelgesindeki bir adımın durumu. Her durum çizelgede simgeyle ve metinle de belirtilir; yalnızca renge dayanmaz.</summary>
public enum TimelineState
{
    /// <summary>Gerçekleşti (kayıt var).</summary>
    Done,

    /// <summary>Sıradaki adım; bekleniyor.</summary>
    Current,

    /// <summary>Henüz sırası gelmedi.</summary>
    Pending,

    /// <summary>Süreç bu adımda olağan yolun dışında kapandı (ret, iptal, süre dolması, başarısız teslimat).</summary>
    Ended,

    /// <summary>Süreç kapandığı için gerçekleşmeyecek.</summary>
    NotReached
}

/// <summary>
/// Süreç çizelgesinde bir adım. <paramref name="Time"/> yalnızca kayıtlı bir zaman varsa doludur (yerel saat). <paramref name="Failed"/>
/// kapanış adımının başarısız teslimat olduğunu belirtir (ret, iptal ve süre dolması başarısızlık olarak çizilmez).
/// </summary>
public sealed record TimelineStep(string Label, TimelineState State, DateTime? Time, string? Note = null, bool Failed = false);

/// <summary>
/// Seçili kaydın ayrıntı paneli içeriği. Yalnızca Business'tan gelmiş değerlerin biçimlendirilmiş hâlidir; durum veya miktar hesaplamaz.
/// </summary>
public sealed record RecordDetail(
    string Title,
    string StatusText,
    StatusTone Tone,
    IReadOnlyList<DetailField> Fields,
    IReadOnlyList<TimelineStep>? Timeline = null,
    string? NextStep = null,
    string? Explanation = null);
