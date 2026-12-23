namespace FoodCycle.Business.Security;

/// <summary>Parola özetleme ve doğrulama sözleşmesi (BR-17, DD-17, DD-43).</summary>
public interface IPasswordHasher
{
    /// <summary>Parolanın yeni, rastgele tuzlu özetini üretir; saklanacak değer budur, parolanın kendisi değildir.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> null ise.</exception>
    /// <exception cref="ArgumentException">Parola boşsa veya izin verilen uzunluğu (128 karakter) aşıyorsa. Mesaj parolayı içermez.</exception>
    string Hash(string password);

    /// <summary>
    /// Parolayı saklanan özetle karşılaştırır. Biçim ve sınırlar PBKDF2 hesabından önce doğrulanır; bozuk özet için
    /// istisna değil <see cref="PasswordVerificationResult.MalformedHash"/> döner.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> null ise.</exception>
    PasswordVerificationResult Verify(string password, string storedHash);
}
