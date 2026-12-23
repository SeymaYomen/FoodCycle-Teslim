using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Tests.Entities;

/// <summary>Ortak doğrulama kuralları (FR-06): AT-02, AT-03, AT-14, UTC ve hata toplama.</summary>
public class FoodProductValidationTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static DonationItem Gecerli(FoodCategory kategori = FoodCategory.BakeryGoods) => new()
    {
        Category = kategori,
        ProductName = "Ekmek",
        TotalQuantity = 30,
        Unit = Unit.Adet,
        StorageCondition = kategori is FoodCategory.DairyProducts or FoodCategory.PreparedMeals
            ? StorageCondition.Chilled
            : StorageCondition.Ambient,
        DeliveryDeadline = T0.AddHours(24)
    };

    private static ValidationResult Dogrula(DonationItem kalem) => FoodProduct.ValidateItem(kalem, T0);

    private static string[] Alanlar(ValidationResult sonuc) => sonuc.Errors.Select(h => h.Field).ToArray();

    private static string Ileti(ValidationResult sonuc, string alan) => sonuc.Errors.Single(h => h.Field == alan).Message;

    // --- Geçerli kalem ---

    [Theory]
    [InlineData(FoodCategory.BakeryGoods)]
    [InlineData(FoodCategory.FruitVegetable)]
    [InlineData(FoodCategory.PackagedGoods)]
    [InlineData(FoodCategory.DairyProducts)]
    [InlineData(FoodCategory.PreparedMeals)]
    public void GecerliKalem_ButunKategorilerdeGecerlidir(FoodCategory kategori)
    {
        ValidationResult sonuc = Dogrula(Gecerli(kategori));

        Assert.True(sonuc.IsValid);
        Assert.Empty(sonuc.Errors);
    }

    [Fact]
    public void AmbalajBilgisi_IsteBagliDir()
    {
        DonationItem kalem = Gecerli();
        kalem.PackagingInfo = null;

        Assert.True(Dogrula(kalem).IsValid);
    }

    // --- AT-02: miktar ve birim–miktar uyumu ---

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-0.5")]
    public void Miktar_SifirVeNegatifDegeriReddedilir(string miktar)
    {
        DonationItem kalem = Gecerli();
        kalem.TotalQuantity = decimal.Parse(miktar, System.Globalization.CultureInfo.InvariantCulture);

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.TotalQuantity)], Alanlar(sonuc));
        Assert.Contains("sıfırdan büyük", Ileti(sonuc, nameof(DonationItem.TotalQuantity)));
    }

    [Theory]
    [InlineData(Unit.Adet, "2.5")]
    [InlineData(Unit.Paket, "1.5")]
    public void AdetVePaket_KesirliMiktariReddeder(Unit birim, string miktar)
    {
        DonationItem kalem = Gecerli();
        kalem.Unit = birim;
        kalem.TotalQuantity = decimal.Parse(miktar, System.Globalization.CultureInfo.InvariantCulture);

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.TotalQuantity)], Alanlar(sonuc));
        Assert.Contains("tam sayı", Ileti(sonuc, nameof(DonationItem.TotalQuantity)));
    }

    [Theory]
    [InlineData(Unit.Kg, "2.5")]
    [InlineData(Unit.Kg, "0.001")]
    [InlineData(Unit.Kg, "10")]
    [InlineData(Unit.Adet, "3")]
    [InlineData(Unit.Paket, "12")]
    public void GecerliMiktarBirimCiftleri_KabulEdilir(Unit birim, string miktar)
    {
        DonationItem kalem = Gecerli();
        kalem.Unit = birim;
        kalem.TotalQuantity = decimal.Parse(miktar, System.Globalization.CultureInfo.InvariantCulture);

        Assert.True(Dogrula(kalem).IsValid);
    }

    [Fact]
    public void NegatifKesirliAdet_TekMiktarHatasiUretir_TekrarEtmez()
    {
        DonationItem kalem = Gecerli();
        kalem.TotalQuantity = -2.5m;

        Assert.Equal([nameof(DonationItem.TotalQuantity)], Alanlar(Dogrula(kalem)));
    }

    [Fact]
    public void BirimSecilmemisse_TamSayiKontroluYapilmaz_YalnizcaBirimHatasiVardir()
    {
        DonationItem kalem = Gecerli();
        kalem.Unit = null;
        kalem.TotalQuantity = 2.5m;

        Assert.Equal([nameof(DonationItem.Unit)], Alanlar(Dogrula(kalem)));
    }

    // --- AT-03: zaman sınırı ---

    [Fact]
    public void SonKullanmaGecmisse_HataVerir_VeAlanAdiIletidedir()
    {
        DonationItem kalem = Gecerli();
        kalem.DeliveryDeadline = null;
        kalem.ExpiryAt = T0.AddDays(-1);

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.ExpiryAt)], Alanlar(sonuc));
        Assert.Contains("son kullanma", Ileti(sonuc, nameof(DonationItem.ExpiryAt)), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("geçmiş", Ileti(sonuc, nameof(DonationItem.ExpiryAt)));
    }

    [Fact]
    public void SonTeslimGecmis_SonKullanmaGelecekte_YalnizcaSonTeslimHatasiVardir()
    {
        DonationItem kalem = Gecerli();
        kalem.ExpiryAt = T0.AddDays(5);
        kalem.DeliveryDeadline = T0.AddHours(-2);

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.DeliveryDeadline)], Alanlar(sonuc));
        Assert.Contains("son teslim", Ileti(sonuc, nameof(DonationItem.DeliveryDeadline)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void IkiTarihDeGecmisse_IkisiIcinAyriHataVerir()
    {
        DonationItem kalem = Gecerli();
        kalem.ExpiryAt = T0.AddDays(-3);
        kalem.DeliveryDeadline = T0.AddDays(-1);

        Assert.Equal([nameof(DonationItem.ExpiryAt), nameof(DonationItem.DeliveryDeadline)], Alanlar(Dogrula(kalem)));
    }

    [Fact]
    public void ZamanSiniri_NowUtcyeEsitZamanGecersiz_BirTikSonrasiGecerlidir()
    {
        DonationItem esit = Gecerli();
        esit.DeliveryDeadline = T0;
        DonationItem sonra = Gecerli();
        sonra.DeliveryDeadline = T0.AddTicks(1);

        Assert.Equal([nameof(DonationItem.DeliveryDeadline)], Alanlar(Dogrula(esit)));
        Assert.True(Dogrula(sonra).IsValid);
    }

    // --- AT-14: eksik ve bozuk alanlar ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UrunAdiBosOldugunda_UrunAdiHatasiVerir(string? ad)
    {
        DonationItem kalem = Gecerli();
        kalem.ProductName = ad;

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.ProductName)], Alanlar(sonuc));
        Assert.Contains("ürün adı", Ileti(sonuc, nameof(DonationItem.ProductName)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BirimSecilmemisse_BirimHatasiVerir()
    {
        DonationItem kalem = Gecerli();
        kalem.Unit = null;

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.Unit)], Alanlar(sonuc));
        Assert.Contains("birim", Ileti(sonuc, nameof(DonationItem.Unit)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SaklamaKosuluSecilmemisse_SaklamaHatasiVerir()
    {
        DonationItem kalem = Gecerli();
        kalem.StorageCondition = null;

        Assert.Equal([nameof(DonationItem.StorageCondition)], Alanlar(Dogrula(kalem)));
    }

    [Fact]
    public void IkiZamanAlaniDaBossa_TekExpiryAtHatasiVerir_IletiIkisiniAnlatir()
    {
        DonationItem kalem = Gecerli();
        kalem.DeliveryDeadline = null;

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.ExpiryAt)], Alanlar(sonuc));
        Assert.Contains("son kullanma/teslim zamanı", Ileti(sonuc, nameof(DonationItem.ExpiryAt)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UretimTarihiYalnizcaAmbalajBilgisindeyse_ZamanKuraliniKarsilamaz()
    {
        DonationItem kalem = Gecerli();
        kalem.DeliveryDeadline = null;
        kalem.PackagingInfo = "Üretim: 01.12.2026";

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.ExpiryAt)], Alanlar(sonuc));
    }

    [Fact]
    public void TekZamanAlani_Yeterlidir()
    {
        DonationItem yalnizSonTeslim = Gecerli();
        yalnizSonTeslim.ExpiryAt = null;
        yalnizSonTeslim.DeliveryDeadline = T0.AddHours(24);

        DonationItem yalnizSonKullanma = Gecerli();
        yalnizSonKullanma.DeliveryDeadline = null;
        yalnizSonKullanma.ExpiryAt = T0.AddHours(24);

        Assert.True(Dogrula(yalnizSonTeslim).IsValid);
        Assert.True(Dogrula(yalnizSonKullanma).IsValid);
    }

    // --- Hata toplama ---

    [Fact]
    public void BirdenFazlaHata_BirlikteToplanir_UrunAdiBirimVeZaman()
    {
        DonationItem kalem = Gecerli();
        kalem.ProductName = " ";
        kalem.Unit = null;
        kalem.DeliveryDeadline = null;

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal(
            [nameof(DonationItem.ProductName), nameof(DonationItem.Unit), nameof(DonationItem.ExpiryAt)],
            Alanlar(sonuc));
        Assert.Contains("ürün adı", Ileti(sonuc, nameof(DonationItem.ProductName)), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("birim", Ileti(sonuc, nameof(DonationItem.Unit)), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("son kullanma/teslim zamanı", Ileti(sonuc, nameof(DonationItem.ExpiryAt)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Hatalar_SabitSiradaUretilir_VeAyniGirdiAyniSonucuVerir()
    {
        DonationItem kalem = new();

        string[] beklenen =
        [
            nameof(DonationItem.Category),
            nameof(DonationItem.ProductName),
            nameof(DonationItem.TotalQuantity),
            nameof(DonationItem.Unit),
            nameof(DonationItem.StorageCondition),
            nameof(DonationItem.ExpiryAt)
        ];

        Assert.Equal(beklenen, Alanlar(Dogrula(kalem)));
        Assert.Equal(Dogrula(kalem).Errors, Dogrula(kalem).Errors);
    }

    // --- Kategori seçilmemiş (D1) ---

    [Fact]
    public void KategoriNull_KategoriHatasiVerir_DigerGecerliAlanlarHataUretmez()
    {
        DonationItem kalem = Gecerli();
        kalem.Category = null;

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.Category)], Alanlar(sonuc));
        Assert.Contains("kategori", Ileti(sonuc, nameof(DonationItem.Category)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void KategoriNull_DigerAlanHatalariDaBirlikteRaporlanir()
    {
        DonationItem kalem = new() { StorageCondition = StorageCondition.Chilled };

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal(
            [
                nameof(DonationItem.Category),
                nameof(DonationItem.ProductName),
                nameof(DonationItem.TotalQuantity),
                nameof(DonationItem.Unit),
                nameof(DonationItem.ExpiryAt)
            ],
            Alanlar(sonuc));
    }

    [Fact]
    public void SomutTipUzerindenDogrulama_KategoriNullIseKategoriHatasiniDaRaporlar()
    {
        DonationItem kalem = Gecerli();
        kalem.Category = null;

        ValidationResult sonuc = new StandardFoodProduct(FoodCategory.BakeryGoods).Validate(kalem, T0);

        Assert.Equal([nameof(DonationItem.Category)], Alanlar(sonuc));
    }

    [Theory]
    [InlineData(FoodCategory.BakeryGoods)]
    [InlineData(FoodCategory.DairyProducts)]
    public void ValidateItem_KategoriVarsa_DogruAltSinifaYonlendirir_SonucAyniDir(FoodCategory kategori)
    {
        DonationItem kalem = Gecerli(kategori);
        kalem.StorageCondition = StorageCondition.Ambient;
        kalem.IsShelfStable = false;
        kalem.ProductName = null;

        ValidationResult dispatcher = FoodProduct.ValidateItem(kalem, T0);
        ValidationResult dogrudan = FoodProduct.For(kategori).Validate(kalem, T0);

        Assert.Equal(dogrudan.Errors, dispatcher.Errors);
    }

    // --- UTC ---

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void SonKullanma_UtcOlmayanTarih_HataVerir_DonusturulmezVeKarsilastirilmaz(DateTimeKind tur)
    {
        // Geçmiş bir tarih olsa bile UTC hatası tek hata olarak bildirilir; karşılaştırma yapılmaz.
        DateTime gecmis = DateTime.SpecifyKind(T0.AddDays(-10), tur);
        DonationItem kalem = Gecerli();
        kalem.ExpiryAt = gecmis;

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.ExpiryAt)], Alanlar(sonuc));
        Assert.Contains("UTC", Ileti(sonuc, nameof(DonationItem.ExpiryAt)));
        Assert.Equal(tur, kalem.ExpiryAt!.Value.Kind);
        Assert.Equal(gecmis.Ticks, kalem.ExpiryAt.Value.Ticks);
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void SonTeslim_UtcOlmayanGelecekTarih_YineHataVerir(DateTimeKind tur)
    {
        DonationItem kalem = Gecerli();
        kalem.DeliveryDeadline = DateTime.SpecifyKind(T0.AddDays(2), tur);

        ValidationResult sonuc = Dogrula(kalem);

        Assert.Equal([nameof(DonationItem.DeliveryDeadline)], Alanlar(sonuc));
        Assert.Contains("UTC", Ileti(sonuc, nameof(DonationItem.DeliveryDeadline)));
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void NowUtc_UtcDegilseArgumentException_ParametreAdiyla(DateTimeKind tur)
    {
        DateTime utcOlmayan = DateTime.SpecifyKind(T0, tur);
        DonationItem kalem = Gecerli();

        var statik = Assert.Throws<ArgumentException>(() => FoodProduct.ValidateItem(kalem, utcOlmayan));
        var ornek = Assert.Throws<ArgumentException>(() => FoodProduct.For(FoodCategory.BakeryGoods).Validate(kalem, utcOlmayan));

        Assert.Equal("nowUtc", statik.ParamName);
        Assert.Equal("nowUtc", ornek.ParamName);
    }

    // --- Çağıran kodun hataları ---

    [Fact]
    public void NullKalem_ArgumentNullExceptionFirlatir()
    {
        Assert.Throws<ArgumentNullException>(() => FoodProduct.ValidateItem(null!, T0));
        Assert.Throws<ArgumentNullException>(() => FoodProduct.For(FoodCategory.BakeryGoods).Validate(null!, T0));
    }

    [Fact]
    public void KalemKategorisiUrunleUyumsuzsa_ArgumentExceptionFirlatir()
    {
        DonationItem sutKalemi = Gecerli(FoodCategory.DairyProducts);
        DonationItem unluKalemi = Gecerli(FoodCategory.BakeryGoods);

        var hata1 = Assert.Throws<ArgumentException>(() => new StandardFoodProduct(FoodCategory.BakeryGoods).Validate(sutKalemi, T0));
        var hata2 = Assert.Throws<ArgumentException>(() => new ControlledStorageFoodProduct(FoodCategory.DairyProducts).Validate(unluKalemi, T0));

        Assert.Equal("item", hata1.ParamName);
        Assert.Equal("item", hata2.ParamName);
    }

    [Fact]
    public void KategoriBirebirEslesmelidir_AyniGruptanFarkliKategoriDeReddedilir()
    {
        // Kontrol tip grubuna değil, kategorinin kendisine göre yapılır.
        DonationItem kalem = Gecerli(FoodCategory.FruitVegetable);

        Assert.Throws<ArgumentException>(() => new StandardFoodProduct(FoodCategory.BakeryGoods).Validate(kalem, T0));
        Assert.True(new StandardFoodProduct(FoodCategory.FruitVegetable).Validate(kalem, T0).IsValid);
    }

    // --- Saf işlev: kalem değişmez ---

    [Fact]
    public void Dogrulama_KalemiDegistirmez()
    {
        DonationItem kalem = new()
        {
            Id = 3,
            DonationId = 8,
            Category = FoodCategory.DairyProducts,
            ProductName = "  ",
            TotalQuantity = -2.5m,
            Unit = Unit.Adet,
            ExpiryAt = DateTime.SpecifyKind(T0.AddDays(-4), DateTimeKind.Local),
            DeliveryDeadline = T0.AddDays(-1),
            StorageCondition = StorageCondition.Ambient,
            IsShelfStable = false,
            PackagingInfo = "Üretim: 01.12.2026"
        };

        object Goruntu() => (kalem.Id, kalem.DonationId, kalem.Category, kalem.ProductName, kalem.TotalQuantity, kalem.Unit,
            kalem.ExpiryAt, kalem.ExpiryAt!.Value.Kind, kalem.DeliveryDeadline, kalem.DeliveryDeadline!.Value.Kind,
            kalem.StorageCondition, kalem.IsShelfStable, kalem.PackagingInfo);

        object once = Goruntu();
        ValidationResult sonuc = Dogrula(kalem);
        object sonra = Goruntu();

        Assert.False(sonuc.IsValid);
        Assert.Equal(once, sonra);
    }
}
