using FoodCycle.Business.Matching;

namespace FoodCycle.Tests.Business.Matching;

/// <summary>DD-22: ürün adı normalizasyonu (sabit tr-TR, boşluk sadeleştirme); girilen ad değişmez, yalnızca karşılaştırma içindir.</summary>
public class ProductNameNormalizerTests
{
    [Theory]
    [InlineData("Ekmek", "ekmek")]
    [InlineData("  ekmek  ", "ekmek")]
    [InlineData("Izgara   Köfte", "ızgara köfte")]
    [InlineData("IZGARA KÖFTE", "ızgara köfte")]
    [InlineData("İstanbul Simidi", "istanbul simidi")]
    [InlineData("\tSüt\r\n Ürünü ", "süt ürünü")]
    public void Normalize_BaslangicVeSondaBoslukSilinir_ArdisikBosluklarTekOlur_TrTRKucukHarf(string girdi, string beklenen)
    {
        Assert.Equal(beklenen, ProductNameNormalizer.Normalize(girdi));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public void Normalize_BosVeyaBoslukOlanAd_BosMetinDoner(string? girdi)
    {
        Assert.Equal(string.Empty, ProductNameNormalizer.Normalize(girdi));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("")]
    public void Normalize_CalismaKulturundenBagimsizdir_NFR04(string kultur)
    {
        var onceki = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(kultur);

            Assert.Equal("ızgara ıspanak", ProductNameNormalizer.Normalize("IZGARA ISPANAK"));
            Assert.Equal("istanbul", ProductNameNormalizer.Normalize("İSTANBUL"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = onceki;
        }
    }
}
