using FoodCycle.Business.Reservations;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;

namespace FoodCycle.Business.Accounting;

/// <summary>Bir kalemin DD-23 kalem koşulları. Farklı birimlerin miktarları hiçbir hesapta toplanmaz; her kalem ayrı değerlendirilir.</summary>
/// <param name="Completed"><c>Tamamlanmış</c>: D = Toplam. <c>F &gt; 0</c> (veya tanımsız tahsis) olan kalem tamamlanmış olmaz (DD-39).</param>
/// <param name="Active"><c>Aktif</c>: A &gt; 0.</param>
/// <param name="Delivered"><c>Teslimli</c>: D &gt; 0.</param>
/// <param name="Open"><c>Açık</c>: Kalan &gt; 0 ve (okuma anına göre) son kullanma/teslim tarihi geçmemiş.</param>
public readonly record struct ItemStatusFlags(bool Completed, bool Active, bool Delivered, bool Open);

/// <summary>
/// Bağışın görünüm durumunu DD-23 karar tablosuna göre hesaplar. Saf hesaptır: saat okumaz, Entities'i değiştirmez; görünüm
/// modeli (<c>DonationView</c>) F3-4'te <c>DonationService</c> tarafından oluşturulur. Entities'e hesaplanan alan eklenmez.
/// </summary>
/// <remarks>
/// Süresi dolmuş ama işlenmemiş bir tahsis aktif kalır (DD-05); bu hesap tahsisin <c>ReservedUntil</c> değerine bakmaz, yalnızca
/// kalemin son kullanma/teslim tarihine bakar (<c>Açık</c> koşulu).
/// </remarks>
public static class DonationStatusCalculator
{
    /// <summary>Bir kalemin DD-23 koşullarını hesaplar.</summary>
    /// <param name="itemDeadlineUtc">Kalemin en erken son kullanma/teslim tarihi (<see cref="ReservationPolicy.ItemDeadline"/>); yoksa <c>null</c> (süre sınırı yok).</param>
    /// <exception cref="ArgumentException">Bir zaman UTC değilse.</exception>
    public static ItemStatusFlags FlagsFor(ItemQuantities quantities, DateTime? itemDeadlineUtc, DateTime nowUtc)
    {
        var deadlinePassed = itemDeadlineUtc is { } deadline && ReservationPolicy.IsElapsed(deadline, nowUtc);
        if (itemDeadlineUtc is null && nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Zaman UTC olmalıdır (sessiz dönüştürme yapılmaz).", nameof(nowUtc));
        }

        return new ItemStatusFlags(
            Completed: quantities.Delivered == quantities.Total && quantities.DeliveryFailed == 0 && quantities.Unclassified == 0,
            Active: quantities.Active > 0,
            Delivered: quantities.Delivered > 0,
            Open: quantities.Remaining > 0 && !deadlinePassed);
    }

    /// <summary>DD-23 karar tablosu: yukarıdan aşağıya ilk uyan kural.</summary>
    /// <exception cref="ArgumentException">Kalem bayrağı yoksa (kalemsiz bağışın durumu tanımsızdır).</exception>
    public static DonationDisplayStatus Calculate(IReadOnlyCollection<ItemStatusFlags> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (items.Count == 0)
        {
            throw new ArgumentException("Kalemsiz bir bağışın görünüm durumu hesaplanamaz (DD-23).", nameof(items));
        }

        if (items.All(i => i.Completed))
        {
            return DonationDisplayStatus.Completed;
        }

        if (items.Any(i => i.Active))
        {
            return DonationDisplayStatus.InProgress;
        }

        if (items.Any(i => i.Open))
        {
            return items.Any(i => i.Delivered)
                ? DonationDisplayStatus.PartiallyDelivered
                : DonationDisplayStatus.Open;
        }

        return DonationDisplayStatus.Closed;
    }

    /// <summary>
    /// Kaydedilmiş bir bağışın görünüm durumunu, kalemlerine ait tahsislerle hesaplar. Yalnızca kalıcı kimlik taşıyan kayıtlar
    /// için tasarlanmıştır.
    /// </summary>
    /// <param name="allocations">Tahsisler (başka kalemlere ait olanlar yok sayılır).</param>
    /// <exception cref="ArgumentException">
    /// Bağışın <c>Id</c> değeri pozitif değilse (kaydedilmemiş taslak), kalemi yoksa, bir kalemin <c>Id</c> değeri pozitif değilse
    /// (kaydedilmemiş kalem) veya tahsis listesi geçersizse.
    /// </exception>
    public static DonationDisplayStatus Calculate(Donation donation, IEnumerable<Allocation> allocations, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(donation);
        ArgumentNullException.ThrowIfNull(allocations);

        if (donation.Id <= 0)
        {
            throw new ArgumentException("Kaydedilmemiş (Id = 0) taslak bağışın görünüm durumu hesaplanamaz.", nameof(donation));
        }

        if (donation.Items.Count == 0)
        {
            throw new ArgumentException("Kalemsiz bir bağışın görünüm durumu hesaplanamaz (DD-23).", nameof(donation));
        }

        // Her kalem için aynı listeyi yeniden dolaşabilmek için bir kez somutlaştırılır.
        var liste = allocations as IReadOnlyCollection<Allocation> ?? allocations.ToList();

        var bayraklar = donation.Items
            .Select(kalem => FlagsFor(QuantityLedger.ForItem(kalem, liste), ReservationPolicy.ItemDeadline(kalem), nowUtc))
            .ToList();

        return Calculate(bayraklar);
    }
}
