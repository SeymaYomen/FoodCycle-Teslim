namespace FoodCycle.Entities.Allocations;

/// <summary>
/// Tek bir bağış kaleminden tek bir ihtiyaç talebine ayrılan miktar ve tahsisin yaşam döngüsü (baseline §5, §6.1).
/// </summary>
/// <remarks>
/// <para>
/// Tahsis, kullanıcı tarafından düzenlenen bir taslak değildir; eşleştirme işlemi üretir. Bu nedenle çağıran kodun
/// hataları (geçersiz kimlik, pozitif olmayan miktar, UTC olmayan zaman, izin verilmeyen durum geçişi) istisnayla
/// bildirilir; <c>Validate()</c> veya <c>ValidationResult</c> yoktur.
/// </para>
/// <para>
/// Bu sınıf yalnızca yapısal bütünlüğü ve <c>allocation-state.puml</c>'deki on dört geçişi yönetir (FR-23, DD-39).
/// Geçiş metotlarının çalışması Business iş kurallarının uygulandığı anlamına gelmez: rol ve sahiplik denetimi
/// (BR-15), gönüllü ataması, süre aşımının gerçek hesabı (DD-24), iptal gerekçesi (DD-02), Delivery, AuditEvent,
/// transaction ve eşleştirme bu sınıfın dışındadır. Metotlar sistem saatini okumaz.
/// </para>
/// <para>
/// Birim (<c>Unit</c>) burada tutulmaz; miktarın birimle uyumu kalem ve talep verileri üzerinden Business
/// katmanında denetlenir (BR-01, DD-08). Toplam rezervasyon, kullanılabilir miktar, karşılanmamış miktar ve açık
/// kapasite (BR-07, BR-08) tahsis listelerine dayandığından burada hesaplanmaz.
/// </para>
/// <para>
/// <c>PickedUp</c> ve <c>AwaitingConfirmation</c> durumlarından <see cref="Cancel"/> veya <see cref="Expire"/>
/// geçişi yoktur (DD-02, DD-04). Bu aşamalarda ilerleyemeyen ve kuruma ulaşmadığı değerlendirilen tahsis için tek çıkış
/// <see cref="FailDelivery"/> geçişidir (DD-39, R-04). Geçişi yalnızca Admin'in başlatabilmesi (<c>CloseFailedDelivery</c>
/// izni), zorunlu gerekçe, ayrı <c>AuditEvent</c>, stok ve kapasite hesabı (<c>Kalan = Toplam − A − D − F</c>) ve
/// aynı transaction Business ve DataAccess katmanlarının sorumluluğundadır ve burada uygulanmamıştır. Admin kurum adına
/// <see cref="Confirm"/> yapamaz; kurumsal onay şartı değişmemiştir.
/// </para>
/// <para>
/// <see cref="Id"/> yalnızca oluşturulurken atanabilir. Durumu <see cref="AllocationStatus.Proposed"/> dışında olan
/// bir tahsisin veritabanından yeniden kurulması Faz 4'te belirlenecektir.
/// </para>
/// </remarks>
public sealed class Allocation
{
    private int _id;

    /// <param name="donationItemId">Tahsis edilen bağış kaleminin kimliği; pozitif olmalıdır.</param>
    /// <param name="needRequestId">Tahsisin yapıldığı ihtiyaç talebinin kimliği; pozitif olmalıdır.</param>
    /// <param name="quantity">Tahsis edilen miktar; sıfırdan büyük olmalıdır. Birim denetimi bu sınıfın işi değildir.</param>
    /// <param name="createdAtUtc">Oluşturulma zamanı; <see cref="DateTimeKind.Utc"/> olmalıdır.</param>
    /// <param name="reservedUntilUtc">Teklif/rezervasyon süresinin sonu; <see cref="DateTimeKind.Utc"/> olmalıdır (değeri R-01).</param>
    /// <exception cref="ArgumentOutOfRangeException">Kimliklerden biri sıfır veya negatifse ya da miktar sıfır veya negatifse.</exception>
    /// <exception cref="ArgumentException">Zamanlardan biri UTC değilse.</exception>
    public Allocation(
        int donationItemId,
        int needRequestId,
        decimal quantity,
        DateTime createdAtUtc,
        DateTime reservedUntilUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(donationItemId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(needRequestId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        RequireUtc(createdAtUtc, nameof(createdAtUtc), "Oluşturulma zamanı");
        RequireUtc(reservedUntilUtc, nameof(reservedUntilUtc), "Rezervasyon sonu");

        DonationItemId = donationItemId;
        NeedRequestId = needRequestId;
        Quantity = quantity;
        CreatedAt = createdAtUtc;
        ReservedUntil = reservedUntilUtc;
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

    /// <summary>Tahsisin ait olduğu bağış kaleminin kimliği.</summary>
    public int DonationItemId { get; }

    /// <summary>Tahsisin yapıldığı ihtiyaç talebinin kimliği.</summary>
    public int NeedRequestId { get; }

    /// <summary>Tahsis edilen miktar; oluşturulduktan sonra değişmez.</summary>
    public decimal Quantity { get; }

    /// <summary>Tahsisin durumu; <see cref="AllocationStatus.Proposed"/> ile başlar ve yalnızca geçiş metotlarıyla değişir.</summary>
    public AllocationStatus Status { get; private set; } = AllocationStatus.Proposed;

    /// <summary>Oluşturulma zamanı (UTC).</summary>
    public DateTime CreatedAt { get; }

    /// <summary>Teklif/rezervasyon süresinin sonu (UTC). Süre aşımının gerçek hesabı Business'tadır (DD-24).</summary>
    public DateTime ReservedUntil { get; }

    /// <summary>
    /// Yalnızca bu tahsisin durumundan türetilir: <c>Proposed</c> ile <c>AwaitingConfirmation</c> arası true (DD-05).
    /// Birden çok tahsisin toplamı burada hesaplanmaz.
    /// </summary>
    public bool IsActiveReservation => Status is
        AllocationStatus.Proposed or
        AllocationStatus.Accepted or
        AllocationStatus.Assigned or
        AllocationStatus.PickedUp or
        AllocationStatus.AwaitingConfirmation;

    /// <summary><c>Proposed</c> → <c>Accepted</c>.</summary>
    /// <exception cref="InvalidOperationException">Geçiş izinli değilse.</exception>
    public void Accept() => Transition(AllocationStatus.Accepted, AllocationStatus.Proposed);

    /// <summary><c>Accepted</c> → <c>Assigned</c>.</summary>
    /// <exception cref="InvalidOperationException">Geçiş izinli değilse.</exception>
    public void Assign() => Transition(AllocationStatus.Assigned, AllocationStatus.Accepted);

    /// <summary><c>Assigned</c> → <c>PickedUp</c>.</summary>
    /// <exception cref="InvalidOperationException">Geçiş izinli değilse.</exception>
    public void MarkPickedUp() => Transition(AllocationStatus.PickedUp, AllocationStatus.Assigned);

    /// <summary><c>PickedUp</c> → <c>AwaitingConfirmation</c>.</summary>
    /// <exception cref="InvalidOperationException">Geçiş izinli değilse.</exception>
    public void MarkDroppedOff() => Transition(AllocationStatus.AwaitingConfirmation, AllocationStatus.PickedUp);

    /// <summary><c>AwaitingConfirmation</c> → <c>Delivered</c> (terminal).</summary>
    /// <exception cref="InvalidOperationException">Geçiş izinli değilse (ikinci onay dahil).</exception>
    public void Confirm() => Transition(AllocationStatus.Delivered, AllocationStatus.AwaitingConfirmation);

    /// <summary><c>Proposed</c> → <c>Rejected</c> (terminal).</summary>
    /// <exception cref="InvalidOperationException">Geçiş izinli değilse.</exception>
    public void Reject() => Transition(AllocationStatus.Rejected, AllocationStatus.Proposed);

    /// <summary>
    /// <c>Proposed</c>, <c>Accepted</c> veya <c>Assigned</c> → <c>Cancelled</c> (terminal). Gerekçe doğrulaması ve
    /// kaydı Business'tadır (DD-02). <c>PickedUp</c> ve sonrasından iptal yoktur.
    /// </summary>
    /// <exception cref="InvalidOperationException">Geçiş izinli değilse.</exception>
    public void Cancel() => Transition(
        AllocationStatus.Cancelled,
        AllocationStatus.Proposed,
        AllocationStatus.Accepted,
        AllocationStatus.Assigned);

    /// <summary>
    /// <c>Proposed</c>, <c>Accepted</c> veya <c>Assigned</c> → <c>Expired</c> (terminal). Sürenin gerçekten dolup
    /// dolmadığı burada denetlenmez (DD-24). <c>PickedUp</c> ve sonrası hiçbir zaman <c>Expired</c> olmaz.
    /// </summary>
    /// <exception cref="InvalidOperationException">Geçiş izinli değilse.</exception>
    public void Expire() => Transition(
        AllocationStatus.Expired,
        AllocationStatus.Proposed,
        AllocationStatus.Accepted,
        AllocationStatus.Assigned);

    /// <summary>
    /// <c>PickedUp</c> veya <c>AwaitingConfirmation</c> → <c>DeliveryFailed</c> (terminal; DD-39). Yalnızca durum
    /// geçişidir: Admin yetkisi, zorunlu gerekçe, teslimatın kuruma ulaşmadığına ilişkin idari değerlendirme,
    /// <c>AuditEvent</c>, miktar hesapları ve transaction bu sınıfın dışındadır. Geçiş geri alınamaz; <c>Delivery</c>
    /// zaman alanları değişmez ve <c>ConfirmedAt</c> kurum onayı olmadan doldurulmaz.
    /// </summary>
    /// <exception cref="InvalidOperationException">Geçiş izinli değilse (diğer bütün durumlar ve terminal durumlar dahil).</exception>
    public void FailDelivery() => Transition(
        AllocationStatus.DeliveryFailed,
        AllocationStatus.PickedUp,
        AllocationStatus.AwaitingConfirmation);

    private void Transition(AllocationStatus target, params AllocationStatus[] allowedFrom)
    {
        if (Array.IndexOf(allowedFrom, Status) < 0)
        {
            throw new InvalidOperationException($"Tahsis {Status} durumundan {target} durumuna geçirilemez.");
        }

        Status = target;
    }

    private static void RequireUtc(DateTime value, string parameterName, string label)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException($"{label} UTC olmalıdır.", parameterName);
        }
    }
}
