using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Entities.Food;

/// <summary>
/// Süt ürünleri ve hazırlanmış yemekler için kontrollü saklama gerektiren gıda ürünü (DD-27).
/// Oda sıcaklığında (<see cref="StorageCondition.Ambient"/>) saklamayı yalnızca bağışçı ürünü raf ömürlü
/// olarak beyan etmişse kabul eder (DD-21).
/// </summary>
/// <remarks>Raf ömürlü beyanı bağışçı beyanıdır; yazılım ürünün gerçekten raf ömürlü olduğunu doğrulayamaz.</remarks>
public sealed class ControlledStorageFoodProduct : FoodProduct
{
    /// <summary>Bu tipin temsil ettiği kategoriler.</summary>
    public static bool Supports(FoodCategory category) =>
        category is FoodCategory.DairyProducts or FoodCategory.PreparedMeals;

    /// <exception cref="ArgumentOutOfRangeException">Kategori tanımsızsa.</exception>
    /// <exception cref="ArgumentException">Kategori bu tipe eşlenmemişse.</exception>
    public ControlledStorageFoodProduct(FoodCategory category)
        : base(category)
    {
        if (!Supports(category))
        {
            throw new ArgumentException($"{category} kategorisi ControlledStorageFoodProduct ile temsil edilemez.", nameof(category));
        }
    }

    protected override void ValidateStorage(DonationItem item, ICollection<ValidationError> errors)
    {
        if (item.StorageCondition == StorageCondition.Ambient && !item.IsShelfStable)
        {
            errors.Add(new(
                nameof(DonationItem.IsShelfStable),
                "Süt ürünleri ve hazırlanmış yemekler oda sıcaklığında saklanacaksa raf ömürlü beyanı işaretlenmelidir " +
                "(bağışçı beyanıdır; yazılım doğrulamaz)."));
        }
    }
}
