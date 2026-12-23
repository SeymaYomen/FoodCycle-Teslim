using System.Collections.Concurrent;
using System.Globalization;
using FoodCycle.DataAccess.Rebuilding;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// .NET değerleri ile SQLite sütunları arasındaki kayıpsız dönüşümler: UTC zamanı, <c>decimal</c> ve enum. Yazma yönünde geçersiz değer
/// (UTC olmayan zaman) reddedilir; okuma yönünde bozuk metin <see cref="RebuildException"/> ile bildirilir ve hiçbir değer sessizce
/// dönüştürülmez.
/// </summary>
internal static class SqliteValues
{
    private static readonly ConcurrentDictionary<Type, HashSet<string>> EnumNames = new();

    // ---- Zaman (UTC, "O" biçimi, 28 karakter) ----

    /// <exception cref="ArgumentException">Zaman UTC değilse.</exception>
    public static string ToDb(DateTime utc)
    {
        if (utc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Zaman UTC olmalıdır; veri tabanına dönüştürülerek yazılmaz.", nameof(utc));
        }

        return utc.ToString("O", CultureInfo.InvariantCulture);
    }

    public static object ToDbOrNull(DateTime? utc) => utc is { } value ? ToDb(value) : DBNull.Value;

    public static DateTime ParseUtc(string text, string column)
    {
        if (text.Length == 28
            && DateTime.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value)
            && value.Kind == DateTimeKind.Utc)
        {
            return value;
        }

        throw Corrupt($"{column} sütunu geçerli bir UTC zamanı değil.");
    }

    // ---- decimal ----

    public static string ToDb(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    public static decimal ParseDecimal(string text, string column) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw Corrupt($"{column} sütunu geçerli bir miktar değil.");

    // ---- enum (ad olarak) ----

    public static string ToDb<T>(T value)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"{typeof(T).Name} içinde tanımlı olmayan değer yazılamaz.");
        }

        return value.ToString();
    }

    public static object ToDbOrNull<T>(T? value)
        where T : struct, Enum => value is { } defined ? ToDb(defined) : DBNull.Value;

    public static T ParseEnum<T>(string text, string column)
        where T : struct, Enum
    {
        var names = EnumNames.GetOrAdd(typeof(T), type => [.. Enum.GetNames(type)]);
        return names.Contains(text) && Enum.TryParse<T>(text, ignoreCase: false, out var value)
            ? value
            : throw Corrupt($"{column} sütunu tanımsız {typeof(T).Name} değeri içeriyor.");
    }

    public static T? ParseEnumOrNull<T>(string? text, string column)
        where T : struct, Enum => text is null ? null : ParseEnum<T>(text, column);

    // ---- e-posta anahtarı (P-14) ----

    /// <summary>
    /// E-posta karşılaştırma anahtarı (P-14, DD-46): <see cref="string.ToLowerInvariant"/>; anahtarlar sıralı (ordinal) karşılaştırılır. Sonuç çalışma
    /// kültüründen bağımsızdır. Eşleşir: ASCII harfler (<c>I</c>/<c>i</c> dahil) ve <c>Ç/ç, Ğ/ğ, Ö/ö, Ş/ş, Ü/ü</c>. Türkçe dil kuralı uygulanmaz:
    /// <c>İ</c> (U+0130) değişmez kültürde küçültülmez ve yalnızca kendisiyle eşleşir (<c>i</c> ile eşleşmez); <c>ı</c> (U+0131) yalnızca kendisiyle
    /// eşleşir (<c>I</c> ile eşleşmez). Unicode normalizasyonu (NFC/NFD) yapılmaz; kırpma çağıranın işidir.
    /// </summary>
    public static string EmailKey(string email) => email.ToLowerInvariant();

    public static RebuildException Corrupt(string message) => new(message, new FormatException(message));
}
