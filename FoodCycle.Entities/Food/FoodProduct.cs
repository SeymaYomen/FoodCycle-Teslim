using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Entities.Food;

/// <summary>
/// Gıda kategorisinin davranışını taşıyan soyut temel sınıf (baseline §5, DD-27). Bir bağış kalemini doğrular:
/// ortak kurallar bu sınıfta tek yerde yazılır, kategoriye özgü saklama kuralı ise alt sınıflarda
/// <see cref="ValidateStorage"/> ile polimorfik olarak uygulanır.
/// </summary>
/// <remarks>
/// Doğrulama, girilen beyanların kendi içinde tutarlı olup olmadığını denetler. Saklama koşulu ve raf ömürlü
/// beyanı bağışçı beyanıdır; yazılım bunları doğrulayamaz ve gıda güvenliğini garanti etmez (DD-21).
/// Kullanıcı girdisinden doğan hatalar <see cref="ValidationResult"/> ile alan bazında bildirilir; çağıran
/// kodun hataları (geçersiz <c>nowUtc</c>, uyumsuz kategori) istisnayla bildirilir.
/// </remarks>
public abstract class FoodProduct
{
    private const string TimeLabelExpiry = "Son kullanma zamanı";
    private const string TimeLabelDelivery = "Son teslim zamanı";

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="category"/> tanımlı bir değer değilse.</exception>
    protected FoodProduct(FoodCategory category)
    {
        if (!Enum.IsDefined(category))
        {
            throw new ArgumentOutOfRangeException(nameof(category), category, "Tanımsız gıda kategorisi.");
        }

        Category = category;
    }

    public FoodCategory Category { get; }

    /// <summary>
    /// Kategoriye karşılık gelen somut tipi oluşturur (DD-27). Her kategori tam bir tipe eşlenir; eşleme,
    /// somut sınıfların <c>Supports</c> bilgisinden gelir ve tek yerde tanımlıdır.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Kategori tanımsızsa veya hiçbir tipe eşlenmemişse.</exception>
    public static FoodProduct For(FoodCategory category)
    {
        if (StandardFoodProduct.Supports(category))
        {
            return new StandardFoodProduct(category);
        }

        if (ControlledStorageFoodProduct.Supports(category))
        {
            return new ControlledStorageFoodProduct(category);
        }

        throw new ArgumentOutOfRangeException(nameof(category), category, "Bu kategori için bir gıda ürünü tipi tanımlı değildir.");
    }

    /// <summary>
    /// Kalemin kategorisine uygun tipi seçip doğrular. Kategori seçilmemişse tip seçilemeyeceği için yalnızca
    /// ortak kurallar çalışır ve kategori eksikliği de hata olarak bildirilir.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> null ise.</exception>
    /// <exception cref="ArgumentException"><paramref name="nowUtc"/> UTC değilse.</exception>
    public static ValidationResult ValidateItem(DonationItem item, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(item);
        RequireUtc(nowUtc);

        if (item.Category is { } category)
        {
            return For(category).Validate(item, nowUtc);
        }

        var errors = new List<ValidationError>();
        ValidateCommon(item, nowUtc, errors);
        return new ValidationResult(errors);
    }

    /// <summary>
    /// Kalemi doğrular. Önce ortak kurallar, sonra kategoriye özgü saklama kuralı çalışır; hiçbir kural
    /// hatada durmaz, bütün hatalar toplanır. Kalem değiştirilmez ve sistem saati okunmaz.
    /// </summary>
    /// <param name="nowUtc">Doğrulama anı; UTC olmalıdır.</param>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> null ise.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="nowUtc"/> UTC değilse veya kalemin kategorisi bu ürünün kategorisinden farklıysa.
    /// </exception>
    public ValidationResult Validate(DonationItem item, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(item);
        RequireUtc(nowUtc);

        if (item.Category is { } itemCategory && itemCategory != Category)
        {
            throw new ArgumentException(
                $"Kalemin kategorisi ({itemCategory}) bu ürünün kategorisiyle ({Category}) uyumsuz.", nameof(item));
        }

        var errors = new List<ValidationError>();
        ValidateCommon(item, nowUtc, errors);
        ValidateStorage(item, errors);
        return new ValidationResult(errors);
    }

    /// <summary>Kategoriye özgü saklama kuralı. Her somut tip bu kararı açıkça verir.</summary>
    protected abstract void ValidateStorage(DonationItem item, ICollection<ValidationError> errors);

    private static void RequireUtc(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("nowUtc UTC olmalıdır; tarih dönüştürülmez.", nameof(nowUtc));
        }
    }

    // Bütün kategoriler için ortak kurallar (FR-06); Validate ve ValidateItem aynı yordamı kullanır.
    // Hata sırası sabittir (deterministik).
    private static void ValidateCommon(DonationItem item, DateTime nowUtc, List<ValidationError> errors)
    {
        if (item.Category is null)
        {
            errors.Add(new(nameof(DonationItem.Category), "Gıda kategorisi seçilmelidir."));
        }

        if (string.IsNullOrWhiteSpace(item.ProductName))
        {
            errors.Add(new(nameof(DonationItem.ProductName), "Ürün adı girilmelidir."));
        }

        if (item.TotalQuantity <= 0)
        {
            errors.Add(new(nameof(DonationItem.TotalQuantity), "Miktar sıfırdan büyük olmalıdır."));
        }
        else if (item.Unit is Unit.Adet or Unit.Paket && decimal.Truncate(item.TotalQuantity) != item.TotalQuantity)
        {
            errors.Add(new(nameof(DonationItem.TotalQuantity), "Adet ve Paket birimlerinde miktar tam sayı olmalıdır."));
        }

        if (item.Unit is null)
        {
            errors.Add(new(nameof(DonationItem.Unit), "Birim seçilmelidir."));
        }

        if (item.StorageCondition is null)
        {
            errors.Add(new(nameof(DonationItem.StorageCondition), "Saklama koşulu seçilmelidir."));
        }

        if (item.ExpiryAt is null && item.DeliveryDeadline is null)
        {
            errors.Add(new(
                nameof(DonationItem.ExpiryAt),
                "En az bir zaman alanı (son kullanma/teslim zamanı) girilmelidir; yalnızca üretim tarihi yeterli değildir."));
        }

        ValidateTime(item.ExpiryAt, nameof(DonationItem.ExpiryAt), TimeLabelExpiry, nowUtc, errors);
        ValidateTime(item.DeliveryDeadline, nameof(DonationItem.DeliveryDeadline), TimeLabelDelivery, nowUtc, errors);
    }

    // Tarihler sessizce dönüştürülmez: UTC olmayan değer hata üretir ve karşılaştırılmaz.
    private static void ValidateTime(DateTime? value, string field, string label, DateTime nowUtc, List<ValidationError> errors)
    {
        if (value is not { } time)
        {
            return;
        }

        if (time.Kind != DateTimeKind.Utc)
        {
            errors.Add(new(field, $"{label} UTC olmalıdır."));
            return;
        }

        if (time <= nowUtc)
        {
            errors.Add(new(field, $"{label} geçmiş olamaz (kayıt anından sonra olmalıdır)."));
        }
    }
}
