using System.Security.Cryptography;

namespace FoodCycle.Business.Security;

/// <summary>
/// PBKDF2-HMAC-SHA256 ile parola özetleme (BR-17, DD-17, R-05/DD-43): her özet için 16 bayt kriptografik rastgele tuz,
/// 600.000 iterasyon, 32 bayt çıktı; karşılaştırma sabit sürelidir. Parola Unicode normalizasyonuna uğramaz (UTF-8).
/// </summary>
/// <remarks>
/// <para>
/// Üretim parametreleri sabittir: iterasyon sayısı veren bir yapıcı veya ayar yoktur. Parola ve özet hiçbir istisna
/// mesajına yazılmaz. .NET dizeleri bellekten silinemez; bu bilinen bir sınırlamadır.
/// </para>
/// <para>
/// Doğrulama, PBKDF2 hesabından önce biçimi ve sınırları denetler; 600.000'in altındaki eski özetler kabul edilmez
/// (<see cref="PasswordVerificationResult.MalformedHash"/>). Parola özetini yükselten veya güncelleyen bir akış yoktur.
/// </para>
/// </remarks>
public sealed class PasswordHasher : IPasswordHasher
{
    /// <inheritdoc />
    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length == 0)
        {
            throw new ArgumentException("Parola boş olamaz.", nameof(password));
        }

        if (password.Length > PasswordHashFormat.MaxPasswordLength)
        {
            throw new ArgumentException(
                $"Parola en çok {PasswordHashFormat.MaxPasswordLength} karakter olabilir.",
                nameof(password));
        }

        var salt = RandomNumberGenerator.GetBytes(PasswordHashFormat.SaltSize);
        Span<byte> derived = stackalloc byte[PasswordHashFormat.HashSize];
        try
        {
            Rfc2898DeriveBytes.Pbkdf2(
                password.AsSpan(), salt, derived, PasswordHashFormat.Iterations, HashAlgorithmName.SHA256);
            return PasswordHashFormat.Format(salt, derived);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(derived);
        }
    }

    /// <inheritdoc />
    public PasswordVerificationResult Verify(string password, string storedHash)
    {
        ArgumentNullException.ThrowIfNull(password);

        // Önce biçim ve sınırlar: geçersiz özet için pahalı PBKDF2 hesabı yapılmaz.
        if (!PasswordHashFormat.TryParse(storedHash, out var iterations, out var salt, out var expected))
        {
            return PasswordVerificationResult.MalformedHash;
        }

        if (password.Length == 0 || password.Length > PasswordHashFormat.MaxPasswordLength)
        {
            return PasswordVerificationResult.Failed;
        }

        Span<byte> derived = stackalloc byte[PasswordHashFormat.HashSize];
        try
        {
            Rfc2898DeriveBytes.Pbkdf2(password.AsSpan(), salt, derived, iterations, HashAlgorithmName.SHA256);
            return CryptographicOperations.FixedTimeEquals(derived, expected)
                ? PasswordVerificationResult.Success
                : PasswordVerificationResult.Failed;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(derived);
        }
    }
}
