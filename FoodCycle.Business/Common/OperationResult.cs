using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.Common;

/// <summary>
/// Değer döndürmeyen bir Business işleminin sonucu: başarı veya <see cref="BusinessError"/> (DD-41).
/// İstisna yalnızca programlama ve altyapı hataları içindir.
/// </summary>
public sealed class OperationResult
{
    private static readonly OperationResult SuccessResult = new(null);

    private OperationResult(BusinessError? error)
    {
        Error = error;
    }

    public bool IsSuccess => Error is null;

    /// <summary>Başarısızsa hata; başarılıysa <c>null</c>.</summary>
    public BusinessError? Error { get; }

    public static OperationResult Success() => SuccessResult;

    /// <exception cref="ArgumentNullException"><paramref name="error"/> null ise.</exception>
    public static OperationResult Failure(BusinessError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new OperationResult(error);
    }

    public static OperationResult Failure(
        BusinessErrorCode code,
        string message,
        IReadOnlyList<ValidationError>? fieldErrors = null) =>
        Failure(new BusinessError(code, message, fieldErrors));
}
