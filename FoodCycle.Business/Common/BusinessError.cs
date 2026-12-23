using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.Common;

/// <summary>
/// Başarısız bir Business işleminin hatası: kontrollü <see cref="Code"/>, kullanıcıya gösterilecek Türkçe
/// <see cref="Message"/> ve varsa alan bazlı hatalar (FR-27, NFR-05, DD-41).
/// </summary>
/// <remarks>Teknik istisna metni <see cref="Message"/> içine konmaz.</remarks>
public sealed class BusinessError
{
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="code"/> tanımlı bir değer değilse.</exception>
    /// <exception cref="ArgumentException"><paramref name="message"/> null, boş veya yalnızca boşluksa.</exception>
    public BusinessError(BusinessErrorCode code, string message, IReadOnlyList<ValidationError>? fieldErrors = null)
    {
        if (!Enum.IsDefined(code))
        {
            throw new ArgumentOutOfRangeException(nameof(code), code, "Tanımsız hata kodu.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Code = code;
        Message = message;
        FieldErrors = fieldErrors is null ? [] : fieldErrors.ToArray();
    }

    public BusinessErrorCode Code { get; }

    /// <summary>Kullanıcıya gösterilecek, boş olmayan Türkçe açıklama.</summary>
    public string Message { get; }

    /// <summary>Alan bazlı doğrulama hataları; yoksa boş.</summary>
    public IReadOnlyList<ValidationError> FieldErrors { get; }
}
