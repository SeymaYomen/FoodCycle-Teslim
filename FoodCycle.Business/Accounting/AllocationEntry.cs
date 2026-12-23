using FoodCycle.Entities.Allocations;

namespace FoodCycle.Business.Accounting;

/// <summary>
/// Miktar hesabının girdisi olan, <see cref="Allocation"/>'dan bağımsız küçük kayıt (DD-41). İki amaçla vardır: (1) tanımsız
/// bir durum değeri gerçek bir <c>Allocation</c> ile üretilemeyeceğinden savunma davranışının sınanabilmesi; (2) eşleştirme
/// sırasında henüz kaydedilmemiş önerilerin hesaba katılabilmesi (F3-6).
/// </summary>
/// <param name="Id">Kalıcı kimlik; 0, henüz kaydedilmemiş aday demektir.</param>
/// <remarks>
/// <see cref="Id"/> 0 olan girişler ayrı adaylar sayılır ve yinelenme denetimine girmez; aynı adayı iki kez eklememek
/// çağıranın sorumluluğundadır. Pozitif kimlikler ise tekrar edemez.
/// </remarks>
public readonly record struct AllocationEntry(int Id, int DonationItemId, int NeedRequestId, decimal Quantity, AllocationStatus Status)
{
    /// <exception cref="ArgumentNullException"><paramref name="allocation"/> null ise.</exception>
    public static AllocationEntry From(Allocation allocation)
    {
        ArgumentNullException.ThrowIfNull(allocation);

        return new AllocationEntry(allocation.Id, allocation.DonationItemId, allocation.NeedRequestId, allocation.Quantity, allocation.Status);
    }
}
