namespace FoodCycle.Entities.Allocations;

/// <summary>
/// Bir tahsise bağlı teslimat görevi: atanan gönüllü ile alım, bırakma ve kurum onayı zamanları (baseline §5, DD-13).
/// </summary>
/// <remarks>
/// <para>
/// Teslimat yalnızca <see cref="AllocationId"/> taşır; <c>Allocation</c> nesnesine veya durumuna referans tutmaz ve
/// ayrı bir durum alanı yoktur. Tahsisin durumu tek kaynaktan, <c>Allocation.Status</c> değerinden okunur (baseline §5).
/// Bu sınıf <c>Allocation</c> geçişlerini çağırmaz; iki nesnenin birlikte, aynı transaction içinde güncellenmesi
/// Business katmanında yapılacaktır (BR-16, DD-13).
/// </para>
/// <para>
/// Yeni teslimatta gönüllü ve bütün zaman alanları boştur (açık görev, DD-13). Dört kayıt metodu yalnızca işlem
/// sırasını zorlar: atama → teslim alma → bırakma → kurum onayı (FR-19…FR-22). Her metot önce bütün ön koşulları
/// denetler, sonra alanı yazar; başarısız işlemde mevcut değerler korunur. Dolu bir alan yeniden yazılamaz, sıfırlama
/// veya yeniden atama yoktur. Zaman değerleri arasında büyüklük karşılaştırması yapılmaz; bu tür bir kronolojik kural
/// belgelerde henüz tanımlı değildir. Zamanlar dışarıdan verilir, UTC olmalıdır ve dönüştürülmez (DD-30 ilkesi).
/// </para>
/// <para>
/// Gönüllünün aktifliği ve izni, işlemi yapanın atanmış gönüllü olup olmadığı, kurumun onay yetkisi, süre aşımı
/// çağrısı, kalıcılık ve işlem kaydı bu sınıfın işi değildir (BR-15, Faz 3). Metotların çalışması bu iş kurallarının
/// uygulandığı anlamına gelmez. <c>PickedUp</c>/<c>AwaitingConfirmation</c> aşamasında ilerleyemeyen teslimat için çıkış
/// yolu belgelerde tanımlı değildir (R-04); burada bir çözüm uygulanmamıştır ve kayıtlı zamanlar silinemez.
/// </para>
/// <para>
/// <see cref="Id"/> yalnızca oluşturulurken atanabilir. İlerlemiş (alanları dolu) bir teslimatın veritabanından
/// yeniden kurulması Faz 4'te belirlenecektir.
/// </para>
/// </remarks>
public sealed class Delivery
{
    private int _id;

    /// <param name="allocationId">Teslimatın bağlı olduğu tahsisin kimliği; pozitif olmalıdır.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="allocationId"/> sıfır veya negatifse.</exception>
    public Delivery(int allocationId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(allocationId);

        AllocationId = allocationId;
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

    /// <summary>Teslimatın bağlı olduğu tahsisin kimliği.</summary>
    public int AllocationId { get; }

    /// <summary>Görevi üstlenen gönüllünün kimliği; null: henüz atanmamış (açık görev).</summary>
    public int? VolunteerId { get; private set; }

    /// <summary>Gönüllü atama zamanı (UTC); yalnızca <see cref="VolunteerId"/> ile birlikte dolar.</summary>
    public DateTime? AssignedAt { get; private set; }

    /// <summary>Teslim alma zamanı (UTC); null: henüz kaydedilmemiş.</summary>
    public DateTime? PickedUpAt { get; private set; }

    /// <summary>Kuruma bırakma zamanı (UTC); null: henüz kaydedilmemiş.</summary>
    public DateTime? DropOffAt { get; private set; }

    /// <summary>Kurum onayı zamanı (UTC); null: henüz onaylanmamış.</summary>
    public DateTime? ConfirmedAt { get; private set; }

    /// <summary>Gönüllü ve atama zamanını birlikte yazar (FR-19). Bir teslimatın en fazla bir gönüllüsü olur.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="volunteerId"/> sıfır veya negatifse.</exception>
    /// <exception cref="ArgumentException"><paramref name="assignedAtUtc"/> UTC değilse.</exception>
    /// <exception cref="InvalidOperationException">Zaten bir gönüllü atanmışsa.</exception>
    public void AssignVolunteer(int volunteerId, DateTime assignedAtUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(volunteerId);
        RequireUtc(assignedAtUtc, nameof(assignedAtUtc), "Atama zamanı");

        if (VolunteerId is not null)
        {
            throw new InvalidOperationException("Bu teslimata zaten bir gönüllü atanmış.");
        }

        VolunteerId = volunteerId;
        AssignedAt = assignedAtUtc;
    }

    /// <summary>Teslim alma zamanını yazar (FR-20).</summary>
    /// <exception cref="ArgumentException"><paramref name="pickedUpAtUtc"/> UTC değilse.</exception>
    /// <exception cref="InvalidOperationException">Gönüllü atanmamışsa veya teslim alma zaten kaydedilmişse.</exception>
    public void RecordPickUp(DateTime pickedUpAtUtc)
    {
        RequireUtc(pickedUpAtUtc, nameof(pickedUpAtUtc), "Teslim alma zamanı");

        if (AssignedAt is null)
        {
            throw new InvalidOperationException("Teslim alma kaydedilmeden önce gönüllü atanmalıdır.");
        }

        if (PickedUpAt is not null)
        {
            throw new InvalidOperationException("Teslim alma zaten kaydedilmiş.");
        }

        PickedUpAt = pickedUpAtUtc;
    }

    /// <summary>Kuruma bırakma zamanını yazar (FR-21).</summary>
    /// <exception cref="ArgumentException"><paramref name="dropOffAtUtc"/> UTC değilse.</exception>
    /// <exception cref="InvalidOperationException">Teslim alma kaydedilmemişse veya bırakma zaten kaydedilmişse.</exception>
    public void RecordDropOff(DateTime dropOffAtUtc)
    {
        RequireUtc(dropOffAtUtc, nameof(dropOffAtUtc), "Bırakma zamanı");

        if (PickedUpAt is null)
        {
            throw new InvalidOperationException("Bırakma kaydedilmeden önce teslim alma kaydedilmelidir.");
        }

        if (DropOffAt is not null)
        {
            throw new InvalidOperationException("Bırakma zaten kaydedilmiş.");
        }

        DropOffAt = dropOffAtUtc;
    }

    /// <summary>Kurum onayı zamanını yazar (FR-22, BR-12). Mükerrer onay reddedilir.</summary>
    /// <exception cref="ArgumentException"><paramref name="confirmedAtUtc"/> UTC değilse.</exception>
    /// <exception cref="InvalidOperationException">Bırakma kaydedilmemişse veya onay zaten kaydedilmişse.</exception>
    public void RecordConfirmation(DateTime confirmedAtUtc)
    {
        RequireUtc(confirmedAtUtc, nameof(confirmedAtUtc), "Onay zamanı");

        if (DropOffAt is null)
        {
            throw new InvalidOperationException("Onay kaydedilmeden önce bırakma kaydedilmelidir.");
        }

        if (ConfirmedAt is not null)
        {
            throw new InvalidOperationException("Onay zaten kaydedilmiş.");
        }

        ConfirmedAt = confirmedAtUtc;
    }

    private static void RequireUtc(DateTime value, string parameterName, string label)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException($"{label} UTC olmalıdır.", parameterName);
        }
    }
}
