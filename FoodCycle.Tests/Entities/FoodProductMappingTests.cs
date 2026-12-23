using System.Reflection;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;

namespace FoodCycle.Tests.Entities;

/// <summary>Kategori–tip eşlemesi (AT-33), kategoriye özgü saklama kuralı (AT-24) ve polimorfizm.</summary>
public class FoodProductMappingTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static DonationItem Kalem(FoodCategory kategori, string ad, StorageCondition saklama, bool rafOmurlu) => new()
    {
        Category = kategori,
        ProductName = ad,
        TotalQuantity = 10,
        Unit = Unit.Adet,
        StorageCondition = saklama,
        IsShelfStable = rafOmurlu,
        DeliveryDeadline = T0.AddHours(24)
    };

    // --- AT-33 (a): her kategori doğru somut tipe eşlenir ---

    [Theory]
    [InlineData(FoodCategory.BakeryGoods, typeof(StandardFoodProduct))]
    [InlineData(FoodCategory.FruitVegetable, typeof(StandardFoodProduct))]
    [InlineData(FoodCategory.PackagedGoods, typeof(StandardFoodProduct))]
    [InlineData(FoodCategory.DairyProducts, typeof(ControlledStorageFoodProduct))]
    [InlineData(FoodCategory.PreparedMeals, typeof(ControlledStorageFoodProduct))]
    public void For_KategoriyiDD27EslemesindekiSomutTipeCevirir(FoodCategory kategori, Type beklenenTip)
    {
        FoodProduct urun = FoodProduct.For(kategori);

        Assert.IsType(beklenenTip, urun);
        Assert.Equal(kategori, urun.Category);
    }

    [Fact]
    public void Eslesme_HerTanimliKategoriTamBirSomutTipeAittir()
    {
        // Yeni bir FoodCategory üyesi eşlenmeden eklenirse bu test kırılır.
        foreach (FoodCategory kategori in Enum.GetValues<FoodCategory>())
        {
            bool standart = StandardFoodProduct.Supports(kategori);
            bool kontrollu = ControlledStorageFoodProduct.Supports(kategori);

            Assert.True(standart ^ kontrollu, $"{kategori} tam bir somut tipe eşlenmelidir.");
            Assert.Equal(kategori, FoodProduct.For(kategori).Category);
        }
    }

    // --- AT-33 (b), (c), (d): uyumsuz veya tanımsız kategori reddedilir ---

    [Theory]
    [InlineData(FoodCategory.BakeryGoods)]
    [InlineData(FoodCategory.FruitVegetable)]
    [InlineData(FoodCategory.PackagedGoods)]
    public void KontrolluSaklamaTipi_StandartKategorileriReddeder(FoodCategory kategori)
    {
        var hata = Assert.Throws<ArgumentException>(() => new ControlledStorageFoodProduct(kategori));

        Assert.Equal("category", hata.ParamName);
    }

    [Theory]
    [InlineData(FoodCategory.DairyProducts)]
    [InlineData(FoodCategory.PreparedMeals)]
    public void StandartTip_KontrolluKategorileriReddeder(FoodCategory kategori)
    {
        var hata = Assert.Throws<ArgumentException>(() => new StandardFoodProduct(kategori));

        Assert.Equal("category", hata.ParamName);
    }

    [Fact]
    public void TanimsizKategori_OlusturmadaVeEslemedeReddedilir()
    {
        var tanimsiz = (FoodCategory)999;

        Assert.Throws<ArgumentOutOfRangeException>(() => FoodProduct.For(tanimsiz));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StandardFoodProduct(tanimsiz));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ControlledStorageFoodProduct(tanimsiz));
        Assert.False(StandardFoodProduct.Supports(tanimsiz));
        Assert.False(ControlledStorageFoodProduct.Supports(tanimsiz));
    }

    [Fact]
    public void Category_OlusturulduktanSonraDegistirilemez()
    {
        Assert.Null(typeof(FoodProduct).GetProperty(nameof(FoodProduct.Category))!.SetMethod);
    }

    // --- AT-24 ve AT-33 (e): kategoriye özgü saklama kuralı ---

    [Theory]
    // (ad, kategori, saklama, raf ömürlü, beklenen geçerlilik, doğrulayan tip)
    [InlineData("UHT süt", FoodCategory.DairyProducts, StorageCondition.Ambient, true, true, typeof(ControlledStorageFoodProduct))]
    [InlineData("Yoğurt", FoodCategory.DairyProducts, StorageCondition.Ambient, false, false, typeof(ControlledStorageFoodProduct))]
    [InlineData("Yoğurt", FoodCategory.DairyProducts, StorageCondition.Chilled, false, true, typeof(ControlledStorageFoodProduct))]
    [InlineData("Konserve yemek", FoodCategory.PreparedMeals, StorageCondition.Ambient, true, true, typeof(ControlledStorageFoodProduct))]
    [InlineData("Mercimek çorbası", FoodCategory.PreparedMeals, StorageCondition.Ambient, false, false, typeof(ControlledStorageFoodProduct))]
    [InlineData("Mercimek çorbası", FoodCategory.PreparedMeals, StorageCondition.Chilled, false, true, typeof(ControlledStorageFoodProduct))]
    [InlineData("Dondurulmuş yemek", FoodCategory.PreparedMeals, StorageCondition.Frozen, false, true, typeof(ControlledStorageFoodProduct))]
    [InlineData("Simit", FoodCategory.BakeryGoods, StorageCondition.Ambient, false, true, typeof(StandardFoodProduct))]
    [InlineData("Elma", FoodCategory.FruitVegetable, StorageCondition.Ambient, false, true, typeof(StandardFoodProduct))]
    [InlineData("Makarna", FoodCategory.PackagedGoods, StorageCondition.Ambient, false, true, typeof(StandardFoodProduct))]
    public void SaklamaKurali_KategoriyeGoreFarklilasir(
        string ad, FoodCategory kategori, StorageCondition saklama, bool rafOmurlu, bool beklenenGecerli, Type dogrulayanTip)
    {
        FoodProduct urun = FoodProduct.For(kategori);

        var sonuc = urun.Validate(Kalem(kategori, ad, saklama, rafOmurlu), T0);

        Assert.IsType(dogrulayanTip, urun);
        Assert.Equal(beklenenGecerli, sonuc.IsValid);
        if (!beklenenGecerli)
        {
            Assert.Equal([nameof(DonationItem.IsShelfStable)], sonuc.Errors.Select(h => h.Field));
        }
    }

    [Fact]
    public void RafOmurluIletisi_BeyanOldugunuBelirtir_GidaGuvenligiIddiasiTasimaz()
    {
        var sonuc = FoodProduct.For(FoodCategory.DairyProducts)
            .Validate(Kalem(FoodCategory.DairyProducts, "Yoğurt", StorageCondition.Ambient, false), T0);

        string ileti = sonuc.Errors.Single().Message;

        Assert.Contains("beyan", ileti, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("güvenli", ileti, StringComparison.OrdinalIgnoreCase);
    }

    // --- Polimorfizm ---

    [Fact]
    public void AyniDogrulamaCagrisi_CalismaZamaniTipineGoreFarkliSonucVerir()
    {
        // Aynı alanlara sahip iki kalem (yalnızca kategori farklı): oda sıcaklığı, raf ömürlü beyanı yok.
        DonationItem unluKalem = Kalem(FoodCategory.BakeryGoods, "Ürün", StorageCondition.Ambient, false);
        DonationItem sutKalem = Kalem(FoodCategory.DairyProducts, "Ürün", StorageCondition.Ambient, false);

        // Çağıran yalnızca taban tipi bilir; davranış çalışma zamanı tipinden gelir.
        (FoodProduct urun, DonationItem kalem)[] eslesmeler =
        [
            (FoodProduct.For(FoodCategory.BakeryGoods), unluKalem),
            (FoodProduct.For(FoodCategory.DairyProducts), sutKalem)
        ];

        bool[] gecerlilik = eslesmeler.Select(e => e.urun.Validate(e.kalem, T0).IsValid).ToArray();

        Assert.Equal([true, false], gecerlilik);
    }

    [Fact]
    public void ValidateStorage_TabandaSoyutKorumaliDir_HerSomutTipKendiKararinitVerir()
    {
        const BindingFlags Bayraklar = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        MethodInfo tabanKanca = typeof(FoodProduct).GetMethod("ValidateStorage", Bayraklar)!;
        Assert.True(tabanKanca.IsAbstract);
        Assert.True(tabanKanca.IsFamily);

        foreach (Type somut in new[] { typeof(StandardFoodProduct), typeof(ControlledStorageFoodProduct) })
        {
            MethodInfo? gecersizKilma = somut.GetMethod("ValidateStorage", Bayraklar);

            // Somut tip kancayı kendisi geçersiz kılar (override); taban tanımına bağlanır.
            Assert.NotNull(gecersizKilma);
            Assert.False(gecersizKilma.IsAbstract);
            Assert.Equal(typeof(FoodProduct), gecersizKilma.GetBaseDefinition().DeclaringType);
        }
    }

    [Fact]
    public void Validate_SablonMetottur_OverrideEdilemez_TabanSoyutTir()
    {
        MethodInfo validate = typeof(FoodProduct).GetMethod(nameof(FoodProduct.Validate))!;

        Assert.False(validate.IsVirtual);
        Assert.True(typeof(FoodProduct).IsAbstract);
        Assert.True(typeof(StandardFoodProduct).IsSealed);
        Assert.True(typeof(ControlledStorageFoodProduct).IsSealed);
        Assert.Null(typeof(StandardFoodProduct).GetMethod(nameof(FoodProduct.Validate), BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
        Assert.Null(typeof(ControlledStorageFoodProduct).GetMethod(nameof(FoodProduct.Validate), BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
    }

    [Fact]
    public void OrtakKurallar_IkiTipteAyniSekildeCalisir_TekrarYazilmamistir()
    {
        // Ortak kural ihlali (boş ürün adı) iki tipte de aynı alanda aynı iletiyle bildirilir.
        DonationItem unlu = Kalem(FoodCategory.BakeryGoods, " ", StorageCondition.Ambient, false);
        DonationItem sut = Kalem(FoodCategory.DairyProducts, " ", StorageCondition.Chilled, false);

        var unluSonuc = FoodProduct.For(FoodCategory.BakeryGoods).Validate(unlu, T0);
        var sutSonuc = FoodProduct.For(FoodCategory.DairyProducts).Validate(sut, T0);

        Assert.Equal(unluSonuc.Errors, sutSonuc.Errors);
        Assert.Equal([nameof(DonationItem.ProductName)], unluSonuc.Errors.Select(h => h.Field));
    }
}
