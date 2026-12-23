using FoodCycle.Entities.Food;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Entities.Requests;

/// <summary>
/// Yardım kuruluşunun belirli bir ürün ve kategori için ihtiyaç talebi (baseline §5, DD-18).
/// </summary>
/// <remarks>
/// <para>
/// Talep, eksik girdiyle taslak olarak oluşturulabilir ve taslak alanları sonradan güncellenebilir (DD-31 ilkesi).
/// Oluşturucu eksik ürün bilgisi nedeniyle hata üretmez; yalnızca yapısal bütünlüğü korur (pozitif
/// <see cref="RecipientId"/>, UTC <see cref="CreatedAt"/>, negatif olmayan <see cref="Id"/>, tanımsız enum
/// değeri yok). İş kuralı doğrulaması <see cref="Validate"/> ile yapılır; geçersiz kaydın kalıcı olarak
/// saklanmasının engellenmesi Business katmanında uygulanacaktır.
/// </para>
/// <para>
/// Kurum nesnesi değil yalnızca <see cref="RecipientId"/> tutulur. Ürün adı girildiği gibi saklanır; tr-TR
/// normalizasyonu (DD-22) ve kalemle eşleştirme bu sınıfın işi değildir. Talep doğrulaması FR-09'un kendi
/// kurallarıdır; <c>FoodProduct.Validate</c> kullanılmaz ve saklama koşuluna ilişkin "raf ömürlü" beyanı
/// (<c>IsShelfStable</c>) talepte aranmaz.
/// </para>
/// <para>
/// Karşılanmamış miktar ve açık kapasite (BR-08) ile kapanma koşulu (DD-14) <c>Allocation</c> ve
/// <c>Delivery</c> gerektirdiğinden burada uygulanmaz. <see cref="Close"/> yalnızca durum geçişi mekanizmasıdır:
/// kapanma koşulunu denetlemez ve yetkilendirme sağlamaz; ne zaman çağrılacağına Business katmanı karar verir.
/// </para>
/// </remarks>
public sealed class NeedRequest
{
    private int _id;
    private FoodCategory? _category;
    private Unit? _unit;
    private Priority? _priority;
    private StorageCondition? _acceptedStorageCondition;

    /// <param name="recipientId">Talebi açan kurumun kimliği; pozitif olmalıdır.</param>
    /// <param name="createdAtUtc">Oluşturulma zamanı; <see cref="DateTimeKind.Utc"/> olmalıdır.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="recipientId"/> sıfır veya negatifse.</exception>
    /// <exception cref="ArgumentException"><paramref name="createdAtUtc"/> UTC değilse.</exception>
    public NeedRequest(int recipientId, DateTime createdAtUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recipientId);

        if (createdAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Oluşturulma zamanı UTC olmalıdır.", nameof(createdAtUtc));
        }

        RecipientId = recipientId;
        CreatedAt = createdAtUtc;
    }

    /// <summary>
    /// 0: henüz kalıcı olarak kaydedilmemiş; pozitif: kalıcı kimlik. Yalnızca oluşturulurken atanabilir.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Değer negatifse.</exception>
    public int Id
    {
        get => _id;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _id = value;
        }
    }

    /// <summary>Talebi açan kurumun kimliği.</summary>
    public int RecipientId { get; }

    /// <summary>Oluşturulma zamanı (UTC).</summary>
    public DateTime CreatedAt { get; }

    /// <summary>Gıda kategorisi; null: henüz seçilmemiş.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Değer <see cref="FoodCategory"/> içinde tanımlı değilse.</exception>
    public FoodCategory? Category
    {
        get => _category;
        set => _category = RequireDefined(value);
    }

    /// <summary>Belirli ürünün adı, girildiği gibi saklanır (DD-18, DD-22).</summary>
    public string? ProductName { get; set; }

    /// <summary>Talep edilen miktar. Pozitiflik ve birim–miktar uyumu <see cref="Validate"/> ile denetlenir (BR-01, DD-08).</summary>
    public decimal RequestedQuantity { get; set; }

    /// <summary>Miktar birimi; null: henüz seçilmemiş.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Değer <see cref="Food.Unit"/> içinde tanımlı değilse.</exception>
    public Unit? Unit
    {
        get => _unit;
        set => _unit = RequireDefined(value);
    }

    /// <summary>Öncelik; null: henüz seçilmemiş.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Değer <see cref="Requests.Priority"/> içinde tanımlı değilse.</exception>
    public Priority? Priority
    {
        get => _priority;
        set => _priority = RequireDefined(value);
    }

    /// <summary>Gerekli tarih (UTC olmalıdır); null: girilmemiş. Geçmiş tarih politikası henüz belirlenmemiştir.</summary>
    public DateTime? RequiredBy { get; set; }

    /// <summary>Kurumun kabul edebildiği saklama koşulu; null: henüz seçilmemiş. Kalemle birebir eşitlik aranır (DD-21).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Değer <see cref="Food.StorageCondition"/> içinde tanımlı değilse.</exception>
    public StorageCondition? AcceptedStorageCondition
    {
        get => _acceptedStorageCondition;
        set => _acceptedStorageCondition = RequireDefined(value);
    }

    /// <summary>Talebin durumu; <see cref="NeedRequestStatus.Open"/> ile başlar ve yalnızca <see cref="Close"/> ile değişir.</summary>
    public NeedRequestStatus Status { get; private set; } = NeedRequestStatus.Open;

    /// <summary>
    /// Talebi <see cref="NeedRequestStatus.Closed"/> yapar. Yalnızca durum geçişidir: kapanma koşulunu (DD-14)
    /// denetlemez ve yetkilendirme sağlamaz. Yeniden açma yoktur.
    /// </summary>
    /// <exception cref="InvalidOperationException">Talep zaten kapalıysa.</exception>
    public void Close()
    {
        if (Status == NeedRequestStatus.Closed)
        {
            throw new InvalidOperationException("Talep zaten kapalı.");
        }

        Status = NeedRequestStatus.Closed;
    }

    /// <summary>
    /// FR-09 kurallarını denetler; hataları sabit alan sırasıyla toplar (kategori, ürün adı, miktar, birim, öncelik,
    /// gerekli tarih, kabul edilen saklama koşulu). Bir alanın eksik olması diğerlerinin denetimini durdurmaz.
    /// Talebi değiştirmez ve tarihleri dönüştürmez.
    /// </summary>
    public ValidationResult Validate()
    {
        var errors = new List<ValidationError>();

        if (Category is null)
        {
            errors.Add(new(nameof(Category), "Gıda kategorisi seçilmelidir."));
        }

        if (string.IsNullOrWhiteSpace(ProductName))
        {
            errors.Add(new(nameof(ProductName), "Ürün adı girilmelidir."));
        }

        if (RequestedQuantity <= 0)
        {
            errors.Add(new(nameof(RequestedQuantity), "Miktar sıfırdan büyük olmalıdır."));
        }
        else if (Unit is Food.Unit.Adet or Food.Unit.Paket && decimal.Truncate(RequestedQuantity) != RequestedQuantity)
        {
            errors.Add(new(nameof(RequestedQuantity), "Adet ve Paket birimlerinde miktar tam sayı olmalıdır."));
        }

        if (Unit is null)
        {
            errors.Add(new(nameof(Unit), "Birim seçilmelidir."));
        }

        if (Priority is null)
        {
            errors.Add(new(nameof(Priority), "Öncelik seçilmelidir."));
        }

        if (RequiredBy is not { } requiredBy)
        {
            errors.Add(new(nameof(RequiredBy), "Gerekli tarih girilmelidir."));
        }
        else if (requiredBy.Kind != DateTimeKind.Utc)
        {
            errors.Add(new(nameof(RequiredBy), "Gerekli tarih UTC olmalıdır."));
        }

        if (AcceptedStorageCondition is null)
        {
            errors.Add(new(nameof(AcceptedStorageCondition), "Kabul edilen saklama koşulu seçilmelidir."));
        }

        return errors.Count == 0 ? ValidationResult.Success : new ValidationResult(errors);
    }

    // Yapısal bütünlük: enum alanları tanımsız bir sayısal değer taşıyamaz. Bu bir iş kuralı doğrulaması değildir.
    private static T? RequireDefined<T>(T? value) where T : struct, Enum
    {
        if (value is { } secilen && !Enum.IsDefined(secilen))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"{typeof(T).Name} içinde tanımlı olmayan bir değer atanamaz.");
        }

        return value;
    }
}
