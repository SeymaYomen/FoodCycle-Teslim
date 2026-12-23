using FoodCycle.Business.Common;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.Fulfillment;

/// <summary>
/// Yöneticinin yazdığı serbest metin alanları (gerekçe, sorun açıklaması, bilgi kaynağı): kırpılır, boş olamaz ve denetim kaydı
/// açıklamasına sığacak uzunlukla sınırlıdır (<c>AuditEventFactory.MaxDescriptionLength</c>). İçerik yazılım tarafından doğrulanmaz.
/// </summary>
internal static class FreeText
{
    public const int MaxReasonLength = 200;
    public const int MaxSourceLength = 100;

    /// <summary>Metni kırpar; boş veya fazla uzunsa <c>Validation</c> hatası döner.</summary>
    public static BusinessError? TryNormalize(string? value, string field, string label, int maxLength, bool required, out string normalized)
    {
        normalized = value?.Trim() ?? string.Empty;

        if (normalized.Length == 0)
        {
            return required
                ? Invalid(field, $"{label} girilmelidir.")
                : null;
        }

        return normalized.Length > maxLength
            ? Invalid(field, $"{label} en çok {maxLength} karakter olabilir.")
            : null;
    }

    public static BusinessError Invalid(string field, string message) =>
        new(BusinessErrorCode.Validation, "Girilen bilgiler geçersiz. Lütfen işaretli alanları düzeltin.", [new ValidationError(field, message)]);
}
