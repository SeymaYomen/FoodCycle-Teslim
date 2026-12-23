using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Entities.Food;

/// <summary>
/// Unlu mamul, meyve-sebze ve paketli ürünler için standart gıda ürünü (DD-27). Ortak kurallara ek bir
/// saklama kısıtı koymaz.
/// </summary>
public sealed class StandardFoodProduct : FoodProduct
{
    /// <summary>Bu tipin temsil ettiği kategoriler.</summary>
    public static bool Supports(FoodCategory category) =>
        category is FoodCategory.BakeryGoods or FoodCategory.FruitVegetable or FoodCategory.PackagedGoods;

    /// <exception cref="ArgumentOutOfRangeException">Kategori tanımsızsa.</exception>
    /// <exception cref="ArgumentException">Kategori bu tipe eşlenmemişse.</exception>
    public StandardFoodProduct(FoodCategory category)
        : base(category)
    {
        if (!Supports(category))
        {
            throw new ArgumentException($"{category} kategorisi StandardFoodProduct ile temsil edilemez.", nameof(category));
        }
    }

    protected override void ValidateStorage(DonationItem item, ICollection<ValidationError> errors)
    {
        // Standart kategorilerde ek saklama kısıtı yoktur (DD-21); IsShelfStable yok sayılır.
    }
}
