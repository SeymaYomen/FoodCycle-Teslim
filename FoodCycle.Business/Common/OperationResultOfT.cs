using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.Common;

/// <summary>
/// Değer döndüren bir Business işleminin sonucu: başarıda <see cref="Value"/>, başarısızlıkta <see cref="BusinessError"/> (DD-41).
/// </summary>
/// <typeparam name="T">Başarılı sonucun değeri; <c>null</c> olamaz.</typeparam>
public sealed class OperationResult<T>
    where T : notnull
{
    private readonly T? _value;

    private OperationResult(T? value, BusinessError? error)
    {
        _value = value;
        Error = error;
    }

    public bool IsSuccess => Error is null;

    /// <summary>Başarısızsa hata; başarılıysa <c>null</c>.</summary>
    public BusinessError? Error { get; }

    /// <summary>Başarılı sonucun değeri.</summary>
    /// <exception cref="InvalidOperationException">Sonuç başarısızsa (programlama hatası: önce <see cref="IsSuccess"/> denetlenmelidir).</exception>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Başarısız bir sonucun değeri yoktur.");

    /// <exception cref="ArgumentNullException"><paramref name="value"/> null ise.</exception>
    public static OperationResult<T> Success(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new OperationResult<T>(value, null);
    }

    /// <exception cref="ArgumentNullException"><paramref name="error"/> null ise.</exception>
    public static OperationResult<T> Failure(BusinessError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new OperationResult<T>(default, error);
    }

    public static OperationResult<T> Failure(
        BusinessErrorCode code,
        string message,
        IReadOnlyList<ValidationError>? fieldErrors = null) =>
        Failure(new BusinessError(code, message, fieldErrors));
}
