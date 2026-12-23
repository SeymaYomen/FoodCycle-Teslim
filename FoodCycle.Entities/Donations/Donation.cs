namespace FoodCycle.Entities.Donations;

/// <summary>
/// Bağışçıya bağlı üst işlem kaydı; bir veya daha çok <see cref="DonationItem"/> içerir (baseline §5).
/// </summary>
/// <remarks>
/// <para>
/// Bağışçı nesnesi değil yalnızca <see cref="DonorId"/> tutulur. Yetki ve aktiflik denetimi (BR-15) Business
/// katmanındadır. <see cref="CreatedAt"/> sistem saatinden okunmaz, dışarıdan verilir ve UTC olmalıdır (DD-30).
/// </para>
/// <para>
/// Bağış taslak olarak var olabilir: kalemsiz olabilir ve geçersiz taslak kalemler eklenebilir (DD-31).
/// Bu sınıf iş kuralı doğrulaması yapmaz ve <c>FoodProduct.ValidateItem</c> çağırmaz. Kalıcı kayıt öncesinde en
/// az bir kalemin bulunması ve tüm kalemlerin doğrulanması Business katmanında denetlenecektir.
/// </para>
/// <para>
/// Kimlik: 0, henüz kalıcı olarak kaydedilmemiş anlamına gelir. <see cref="Id"/> ve
/// <see cref="DonationItem.DonationId"/> yalnızca oluşturulurken atanabildiğinden bu sınıf kalem kimliklerini
/// değiştirmez; yalnızca eşleşmeyi denetler. Kimlik atandıktan sonra nesnelerin yeniden kurulması DataAccess
/// fazının konusudur (DD-32).
/// </para>
/// <para>
/// Kalem koleksiyonu dışarıdan değiştirilemez. Kalem nesneleri ise düzenlenebilir taslaklardır ve bu sınıf
/// kalemlerin sahipliğini ayrıca izlemez; aynı kalem nesnesinin birden çok bağışa eklenmesini bu sınıf
/// tek başına engelleyemez.
/// </para>
/// <para>
/// Genel durum (<c>DisplayStatus</c>, DD-23) tahsislere bağlı olduğundan <c>Allocation</c> geliştirildiğinde ele
/// alınacaktır; burada saklanmaz.
/// </para>
/// </remarks>
public sealed class Donation
{
    private readonly List<DonationItem> _items = [];
    private readonly IReadOnlyList<DonationItem> _itemsView;
    private int _id;

    /// <summary>Bağışı oluşturur; <see cref="Id"/> varsayılan olarak 0'dır (kaydedilmemiş).</summary>
    /// <param name="donorId">Bağışçının kimliği; pozitif olmalıdır.</param>
    /// <param name="createdAtUtc">Oluşturulma zamanı; <see cref="DateTimeKind.Utc"/> olmalıdır.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="donorId"/> sıfır veya negatifse.</exception>
    /// <exception cref="ArgumentException"><paramref name="createdAtUtc"/> UTC değilse.</exception>
    public Donation(int donorId, DateTime createdAtUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(donorId);

        if (createdAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Oluşturulma zamanı UTC olmalıdır.", nameof(createdAtUtc));
        }

        DonorId = donorId;
        CreatedAt = createdAtUtc;
        _itemsView = _items.AsReadOnly();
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

    /// <summary>Bağışı yapan bağışçının kimliği.</summary>
    public int DonorId { get; }

    /// <summary>Oluşturulma zamanı (UTC).</summary>
    public DateTime CreatedAt { get; }

    /// <summary>Kalemlerin salt okunur, canlı görünümü; eklenme sırasını korur. Taslak bağışta boş olabilir.</summary>
    public IReadOnlyList<DonationItem> Items => _itemsView;

    /// <summary>
    /// Kalemi bağışa ekler. Reddedilirse koleksiyon değişmez. Kalemin içeriği doğrulanmaz.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> null ise.</exception>
    /// <exception cref="ArgumentException">
    /// Aynı nesne zaten ekliyse; ya da <see cref="Id"/> 0 iken kalemin <see cref="DonationItem.DonationId"/> değeri 0
    /// değilse; ya da <see cref="Id"/> pozitifken kalemin <see cref="DonationItem.DonationId"/> değeri bu kimlikle
    /// eşleşmiyorsa (başka bağışa ait kalem).
    /// </exception>
    public void AddItem(DonationItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (_items.Any(mevcut => ReferenceEquals(mevcut, item)))
        {
            throw new ArgumentException("Aynı kalem nesnesi bağışa ikinci kez eklenemez.", nameof(item));
        }

        if (item.DonationId != Id)
        {
            throw new ArgumentException(
                Id == 0
                    ? "Kaydedilmemiş bir bağışa yalnızca bağışa bağlanmamış (DonationId = 0) kalem eklenebilir."
                    : "Kalem bu bağışa ait değil: DonationId, bağışın Id değeriyle eşleşmelidir.",
                nameof(item));
        }

        _items.Add(item);
    }

    /// <summary>Kalemi (nesne referansıyla) çıkarır.</summary>
    /// <returns>Kalem koleksiyonda varsa ve çıkarıldıysa true; yoksa false.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> null ise.</exception>
    public bool RemoveItem(DonationItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var index = _items.FindIndex(mevcut => ReferenceEquals(mevcut, item));
        if (index < 0)
        {
            return false;
        }

        _items.RemoveAt(index);
        return true;
    }
}
