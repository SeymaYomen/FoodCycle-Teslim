using FoodCycle.Entities.Food;

namespace FoodCycle.Tests.Entities;

/// <summary>
/// Enum üyelerinin belgelerdeki değerlerle (DD-08, DD-21, DD-27; baseline §3) uyumunu denetler.
/// Fazladan veya eksik üye eklenmesi bu testlerde görünür olur.
/// </summary>
public class FoodEnumTests
{
    [Fact]
    public void FoodCategory_BelgelerdekiBesKategoriyiBirebirIcerir()
    {
        Assert.Equal(
            ["BakeryGoods", "FruitVegetable", "PackagedGoods", "DairyProducts", "PreparedMeals"],
            Enum.GetNames<FoodCategory>());
    }

    [Fact]
    public void StorageCondition_YalnizcaUcDegerIcerir_SicaklikOlcumuIcermez()
    {
        Assert.Equal(["Ambient", "Chilled", "Frozen"], Enum.GetNames<StorageCondition>());
    }

    [Fact]
    public void Unit_YalnizcaAdetKgVePaketIcerir()
    {
        Assert.Equal(["Adet", "Kg", "Paket"], Enum.GetNames<Unit>());
    }

    [Fact]
    public void TanimsizDegerler_EnumTarafindanTanimliSayilmaz()
    {
        Assert.False(Enum.IsDefined((FoodCategory)999));
        Assert.False(Enum.IsDefined((StorageCondition)999));
        Assert.False(Enum.IsDefined((Unit)999));
        Assert.False(Enum.IsDefined((FoodCategory)(-1)));
    }

    [Theory]
    [InlineData("BakeryGoods", true)]
    [InlineData("DairyProducts", true)]
    [InlineData("Dairy", false)]
    [InlineData("Bakery", false)]
    [InlineData("", false)]
    public void FoodCategory_YalnizcaTamAdlaAyristirilir(string metin, bool beklenen)
    {
        Assert.Equal(beklenen, Enum.TryParse(metin, ignoreCase: false, out FoodCategory sonuc) && Enum.IsDefined(sonuc));
    }
}
