using FoodCycle.Entities.Donations;

namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Bağış (ve kalemleri) erişimi (DD-41). Kayıt sonrası düzenleme ve silme yoktur (DD-42, P-3); bu nedenle
/// <c>Update</c> ve <c>Delete</c> tanımlanmamıştır.
/// </summary>
public interface IDonationRepository
{
    /// <summary>
    /// Yeni bir bağışı ve kalemlerini kaydeder. Bağışın ve bütün kalemlerin <c>Id</c> değeri 0 olmalıdır.
    /// Dönen örnek, kalıcı kimlikli <b>yeni</b> bir örnektir (bağış ve kalemlerin <c>Id</c>, kalemlerin <c>DonationId</c>
    /// değerleri dolu); verilen örnek değişmez ve çağıran dönen örneği kullanır.
    /// </summary>
    Donation Add(Donation donation);

    Donation? GetById(int id);

    /// <summary>Verilen kalemi içeren bağışı döndürür; yoksa <c>null</c>.</summary>
    Donation? GetByItemId(int itemId);

    IReadOnlyList<Donation> GetByDonor(int donorId);

    IReadOnlyList<Donation> GetAll();
}
