using System.Reflection;
using System.Runtime.CompilerServices;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;

namespace FoodCycle.Tests.Entities;

public class DonationItemTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private const BindingFlags Tumu = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    // --- Taslak: eksik girdiyle oluşturulabilir ---

    [Fact]
    public void BosTaslak_OlusturulabilirVeHicbirSeyiSecilmisSaymaz()
    {
        var kalem = new DonationItem();

        Assert.Equal(0, kalem.Id);
        Assert.Equal(0, kalem.DonationId);
        Assert.Null(kalem.Category);
        Assert.Null(kalem.ProductName);
        Assert.Equal(0m, kalem.TotalQuantity);
        Assert.Null(kalem.Unit);
        Assert.Null(kalem.ExpiryAt);
        Assert.Null(kalem.DeliveryDeadline);
        Assert.Null(kalem.StorageCondition);
        Assert.False(kalem.IsShelfStable);
        Assert.Null(kalem.PackagingInfo);
    }

    [Fact]
    public void EksikKategoriVeBirimIcerenTaslak_DigerAlanlariSaklar()
    {
        var kalem = new DonationItem { ProductName = "Ekmek", TotalQuantity = 30, StorageCondition = StorageCondition.Ambient };

        Assert.Null(kalem.Category);
        Assert.Null(kalem.Unit);
        Assert.Equal("Ekmek", kalem.ProductName);
        Assert.Equal(30m, kalem.TotalQuantity);
        Assert.Equal(StorageCondition.Ambient, kalem.StorageCondition);
    }

    [Fact]
    public void SecilmemisEnumlar_NullDur_IlkEnumDegerineDonmez()
    {
        var kalem = new DonationItem();

        // Seçilmemiş kategori, birim ve saklama koşulu BakeryGoods, Adet ve Ambient ile karışmamalıdır.
        Assert.False(kalem.Category.HasValue);
        Assert.False(kalem.Unit.HasValue);
        Assert.False(kalem.StorageCondition.HasValue);
        Assert.NotEqual(FoodCategory.BakeryGoods, kalem.Category);
        Assert.NotEqual(Unit.Adet, kalem.Unit);
        Assert.NotEqual(StorageCondition.Ambient, kalem.StorageCondition);
    }

    // --- Geçerli ürün bilgileri ---

    [Fact]
    public void GecerliUrunBilgileri_AynenSaklanir()
    {
        var kalem = new DonationItem
        {
            Id = 12,
            DonationId = 7,
            Category = FoodCategory.DairyProducts,
            ProductName = "UHT süt",
            TotalQuantity = 24,
            Unit = Unit.Adet,
            ExpiryAt = T0.AddDays(30),
            DeliveryDeadline = T0.AddDays(2),
            StorageCondition = StorageCondition.Ambient,
            IsShelfStable = true,
            PackagingInfo = "1 L karton"
        };

        Assert.Equal(12, kalem.Id);
        Assert.Equal(7, kalem.DonationId);
        Assert.Equal(FoodCategory.DairyProducts, kalem.Category);
        Assert.Equal("UHT süt", kalem.ProductName);
        Assert.Equal(24m, kalem.TotalQuantity);
        Assert.Equal(Unit.Adet, kalem.Unit);
        Assert.Equal(T0.AddDays(30), kalem.ExpiryAt);
        Assert.Equal(T0.AddDays(2), kalem.DeliveryDeadline);
        Assert.Equal(StorageCondition.Ambient, kalem.StorageCondition);
        Assert.True(kalem.IsShelfStable);
        Assert.Equal("1 L karton", kalem.PackagingInfo);
    }

    [Fact]
    public void UrunAdi_GirildigiGibiSaklanir_Temizlenmez()
    {
        // DD-22: ad olduğu gibi saklanır; normalizasyon yalnızca karşılaştırma içindir.
        var kalem = new DonationItem { ProductName = "  Izgara   Köfte " };

        Assert.Equal("  Izgara   Köfte ", kalem.ProductName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BosUrunAdi_TaslakOlarakKabulEdilir(string? ad)
    {
        var kalem = new DonationItem { ProductName = ad };

        Assert.Equal(ad, kalem.ProductName);
    }

    [Fact]
    public void IsKuraliAcisindanGecersizDegerler_TaslakOlarakKabulEdilir_DogrulamaBaskaYerdedir()
    {
        // Miktar, zaman ve saklama kuralları FoodProduct.Validate'in işidir (FR-06); kalem bunları reddetmez.
        var kalem = new DonationItem
        {
            TotalQuantity = -3m,
            ExpiryAt = T0.AddDays(-1),
            DeliveryDeadline = T0.AddDays(-2),
            PackagingInfo = "Üretim: 01.12.2026"
        };

        Assert.Equal(-3m, kalem.TotalQuantity);
        Assert.Equal(T0.AddDays(-1), kalem.ExpiryAt);
        Assert.Equal(T0.AddDays(-2), kalem.DeliveryDeadline);
        Assert.Equal("Üretim: 01.12.2026", kalem.PackagingInfo);
    }

    // --- Ondalıklı miktar ---

    [Theory]
    [InlineData("0")]
    [InlineData("2.5")]
    [InlineData("0.125")]
    [InlineData("1000000.123")]
    public void Miktar_OndalikliDegeriKaybetmedenSaklar(string metin)
    {
        decimal miktar = decimal.Parse(metin, System.Globalization.CultureInfo.InvariantCulture);

        var kalem = new DonationItem { Unit = Unit.Kg, TotalQuantity = miktar };

        Assert.Equal(miktar, kalem.TotalQuantity);
    }

    // --- Zaman alanları ---

    [Fact]
    public void EksikZamanAlanlari_NullOlarakTemsilEdilir()
    {
        var kalem = new DonationItem { ProductName = "Elma" };

        Assert.Null(kalem.ExpiryAt);
        Assert.Null(kalem.DeliveryDeadline);
    }

    [Fact]
    public void IkiZamanAlani_BirbirindenBagimsizdir()
    {
        var yalnizSonKullanma = new DonationItem { ExpiryAt = T0.AddDays(1) };
        var yalnizSonTeslim = new DonationItem { DeliveryDeadline = T0.AddDays(1) };

        Assert.NotNull(yalnizSonKullanma.ExpiryAt);
        Assert.Null(yalnizSonKullanma.DeliveryDeadline);
        Assert.Null(yalnizSonTeslim.ExpiryAt);
        Assert.NotNull(yalnizSonTeslim.DeliveryDeadline);
    }

    [Fact]
    public void ZamanAlanlari_NullYapilabilir_VeYenidenDoldurulabilir()
    {
        var kalem = new DonationItem { ExpiryAt = T0, DeliveryDeadline = T0 };

        kalem.ExpiryAt = null;
        kalem.DeliveryDeadline = null;
        Assert.Null(kalem.ExpiryAt);
        Assert.Null(kalem.DeliveryDeadline);

        kalem.DeliveryDeadline = T0.AddHours(6);
        Assert.Equal(T0.AddHours(6), kalem.DeliveryDeadline);
    }

    // --- Raf ömürlü beyanı ---

    [Fact]
    public void IsShelfStable_VarsayilanOlarakFalseDir_VeBeyanKorunur()
    {
        Assert.False(new DonationItem().IsShelfStable);
        Assert.True(new DonationItem { IsShelfStable = true }.IsShelfStable);
        Assert.False(new DonationItem { IsShelfStable = false }.IsShelfStable);
    }

    [Fact]
    public void IsShelfStable_BaskaAlanlarGuncellenirkenDegismez()
    {
        var kalem = new DonationItem { IsShelfStable = true };

        kalem.ProductName = "UHT süt";
        kalem.StorageCondition = StorageCondition.Ambient;
        kalem.TotalQuantity = 12;

        Assert.True(kalem.IsShelfStable);
    }

    // --- Taslak alanları güncellenebilir ---

    [Fact]
    public void TaslakAlanlari_Guncellenebilir()
    {
        var kalem = new DonationItem();

        kalem.Category = FoodCategory.FruitVegetable;
        kalem.ProductName = "Elma";
        kalem.TotalQuantity = 5.5m;
        kalem.Unit = Unit.Kg;
        kalem.ExpiryAt = T0.AddDays(10);
        kalem.DeliveryDeadline = T0.AddDays(1);
        kalem.StorageCondition = StorageCondition.Chilled;
        kalem.IsShelfStable = true;
        kalem.PackagingInfo = "Kasa";

        Assert.Equal(FoodCategory.FruitVegetable, kalem.Category);
        Assert.Equal("Elma", kalem.ProductName);
        Assert.Equal(5.5m, kalem.TotalQuantity);
        Assert.Equal(Unit.Kg, kalem.Unit);
        Assert.Equal(T0.AddDays(10), kalem.ExpiryAt);
        Assert.Equal(T0.AddDays(1), kalem.DeliveryDeadline);
        Assert.Equal(StorageCondition.Chilled, kalem.StorageCondition);
        Assert.True(kalem.IsShelfStable);
        Assert.Equal("Kasa", kalem.PackagingInfo);
    }

    [Fact]
    public void TaslakAlanlari_SecimiGeriAlmak_IcinNullYapilabilir()
    {
        var kalem = new DonationItem
        {
            Category = FoodCategory.BakeryGoods,
            Unit = Unit.Paket,
            StorageCondition = StorageCondition.Frozen
        };

        kalem.Category = null;
        kalem.Unit = null;
        kalem.StorageCondition = null;

        Assert.Null(kalem.Category);
        Assert.Null(kalem.Unit);
        Assert.Null(kalem.StorageCondition);
    }

    [Fact]
    public void Guncelleme_KimlikleriDegistirmez()
    {
        var kalem = new DonationItem { Id = 5, DonationId = 9 };

        kalem.ProductName = "Ekmek";
        kalem.Category = FoodCategory.BakeryGoods;

        Assert.Equal(5, kalem.Id);
        Assert.Equal(9, kalem.DonationId);
    }

    [Fact]
    public void Guncelleme_YalnizcaHedefNesneyiEtkiler()
    {
        var a = new DonationItem { ProductName = "Ekmek" };
        var b = new DonationItem { ProductName = "Ekmek" };

        a.ProductName = "Simit";

        Assert.Equal("Simit", a.ProductName);
        Assert.Equal("Ekmek", b.ProductName);
    }

    // --- Kimlik ---

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void IdVeDonationId_SifirVePozitifDegerleriKabulEder(int deger)
    {
        var kalem = new DonationItem { Id = deger, DonationId = deger };

        Assert.Equal(deger, kalem.Id);
        Assert.Equal(deger, kalem.DonationId);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Id_NegatifDegeriReddeder(int deger)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DonationItem { Id = deger });
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void DonationId_NegatifDegeriReddeder(int deger)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DonationItem { DonationId = deger });
    }

    [Fact]
    public void Id_VeDonationId_YalnizcaOlusturulurkenAtanabilir()
    {
        foreach (string ad in new[] { nameof(DonationItem.Id), nameof(DonationItem.DonationId) })
        {
            MethodInfo atama = typeof(DonationItem).GetProperty(ad)!.SetMethod!;

            Assert.Contains(typeof(IsExternalInit), atama.ReturnParameter.GetRequiredCustomModifiers());
        }
    }

    // --- Yapısal bütünlük: tanımsız enum değeri ---

    [Fact]
    public void TanimsizEnumDegeri_Atanamaz()
    {
        var kalem = new DonationItem();

        Assert.Throws<ArgumentOutOfRangeException>(() => kalem.Category = (FoodCategory)999);
        Assert.Throws<ArgumentOutOfRangeException>(() => kalem.Unit = (Unit)999);
        Assert.Throws<ArgumentOutOfRangeException>(() => kalem.StorageCondition = (StorageCondition)999);
        Assert.Throws<ArgumentOutOfRangeException>(() => new DonationItem { Category = (FoodCategory)(-1) });
    }

    [Fact]
    public void TanimsizEnumDegeri_ReddedilinceOncekiDegerKorunur()
    {
        var kalem = new DonationItem { Category = FoodCategory.PackagedGoods, Unit = Unit.Paket };

        Assert.ThrowsAny<ArgumentException>(() => kalem.Category = (FoodCategory)999);
        Assert.ThrowsAny<ArgumentException>(() => kalem.Unit = (Unit)999);

        Assert.Equal(FoodCategory.PackagedGoods, kalem.Category);
        Assert.Equal(Unit.Paket, kalem.Unit);
    }

    [Fact]
    public void TanimliEnumDegerleri_VeNull_KabulEdilir()
    {
        var kalem = new DonationItem();

        foreach (FoodCategory kategori in Enum.GetValues<FoodCategory>())
        {
            kalem.Category = kategori;
            Assert.Equal(kategori, kalem.Category);
        }

        foreach (Unit birim in Enum.GetValues<Unit>())
        {
            kalem.Unit = birim;
            Assert.Equal(birim, kalem.Unit);
        }

        foreach (StorageCondition saklama in Enum.GetValues<StorageCondition>())
        {
            kalem.StorageCondition = saklama;
            Assert.Equal(saklama, kalem.StorageCondition);
        }
    }

    // --- Model sınırları ---

    [Fact]
    public void Kalem_FoodProductTipineBagimliDegildir()
    {
        // DD-27: DonationItem FoodProduct nesnesi değil, yalnızca FoodCategory değerini taşır.
        Type tip = typeof(DonationItem);
        var kullanilanTipler = new HashSet<Type>();

        foreach (PropertyInfo o in tip.GetProperties(Tumu))
        {
            kullanilanTipler.Add(o.PropertyType);
        }

        foreach (FieldInfo a in tip.GetFields(Tumu))
        {
            kullanilanTipler.Add(a.FieldType);
        }

        foreach (MethodBase m in tip.GetMethods(Tumu).Cast<MethodBase>().Concat(tip.GetConstructors(Tumu)))
        {
            if (m is MethodInfo metot)
            {
                kullanilanTipler.Add(metot.ReturnType);
            }

            foreach (ParameterInfo p in m.GetParameters())
            {
                kullanilanTipler.Add(p.ParameterType);
            }
        }

        Assert.DoesNotContain(kullanilanTipler, t => (t.FullName ?? t.Name).Contains("FoodProduct", StringComparison.Ordinal));
        Assert.Equal(typeof(object), tip.BaseType);
    }

    [Fact]
    public void Kalem_YalnizcaKategoriDegeriTasir_VeIzinliTipleriKullanir()
    {
        Type[] izinliTipler =
        [
            typeof(int), typeof(string), typeof(decimal), typeof(bool),
            typeof(FoodCategory?), typeof(Unit?), typeof(StorageCondition?), typeof(DateTime?)
        ];

        PropertyInfo[] ozellikler = typeof(DonationItem).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        Assert.All(ozellikler, o => Assert.Contains(o.PropertyType, izinliTipler));
        Assert.Contains(ozellikler, o => o.Name == nameof(DonationItem.Category) && o.PropertyType == typeof(FoodCategory?));
    }

    [Fact]
    public void Kalem_DogrulanmislikDurumuVeKullanilabilirMiktarTutmaz()
    {
        string[] adlar = typeof(DonationItem)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(o => o.Name)
            .ToArray();

        // Doğrulama zorunluluğu Business katmanında uygulanır; kullanılabilir miktar Allocation ile birlikte ele alınır.
        Assert.DoesNotContain("IsValidated", adlar);
        Assert.DoesNotContain("IsValid", adlar);
        Assert.DoesNotContain("AvailableQuantity", adlar);
    }

    [Fact]
    public void Kalem_MuhurluSinifTir()
    {
        Assert.True(typeof(DonationItem).IsSealed);
    }
}
