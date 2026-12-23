namespace FoodCycle.Business.Security;

/// <summary>
/// Parola doğrulamasının sonucu (DD-17, DD-43). İlk sürümde 600.000 altındaki eski özetler kabul edilmediği için
/// "başarılı ama yeniden özetlenmeli" diye bir sonuç yoktur; parola özetini güncelleyen bir akış da yoktur.
/// </summary>
public enum PasswordVerificationResult
{
    /// <summary>Özet geçerli biçimdedir ve parola eşleşmedi (veya parola doğrulanabilir uzunlukta değil).</summary>
    Failed,

    /// <summary>Özet geçerli biçimdedir ve parola eşleşti.</summary>
    Success,

    /// <summary>
    /// Saklanan özet beklenen biçimde değildir: bozuk, çok uzun, desteklenmeyen sürüm veya algoritma, ya da iterasyonu
    /// kabul aralığının (600.000–2.000.000) dışında. Bu durumda PBKDF2 hesabı yapılmaz.
    /// </summary>
    MalformedHash
}
