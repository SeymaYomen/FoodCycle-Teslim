using System.Globalization;

namespace FoodCycle.Business.Security;

/// <summary>
/// Parola özeti saklama biçimi ve sınırları (DD-43):
/// <c>FCPBKDF2$1$SHA256$600000$&lt;tuz-base64&gt;$&lt;özet-base64&gt;</c>. Yalnızca <see cref="PasswordHasher"/> kullanır;
/// iterasyon sayısı yapılandırılamaz ve bu sınıf paket dışına açılmaz.
/// </summary>
internal static class PasswordHashFormat
{
    public const string Identifier = "FCPBKDF2";
    public const string Version = "1";
    public const string Algorithm = "SHA256";

    /// <summary>Üretim iterasyon sayısı (OWASP, PBKDF2-HMAC-SHA256).</summary>
    public const int Iterations = 600_000;

    /// <summary>Doğrulamada kabul edilen en düşük iterasyon: altındaki eski veya zayıf özetler başarılı giriş sağlamaz.</summary>
    public const int MinIterations = 600_000;

    /// <summary>Doğrulamada kabul edilen en yüksek iterasyon (aşırı pahalı hesabı önleyen üst sınır).</summary>
    public const int MaxIterations = 2_000_000;

    public const int SaltSize = 16;
    public const int HashSize = 32;
    public const int MaxStoredLength = 256;
    public const int MaxPasswordLength = 128;

    private const int Components = 6;
    private const int SaltBase64Length = 24; // 16 bayt
    private const int HashBase64Length = 44; // 32 bayt

    public static string Format(ReadOnlySpan<byte> salt, ReadOnlySpan<byte> hash) =>
        string.Join(
            '$',
            Identifier,
            Version,
            Algorithm,
            Iterations.ToString(CultureInfo.InvariantCulture),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(hash));

    /// <summary>
    /// Saklanan değeri çözer. Hiçbir koşulda PBKDF2 hesabı yapmaz ve istisna fırlatmaz; yalnızca tam biçime uyan,
    /// kanonik (yuvarlak gidiş-dönüşlü) değerleri kabul eder.
    /// </summary>
    public static bool TryParse(string? stored, out int iterations, out byte[] salt, out byte[] hash)
    {
        iterations = 0;
        salt = [];
        hash = [];

        if (string.IsNullOrEmpty(stored) || stored.Length > MaxStoredLength)
        {
            return false;
        }

        var parts = stored.Split('$');
        if (parts.Length != Components
            || parts[0] != Identifier
            || parts[1] != Version
            || parts[2] != Algorithm)
        {
            return false;
        }

        if (!int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedIterations)
            || parsedIterations < MinIterations
            || parsedIterations > MaxIterations
            || parts[3] != parsedIterations.ToString(CultureInfo.InvariantCulture))
        {
            return false;
        }

        if (!TryDecode(parts[4], SaltSize, SaltBase64Length, out var parsedSalt)
            || !TryDecode(parts[5], HashSize, HashBase64Length, out var parsedHash))
        {
            return false;
        }

        iterations = parsedIterations;
        salt = parsedSalt;
        hash = parsedHash;
        return true;
    }

    private static bool TryDecode(string text, int byteCount, int charCount, out byte[] bytes)
    {
        bytes = [];
        if (text.Length != charCount)
        {
            return false;
        }

        var buffer = new byte[byteCount];
        if (!Convert.TryFromBase64String(text, buffer, out var written) || written != byteCount)
        {
            return false;
        }

        // Boşluk, URL-güvenli alfabe veya kanonik olmayan dolgu kabul edilmez.
        if (!string.Equals(Convert.ToBase64String(buffer), text, StringComparison.Ordinal))
        {
            return false;
        }

        bytes = buffer;
        return true;
    }
}
