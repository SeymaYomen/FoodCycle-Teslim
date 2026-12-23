using System.Collections.ObjectModel;

namespace FoodCycle.Entities.Validation;

/// <summary>
/// Bir doğrulamanın sonucu: alan bazlı hataların değişmez listesi. Hata yoksa sonuç geçerlidir.
/// </summary>
public sealed class ValidationResult
{
    private readonly ReadOnlyCollection<ValidationError> _errors;

    /// <summary>Hata içermeyen, geçerli sonuç.</summary>
    public static ValidationResult Success { get; } = new([]);

    /// <exception cref="ArgumentNullException"><paramref name="errors"/> null ise.</exception>
    public ValidationResult(IEnumerable<ValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        // Savunmacı kopya: kaynak koleksiyonun sonradan değişmesi sonucu etkilemez.
        _errors = new ReadOnlyCollection<ValidationError>(errors.ToArray());
    }

    /// <summary>Hatalar, doğrulamanın ürettiği sırayla.</summary>
    public IReadOnlyList<ValidationError> Errors => _errors;

    public bool IsValid => _errors.Count == 0;
}
