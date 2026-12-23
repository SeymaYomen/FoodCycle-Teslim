namespace FoodCycle.UI.Common;

/// <summary>
/// Business UTC zaman kullanır; kullanıcı yerel saatle girer ve görür. Dönüşüm yalnızca burada yapılır. İş kararları (süre aşımı, son tarih) için
/// arayüz saati kullanılmaz; o kararlar Business'ta güvenilir saatle verilir.
/// </summary>
internal static class TimeDisplay
{
    public const string DateTimeFormat = "dd.MM.yyyy HH:mm";

    public static DateTime ToLocal(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();

    public static DateTime? ToLocal(DateTime? utc) => utc is { } value ? ToLocal(value) : null;

    /// <summary>Kullanıcının seçtiği yerel zamanı UTC'ye çevirir (DateEdit değeri <see cref="DateTimeKind.Unspecified"/> gelir).</summary>
    public static DateTime ToUtc(DateTime local) =>
        local.Kind == DateTimeKind.Utc ? local : DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();

    public static DateTime? ToUtc(DateTime? local) => local is { } value ? ToUtc(value) : null;
}
