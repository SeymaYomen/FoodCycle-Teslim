namespace FoodCycle.Entities.Audit;

/// <summary>
/// Kritik bir işlemin değiştirilemez işlem geçmişi kaydı: hangi varlık üzerinde, hangi işlemin, kim tarafından ve ne zaman
/// yapıldığı (baseline §8, DD-16, FR-25, BR-18).
/// </summary>
/// <remarks>
/// <para>
/// Kayıt, kullanıcı tarafından düzenlenen bir taslak değildir; Business katmanının oluşturduğu yapısal bir kayıttır.
/// Bu nedenle çağıran kodun hataları (geçersiz kimlik, boş metin, UTC olmayan zaman) istisnayla bildirilir;
/// <c>Validate()</c> veya <c>ValidationResult</c> yoktur.
/// </para>
/// <para>
/// <see cref="Id"/> dışındaki bütün alanlar yalnızca oluşturucuda atanır ve sonradan değiştirilemez; içeriği değiştiren
/// bir metot yoktur. Metinler kırpılmadan ve dönüştürülmeden olduğu gibi saklanır. Sınıf bir <c>record</c> değildir ve
/// değer eşitliği yoktur: aynı içeriğe sahip iki kayıt iki ayrı nesnedir. Nesnenin değişmezliği, veritabanındaki satırın
/// değiştirilemeyeceği veya silinemeyeceği anlamına gelmez; bu koruma DataAccess katmanında (Faz 4) değerlendirilecektir.
/// </para>
/// <para>
/// <see cref="ActorId"/> her zaman bir kullanıcıyı gösterir; sistem aktörü veya boş değer yoktur (DD-24: süre aşımı gibi
/// işlemler işlemi tetikleyen kullanıcının kimliğiyle kaydedilir). İptal gerekçesi (DD-02) ve eski durum bilgisi
/// (DD-24) <see cref="Description"/> içinde tutulur; açıklamanın ayrıntı düzeyini (ör. iptal gerekçesinin yeterli olup
/// olmadığını) bu sınıf denetlemez, bu Business sorumluluğudur.
/// </para>
/// <para>
/// Bu sınıf diğer Entities nesnelerini değiştirmez ve onlara nesne referansı tutmaz; varlığa yalnızca
/// <see cref="EntityType"/> ve <see cref="EntityId"/> ile işaret eder. Kayıtların oluşturulması, asıl işlemle aynı
/// transaction içinde yazılması ve kalıcılığı Business ve DataAccess katmanlarında yapılacaktır.
/// </para>
/// </remarks>
public sealed class AuditEvent
{
    private int _id;

    /// <param name="entityType">İşlem yapılan varlığın türü (ör. tahsis); boş olamaz, olduğu gibi saklanır.</param>
    /// <param name="entityId">İşlem yapılan varlığın kimliği; pozitif olmalıdır.</param>
    /// <param name="action">İşlemin adı; boş olamaz, olduğu gibi saklanır.</param>
    /// <param name="actorId">İşlemi yapan (tetikleyen) kullanıcının kimliği; pozitif olmalıdır.</param>
    /// <param name="timestampUtc">İşlem zamanı; <see cref="DateTimeKind.Utc"/> olmalıdır ve dışarıdan verilir.</param>
    /// <param name="description">İşlemin açıklaması; boş olamaz, olduğu gibi saklanır.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="entityId"/> veya <paramref name="actorId"/> sıfır ya da negatifse.</exception>
    /// <exception cref="ArgumentNullException">Metin parametrelerinden biri null ise.</exception>
    /// <exception cref="ArgumentException">Metin parametrelerinden biri boş veya yalnızca boşluksa ya da <paramref name="timestampUtc"/> UTC değilse.</exception>
    public AuditEvent(
        string entityType,
        int entityId,
        string action,
        int actorId,
        DateTime timestampUtc,
        string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(entityId);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        if (timestampUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("İşlem zamanı UTC olmalıdır.", nameof(timestampUtc));
        }

        EntityType = entityType;
        EntityId = entityId;
        Action = action;
        ActorId = actorId;
        Timestamp = timestampUtc;
        Description = description;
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

    /// <summary>İşlem yapılan varlığın türü; olduğu gibi saklanır.</summary>
    public string EntityType { get; }

    /// <summary>İşlem yapılan varlığın kimliği.</summary>
    public int EntityId { get; }

    /// <summary>İşlemin adı; olduğu gibi saklanır.</summary>
    public string Action { get; }

    /// <summary>İşlemi yapan (tetikleyen) kullanıcının kimliği.</summary>
    public int ActorId { get; }

    /// <summary>İşlem zamanı (UTC).</summary>
    public DateTime Timestamp { get; }

    /// <summary>İşlemin açıklaması; olduğu gibi saklanır.</summary>
    public string Description { get; }
}
