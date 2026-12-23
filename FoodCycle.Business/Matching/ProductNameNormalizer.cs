using System.Globalization;

namespace FoodCycle.Business.Matching;

/// <summary>
/// Ürün adı normalizasyonu (DD-22): baştaki ve sondaki boşluklar silinir, aradaki ardışık boşluklar tek boşluğa indirilir ve küçük harfe
/// çevirme sabit <c>tr-TR</c> kültürüyle yapılır; <c>CurrentCulture</c> kullanılmaz (sonuç makineye göre değişmesin, NFR-04). Girilen ad
/// saklandığı gibi kalır; normalizasyon yalnızca karşılaştırma içindir.
/// </summary>
public static class ProductNameNormalizer
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Normalize edilmiş ad; <c>null</c> veya yalnızca boşluk için boş metin.</summary>
    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        return string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLower(Turkish);
    }
}
