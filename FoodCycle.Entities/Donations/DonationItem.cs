using FoodCycle.Entities.Food;

namespace FoodCycle.Entities.Donations;

/// <summary>
/// Bir bağıştaki tek kalem: ürün, miktar, birim, zaman bilgisi ve saklama beyanı (baseline §5).
/// </summary>
/// <remarks>
/// <para>
/// Kalem, eksik veya hatalı kullanıcı girdisini temsil eden bir taslak olarak oluşturulabilir ve taslak
/// alanları sonradan güncellenebilir. Taslak olarak var olması verinin doğrulandığı anlamına gelmez:
/// iş kuralı doğrulaması (miktar &gt; 0, birim–miktar uyumu, zaman kuralı, saklama kuralı) bu sınıfın işi
/// değildir; <c>FoodProduct.Validate</c> tarafından yapılacaktır (FR-06, DD-27, DD-28). Geçersiz kaydın
/// kalıcı olarak saklanmasının engellenmesi Business katmanında uygulanacaktır; bu sınıfta ayrı bir
/// doğrulanmışlık durumu tutulmaz.
/// </para>
/// <para>
/// Zorunlu seçimler (kategori, birim, saklama koşulu) boş bırakılabilmesi için null yapılabilir tiplerle temsil
/// edilir; böylece "seçilmemiş" ile "ilk enum değeri" birbirine karışmaz. Yapısal bütünlük korunur: kimlikler
/// negatif olamaz ve enum alanları tanımsız bir sayısal değer taşıyamaz.
/// </para>
/// <para>
/// Kalem yalnızca <see cref="FoodCategory"/> değerini taşır; bir <c>FoodProduct</c> nesnesine referans
/// tutmaz (DD-27). Kullanılabilir miktar (BR-07) tahsislere bağlı olduğu için <c>Allocation</c>
/// geliştirildiğinde ele alınacaktır; bu sınıfta ayrı bir sayaç olarak tutulmaz.
/// </para>
/// </remarks>
public sealed class DonationItem
{
    private int _id;
    private int _donationId;
    private FoodCategory? _category;
    private Unit? _unit;
    private StorageCondition? _storageCondition;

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

    /// <summary>
    /// Kalemin ait olduğu bağışın kimliği; 0: henüz bir bağışa bağlanmamış. Yalnızca oluşturulurken atanabilir.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Değer negatifse.</exception>
    public int DonationId
    {
        get => _donationId;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _donationId = value;
        }
    }

    /// <summary>Gıda kategorisi; null: henüz seçilmemiş.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Değer <see cref="FoodCategory"/> içinde tanımlı değilse.</exception>
    public FoodCategory? Category
    {
        get => _category;
        set => _category = RequireDefined(value);
    }

    /// <summary>Ürün adı, girildiği gibi saklanır. Karşılaştırma kategori + normalize edilmiş adla yapılır (DD-22).</summary>
    public string? ProductName { get; set; }

    /// <summary>Bağışlanan toplam miktar. Pozitiflik ve birim–miktar uyumu doğrulamada denetlenir (BR-01, DD-08).</summary>
    public decimal TotalQuantity { get; set; }

    /// <summary>Miktar birimi; null: henüz seçilmemiş.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Değer <see cref="Food.Unit"/> içinde tanımlı değilse.</exception>
    public Unit? Unit
    {
        get => _unit;
        set => _unit = RequireDefined(value);
    }

    /// <summary>Son tüketim/son kullanma zamanı (UTC); null: girilmemiş. En az bir zaman alanı dolu olmalıdır (DD-28).</summary>
    public DateTime? ExpiryAt { get; set; }

    /// <summary>Son teslim zamanı (UTC); null: girilmemiş. En az bir zaman alanı dolu olmalıdır (DD-28).</summary>
    public DateTime? DeliveryDeadline { get; set; }

    /// <summary>Bağışçının beyan ettiği saklama koşulu; null: henüz seçilmemiş. Sıcaklık ölçümü değildir (DD-21).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Değer <see cref="Food.StorageCondition"/> içinde tanımlı değilse.</exception>
    public StorageCondition? StorageCondition
    {
        get => _storageCondition;
        set => _storageCondition = RequireDefined(value);
    }

    /// <summary>"Raf ömürlü" beyanı. Yalnızca bağışçı beyanıdır; yazılım doğrulayamaz ve gıda güvenliğini garanti etmez (DD-21).</summary>
    public bool IsShelfStable { get; set; }

    /// <summary>Ambalaj bilgisi (serbest metin); isteğe bağlıdır. Zaman kuralını karşılamaz (DD-28).</summary>
    public string? PackagingInfo { get; set; }

    // Yapısal bütünlük: enum alanları tanımsız bir sayısal değer (ör. (Unit)999) taşıyamaz. Bu bir iş kuralı
    // doğrulaması değildir; bozuk bir değerin nesneye girmesini engeller.
    private static T? RequireDefined<T>(T? value) where T : struct, Enum
    {
        if (value is { } secilen && !Enum.IsDefined(secilen))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"{typeof(T).Name} içinde tanımlı olmayan bir değer atanamaz.");
        }

        return value;
    }
}
