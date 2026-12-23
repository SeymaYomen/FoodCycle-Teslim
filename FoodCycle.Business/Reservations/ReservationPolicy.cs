using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;

namespace FoodCycle.Business.Reservations;

/// <summary>
/// Rezervasyon süresi kuralları (DD-03, DD-24, DD-40): saf, saati okumayan hesaplar. <c>nowUtc</c> her zaman çağıran tarafından
/// verilir (istek başına tek <c>nowUtc</c>, DD-40); saati yakalamak <c>TimeProvider</c> kullanan servislerin işidir.
/// </summary>
/// <remarks>
/// <para>
/// Süre sabittir: <see cref="Duration"/> 24 saattir ve yapılandırılamaz. <c>ReservedUntil = CreatedAt + 24 saat</c> eşleştirme
/// anında bir kez belirlenir; kabul veya atama süreyi yeniden başlatmaz ve bu sınıf kabul zamanını girdi olarak almaz.
/// </para>
/// <para>
/// Süre aşımına yalnızca <c>Proposed</c>, <c>Accepted</c> ve <c>Assigned</c> tabidir; <c>PickedUp</c> ve sonrasında otomatik
/// <c>Expired</c> yoktur. R-11: <c>Assigned</c>'da gıda fiziksel olarak alınmış ama <c>PickedUp</c> kaydedilmemişse süre yine
/// dolabilir; bu ilk sürüm sınırlamasıdır ve burada ek bir tolerans veya uzatma kuralı yoktur.
/// </para>
/// <para>Tüm zamanlar <see cref="DateTimeKind.Utc"/> olmalıdır; UTC olmayan değer sessizce dönüştürülmez, reddedilir.</para>
/// </remarks>
public static class ReservationPolicy
{
    /// <summary>Rezervasyon süresi: 24 saat (DD-40).</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromHours(24);

    /// <summary><c>ReservedUntil = createdAtUtc + 24 saat</c>.</summary>
    /// <exception cref="ArgumentException"><paramref name="createdAtUtc"/> UTC değilse.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Sonuç <see cref="DateTime"/> aralığını aşarsa (taşma sessizce düzeltilmez).</exception>
    public static DateTime ReservedUntilFor(DateTime createdAtUtc)
    {
        RequireUtc(createdAtUtc, nameof(createdAtUtc));

        return createdAtUtc.Add(Duration);
    }

    /// <summary>Verilen durum otomatik süre aşımına tabi mi? Yalnızca <c>Proposed</c>, <c>Accepted</c>, <c>Assigned</c>; tanımsız değer <c>false</c> (güvenli yön).</summary>
    public static bool AppliesTo(AllocationStatus status) =>
        status is AllocationStatus.Proposed or AllocationStatus.Accepted or AllocationStatus.Assigned;

    /// <summary>
    /// Kalemin en erken son tarihi: dolu olan <c>ExpiryAt</c> ve <c>DeliveryDeadline</c> değerlerinin küçüğü; ikisi de boşsa <c>null</c>.
    /// </summary>
    /// <exception cref="ArgumentException">Dolu bir zaman UTC değilse.</exception>
    public static DateTime? ItemDeadline(DonationItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        DateTime? en = null;
        foreach (var tarih in new[] { item.DeliveryDeadline, item.ExpiryAt })
        {
            if (tarih is not { } deger)
            {
                continue;
            }

            RequireUtc(deger, nameof(item));
            en = en is null || deger < en ? deger : en;
        }

        return en;
    }

    /// <summary><c>nowUtc &gt;= deadlineUtc</c>: tam son tarih anı dolmuş sayılır (DD-30 ile aynı sınır).</summary>
    /// <exception cref="ArgumentException">Zamanlardan biri UTC değilse.</exception>
    public static bool IsElapsed(DateTime deadlineUtc, DateTime nowUtc)
    {
        RequireUtc(deadlineUtc, nameof(deadlineUtc));
        RequireUtc(nowUtc, nameof(nowUtc));

        return nowUtc >= deadlineUtc;
    }

    /// <summary>
    /// Tahsisin süre durumunu hesaplar: etkin son tarih, <c>ReservedUntil</c> ile kalemin dolu son tarihlerinin en erkenidir.
    /// </summary>
    /// <exception cref="ArgumentException">Kalem, tahsisin kalemi değilse veya bir zaman UTC değilse.</exception>
    public static ExpirationAssessment Assess(Allocation allocation, DonationItem item, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        ArgumentNullException.ThrowIfNull(item);
        RequireUtc(nowUtc, nameof(nowUtc));

        if (allocation.DonationItemId != item.Id)
        {
            throw new ArgumentException(
                $"Kalem (Id = {item.Id}) tahsisin kalemi (Id = {allocation.DonationItemId}) değildir.",
                nameof(item));
        }

        var deadline = allocation.ReservedUntil;
        var trigger = ExpirationTrigger.ReservedUntil;

        // Kesin küçüktür: eşitlikte önceki (öncelikli) kaynak korunur.
        if (item.DeliveryDeadline is { } teslim)
        {
            RequireUtc(teslim, nameof(item));
            if (teslim < deadline)
            {
                deadline = teslim;
                trigger = ExpirationTrigger.ItemDeliveryDeadline;
            }
        }

        if (item.ExpiryAt is { } sonKullanma)
        {
            RequireUtc(sonKullanma, nameof(item));
            if (sonKullanma < deadline)
            {
                deadline = sonKullanma;
                trigger = ExpirationTrigger.ItemExpiryAt;
            }
        }

        var elapsed = nowUtc >= deadline;
        return new ExpirationAssessment(elapsed, elapsed && AppliesTo(allocation.Status), deadline, trigger);
    }

    private static void RequireUtc(DateTime value, string parameterName)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Zaman UTC olmalıdır (sessiz dönüştürme yapılmaz).", parameterName);
        }
    }
}
