using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.Security;

/// <summary>
/// Yeni parolalar için ortak kural (DD-49): en az <see cref="MinCodePoints"/> Unicode kod noktası, en çok
/// <see cref="PasswordHashFormat.MaxPasswordLength"/> UTF-16 kod birimi. Karmaşıklık kuralı yoktur.
/// </summary>
/// <remarks>
/// <para>
/// Parola kırpılmaz ve normalize edilmez: baştaki, sondaki ve aradaki boşluklar parolanın parçasıdır ve sayılır. Kod noktası sayımı
/// <see cref="string.EnumerateRunes"/> ile yapılır; bir vekil çifti (ör. emoji) tek kod noktasıdır, eşlenmemiş vekil bir kod noktası sayılır.
/// Üst sınır UTF-16 kod birimiyle ölçülür (giriş ve özetleme ile aynı ölçü).
/// </para>
/// <para>
/// Kural yalnızca yeni parola belirlenirken (ilk kurulum, kullanıcı oluşturma) uygulanır. Girişte uygulanmaz; daha önce oluşturulmuş daha kısa
/// parolalı hesaplar giriş yapabilmeye devam eder. Hata mesajları parolayı içermez.
/// </para>
/// </remarks>
public static class PasswordPolicy
{
    /// <summary>Yeni parolanın en az uzunluğu (Unicode kod noktası).</summary>
    public const int MinCodePoints = 15;

    /// <summary>Yeni parolanın en çok uzunluğu (UTF-16 kod birimi).</summary>
    public const int MaxUtf16Length = PasswordHashFormat.MaxPasswordLength;

    /// <summary>Parolayı sınar; uygunsa <c>null</c>, değilse <paramref name="field"/> alanına bağlı hata döner.</summary>
    public static ValidationError? Validate(string? password, string field = "password")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);

        if (string.IsNullOrEmpty(password))
        {
            return new ValidationError(field, "Parola boş olamaz.");
        }

        if (password.Length > MaxUtf16Length)
        {
            return new ValidationError(field, $"Parola en çok {MaxUtf16Length} karakter olabilir.");
        }

        if (CountCodePoints(password) < MinCodePoints)
        {
            return new ValidationError(field, $"Parola en az {MinCodePoints} karakter olmalıdır.");
        }

        return null;
    }

    /// <summary>Parolanın Unicode kod noktası sayısı.</summary>
    public static int CountCodePoints(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var count = 0;
        foreach (var _ in password.EnumerateRunes())
        {
            count++;
        }

        return count;
    }
}
