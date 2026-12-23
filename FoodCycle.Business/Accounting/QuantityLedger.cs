using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Requests;

namespace FoodCycle.Business.Accounting;

/// <summary>
/// Stok ve talep kapasitesi hesabının tek sorumluluk noktası (DD-05, DD-06, DD-39, DD-41). Tüm yöntemler saftır: saat veya
/// depo okumaz, Entities nesnelerini değiştirmez, girdiyi bir kez dolaşır ve aynı girdiyle aynı sonucu verir.
/// </summary>
/// <remarks>
/// <para>
/// Hesap yalnızca tahsis <b>durumuna</b> bakar; süresi dolmuş ama işlenmemiş bir tahsis, <c>Expired</c> olana kadar aktif
/// rezervasyondur (DD-05).
/// </para>
/// <para>
/// Sınıflandırma <see cref="AllocationStatusClassifier"/> içindedir. Tanımsız durumlar (U) stok ve kapasiteyi serbest
/// bırakmaz; kalemde ve kapasitede tutulmuş sayılır ve <see cref="EnsureConsistent(ItemQuantities)"/> bunları hata sayar.
/// <c>U = 0</c> iken formüller DD-39 ile birebir aynıdır.
/// </para>
/// <para>
/// Sonuçlar ham değerlerdir (negatif sonuç sıfıra yuvarlanmaz); <c>decimal</c> taşması <see cref="OverflowException"/> olarak
/// yayılır. İş kuralı ihlallerini (BR-06, BR-08) <c>EnsureConsistent</c> yöntemleri bildirir.
/// </para>
/// </remarks>
public static class QuantityLedger
{
    // ---------------- Kalem ----------------

    /// <summary>
    /// Kalem için miktar hesabı (çekirdek). <paramref name="allocations"/> içindeki, başka kalemlere ait girişler yok sayılır;
    /// kaleme ait girişlerin miktarı pozitif, kimlikleri negatif olmayan ve (pozitifse) benzersiz olmalıdır.
    /// </summary>
    /// <param name="donationItemId">Kalıcı kalem kimliği (&gt; 0).</param>
    /// <param name="totalQuantity">Kalemin toplam miktarı (&gt; 0).</param>
    /// <exception cref="ArgumentOutOfRangeException">Kimlik veya toplam miktar pozitif değilse.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="allocations"/> null ise.</exception>
    /// <exception cref="ArgumentException">Kaleme ait bir giriş geçersizse veya aynı pozitif kimlik birden çok verilmişse.</exception>
    /// <exception cref="OverflowException">Toplamlar <c>decimal</c> aralığını aşarsa.</exception>
    public static ItemQuantities ForItem(int donationItemId, decimal totalQuantity, IEnumerable<AllocationEntry> allocations)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(donationItemId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(totalQuantity);
        ArgumentNullException.ThrowIfNull(allocations);

        var toplamlar = Accumulate(allocations, entry => entry.DonationItemId == donationItemId);
        return new ItemQuantities(totalQuantity, toplamlar.Active, toplamlar.Delivered, toplamlar.DeliveryFailed, toplamlar.Unclassified);
    }

    /// <summary>
    /// Kaydedilmiş bir kalem için miktar hesabı. Kaydedilmemiş (<c>Id = 0</c>) taslak kalem için hesap yapılmaz.
    /// </summary>
    /// <exception cref="ArgumentException">Kalemin <c>Id</c> değeri pozitif değilse veya listede null eleman varsa.</exception>
    public static ItemQuantities ForItem(DonationItem item, IEnumerable<Allocation> allocations)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(allocations);

        if (item.Id <= 0)
        {
            throw new ArgumentException("Kaydedilmemiş (Id = 0) taslak kalem için miktar hesabı yapılamaz.", nameof(item));
        }

        return ForItem(item.Id, item.TotalQuantity, ToEntries(allocations));
    }

    // ---------------- Talep ----------------

    /// <summary>
    /// Talep için miktar hesabı (çekirdek); kurallar <see cref="ForItem(int, decimal, IEnumerable{AllocationEntry})"/> ile aynıdır,
    /// süzme talep kimliğine (<see cref="AllocationEntry.NeedRequestId"/>) göre yapılır.
    /// </summary>
    /// <param name="needRequestId">Kalıcı talep kimliği (&gt; 0).</param>
    /// <param name="requestedQuantity">Talep edilen miktar (&gt; 0).</param>
    public static NeedQuantities ForNeed(int needRequestId, decimal requestedQuantity, IEnumerable<AllocationEntry> allocations)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(needRequestId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedQuantity);
        ArgumentNullException.ThrowIfNull(allocations);

        var toplamlar = Accumulate(allocations, entry => entry.NeedRequestId == needRequestId);
        return new NeedQuantities(requestedQuantity, toplamlar.Active, toplamlar.Delivered, toplamlar.DeliveryFailed, toplamlar.Unclassified);
    }

    /// <summary>Kaydedilmiş bir talep için miktar hesabı. Kaydedilmemiş (<c>Id = 0</c>) taslak talep için hesap yapılmaz.</summary>
    public static NeedQuantities ForNeed(NeedRequest need, IEnumerable<Allocation> allocations)
    {
        ArgumentNullException.ThrowIfNull(need);
        ArgumentNullException.ThrowIfNull(allocations);

        if (need.Id <= 0)
        {
            throw new ArgumentException("Kaydedilmemiş (Id = 0) taslak talep için miktar hesabı yapılamaz.", nameof(need));
        }

        return ForNeed(need.Id, need.RequestedQuantity, ToEntries(allocations));
    }

    // ---------------- Değişmez denetimi ----------------

    /// <summary>
    /// Kalem hesabının tutarlılığını denetler: tanımsız durumlu tahsis (U &gt; 0) veya BR-06 ihlali (A + D + F + U &gt; Toplam)
    /// varsa <see cref="QuantityInvariantException"/> fırlatır. Çağıran işlem commit etmemelidir.
    /// </summary>
    public static void EnsureConsistent(ItemQuantities quantities)
    {
        if (quantities.HasUnclassified)
        {
            throw new QuantityInvariantException(FormattableString.Invariant(
                $"Tanımsız durumlu tahsis miktarı ({quantities.Unclassified}) var; stok hesabı güvenilir değildir."));
        }

        if (quantities.IsOverAllocated)
        {
            throw new QuantityInvariantException(FormattableString.Invariant(
                $"Kalem aşırı tahsis edilmiş (BR-06): toplam {quantities.Total}, aktif {quantities.Active}, teslim {quantities.Delivered}, başarısız {quantities.DeliveryFailed}."));
        }
    }

    /// <summary>
    /// Talep hesabının tutarlılığını denetler: tanımsız durumlu tahsis (U &gt; 0), teslimin talebi aşması veya BR-08 ihlali
    /// (açık kapasitenin negatif olması) varsa <see cref="QuantityInvariantException"/> fırlatır.
    /// </summary>
    public static void EnsureConsistent(NeedQuantities quantities)
    {
        if (quantities.HasUnclassified)
        {
            throw new QuantityInvariantException(FormattableString.Invariant(
                $"Tanımsız durumlu tahsis miktarı ({quantities.Unclassified}) var; kapasite hesabı güvenilir değildir."));
        }

        if (quantities.IsOverDelivered)
        {
            throw new QuantityInvariantException(FormattableString.Invariant(
                $"Teslim edilen miktar ({quantities.Delivered}) talebi ({quantities.Requested}) aşıyor."));
        }

        if (quantities.IsOverReserved)
        {
            throw new QuantityInvariantException(FormattableString.Invariant(
                $"Talep aşırı rezerve edilmiş (BR-08): açık kapasite {quantities.OpenCapacity}."));
        }
    }

    // ---------------- Ayrıntılar ----------------

    private static IEnumerable<AllocationEntry> ToEntries(IEnumerable<Allocation> allocations)
    {
        foreach (var allocation in allocations)
        {
            if (allocation is null)
            {
                throw new ArgumentException("Tahsis listesi null eleman içeremez.", nameof(allocations));
            }

            yield return AllocationEntry.From(allocation);
        }
    }

    private static (decimal Active, decimal Delivered, decimal DeliveryFailed, decimal Unclassified) Accumulate(
        IEnumerable<AllocationEntry> entries,
        Func<AllocationEntry, bool> belongs)
    {
        decimal active = 0m, delivered = 0m, failed = 0m, unclassified = 0m;
        HashSet<int>? seenIds = null;

        foreach (var entry in entries)
        {
            if (!belongs(entry))
            {
                continue;
            }

            if (entry.Id < 0)
            {
                throw new ArgumentException($"Tahsis kimliği negatif olamaz ({entry.Id}).", nameof(entries));
            }

            if (entry.Quantity <= 0)
            {
                throw new ArgumentException($"Tahsis (Id = {entry.Id}) miktarı pozitif olmalıdır.", nameof(entries));
            }

            if (entry.Id > 0)
            {
                seenIds ??= [];
                if (!seenIds.Add(entry.Id))
                {
                    throw new ArgumentException($"{entry.Id} kimlikli tahsis birden fazla verildi; aynı tahsis iki kez sayılamaz.", nameof(entries));
                }
            }

            switch (AllocationStatusClassifier.Classify(entry.Status))
            {
                case AllocationQuantityKind.Active:
                    active += entry.Quantity;
                    break;
                case AllocationQuantityKind.Delivered:
                    delivered += entry.Quantity;
                    break;
                case AllocationQuantityKind.DeliveryFailed:
                    failed += entry.Quantity;
                    break;
                case AllocationQuantityKind.Released:
                    break;
                default:
                    unclassified += entry.Quantity;
                    break;
            }
        }

        return (active, delivered, failed, unclassified);
    }
}
