namespace FoodCycle.Entities.Food;

/// <summary>
/// Gıda kategorileri (baseline §3). Her kategori tam olarak bir somut <c>FoodProduct</c> tipine eşlenir
/// (DD-27): <see cref="BakeryGoods"/>, <see cref="FruitVegetable"/> ve <see cref="PackagedGoods"/> standart tipe;
/// <see cref="DairyProducts"/> ve <see cref="PreparedMeals"/> kontrollü saklama tipine.
/// </summary>
public enum FoodCategory
{
    /// <summary>Unlu mamuller.</summary>
    BakeryGoods,

    /// <summary>Meyve-sebze.</summary>
    FruitVegetable,

    /// <summary>Paketli ürünler.</summary>
    PackagedGoods,

    /// <summary>Süt ürünleri.</summary>
    DairyProducts,

    /// <summary>Hazırlanmış yemekler. Sıcak muhafaza gerektiren yemeğin dağıtımı ilk sürümde desteklenmez (DD-25).</summary>
    PreparedMeals
}
