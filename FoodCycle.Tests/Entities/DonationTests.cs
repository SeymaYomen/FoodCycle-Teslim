using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;

namespace FoodCycle.Tests.Entities;

public class DonationTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static Donation YeniBagis() => new(7, T0);

    private static Donation KayitliBagis(int id = 17) => new(7, T0) { Id = id };

    // --- Oluşturma ---

    [Fact]
    public void GecerliBagis_KaydedilmemisVeKalemsizOlusur()
    {
        var bagis = YeniBagis();

        Assert.Equal(0, bagis.Id);
        Assert.Equal(7, bagis.DonorId);
        Assert.Equal(T0, bagis.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, bagis.CreatedAt.Kind);
        Assert.Empty(bagis.Items);
    }

    [Fact]
    public void KayitliKimlik_InitIleAtanabilir()
    {
        Assert.Equal(17, KayitliBagis().Id);
    }

    [Fact]
    public void NegatifId_Reddedilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Donation(7, T0) { Id = -1 });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SifirVeyaNegatifDonorId_Reddedilir(int donorId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Donation(donorId, T0));
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void UtcOlmayanCreatedAt_Reddedilir(DateTimeKind kind)
    {
        var zaman = DateTime.SpecifyKind(T0, kind);

        Assert.Throws<ArgumentException>(() => new Donation(7, zaman));
    }

    // --- Kimlik eşleşmesi ---

    [Fact]
    public void YeniBagis_YalnizcaBaglanmamisKalemiKabulEder()
    {
        var bagis = YeniBagis();
        var baglanmamis = new DonationItem();

        bagis.AddItem(baglanmamis);

        Assert.Same(baglanmamis, Assert.Single(bagis.Items));
    }

    [Fact]
    public void YeniBagis_KayitliBagisaAitKalemi_Reddeder()
    {
        var bagis = YeniBagis();

        Assert.Throws<ArgumentException>(() => bagis.AddItem(new DonationItem { DonationId = 17 }));
        Assert.Empty(bagis.Items);
    }

    [Fact]
    public void KayitliBagis_YalnizcaAyniDonationIdliKalemiKabulEder()
    {
        var bagis = KayitliBagis(17);
        var kalem = new DonationItem { Id = 3, DonationId = 17 };

        bagis.AddItem(kalem);

        Assert.Same(kalem, Assert.Single(bagis.Items));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(18)]
    public void KayitliBagis_BaglanmamisVeyaBaskaBagisaAitKalemi_Reddeder(int donationId)
    {
        var bagis = KayitliBagis(17);

        Assert.Throws<ArgumentException>(() => bagis.AddItem(new DonationItem { DonationId = donationId }));
        Assert.Empty(bagis.Items);
    }

    // --- Ekleme ---

    [Fact]
    public void Ekleme_SirayiKorur()
    {
        var bagis = YeniBagis();
        var a = new DonationItem { ProductName = "A" };
        var b = new DonationItem { ProductName = "B" };
        var c = new DonationItem { ProductName = "C" };

        bagis.AddItem(a);
        bagis.AddItem(b);
        bagis.AddItem(c);

        Assert.Equal([a, b, c], bagis.Items);
    }

    [Fact]
    public void NullKalem_ReddedilirVeKoleksiyonDegismez()
    {
        var bagis = YeniBagis();
        bagis.AddItem(new DonationItem());

        Assert.Throws<ArgumentNullException>(() => bagis.AddItem(null!));
        Assert.Single(bagis.Items);
    }

    [Fact]
    public void AyniReferansIkinciKez_ReddedilirVeKoleksiyonDegismez()
    {
        var bagis = YeniBagis();
        var kalem = new DonationItem();
        bagis.AddItem(kalem);

        Assert.Throws<ArgumentException>(() => bagis.AddItem(kalem));
        Assert.Single(bagis.Items);
    }

    [Fact]
    public void AlanlariAyniAmaNesneleriFarkliKalemler_IkisiDeKabulEdilir()
    {
        var bagis = YeniBagis();
        var ilk = new DonationItem { Category = FoodCategory.BakeryGoods, ProductName = "Ekmek", TotalQuantity = 10 };
        var ikinci = new DonationItem { Category = FoodCategory.BakeryGoods, ProductName = "Ekmek", TotalQuantity = 10 };

        bagis.AddItem(ilk);
        bagis.AddItem(ikinci);

        Assert.Equal(2, bagis.Items.Count);
        Assert.Same(ilk, bagis.Items[0]);
        Assert.Same(ikinci, bagis.Items[1]);
    }

    [Fact]
    public void GecersizTaslakKalem_EklenebilirVeDogrulanmaz()
    {
        var bagis = YeniBagis();
        var gecersiz = new DonationItem { ProductName = "  ", TotalQuantity = -5, ExpiryAt = T0.AddDays(-1) };

        bagis.AddItem(gecersiz);

        Assert.Same(gecersiz, Assert.Single(bagis.Items));
        Assert.False(FoodProduct.ValidateItem(gecersiz, T0).IsValid);
    }

    // --- Çıkarma ---

    [Fact]
    public void Cikarma_MevcutKalemiCikarirDigerlerininSirasiniKorur()
    {
        var bagis = YeniBagis();
        var a = new DonationItem();
        var b = new DonationItem();
        var c = new DonationItem();
        bagis.AddItem(a);
        bagis.AddItem(b);
        bagis.AddItem(c);

        Assert.True(bagis.RemoveItem(b));

        Assert.Equal([a, c], bagis.Items);
    }

    [Fact]
    public void Cikarma_OlmayanKalemIcinFalseDonerVeKoleksiyonDegismez()
    {
        var bagis = YeniBagis();
        bagis.AddItem(new DonationItem());

        Assert.False(bagis.RemoveItem(new DonationItem()));
        Assert.Single(bagis.Items);
    }

    [Fact]
    public void Cikarma_NullIcinIstisnaUretirVeKoleksiyonDegismez()
    {
        var bagis = YeniBagis();
        bagis.AddItem(new DonationItem());

        Assert.Throws<ArgumentNullException>(() => bagis.RemoveItem(null!));
        Assert.Single(bagis.Items);
    }

    [Fact]
    public void TumKalemlerCikarilinca_TaslakBagisKalemsizKalir()
    {
        var bagis = YeniBagis();
        var kalem = new DonationItem();
        bagis.AddItem(kalem);

        Assert.True(bagis.RemoveItem(kalem));

        Assert.Empty(bagis.Items);
    }

    // --- Kapsülleme ve taslak davranışı ---

    [Fact]
    public void Items_DisaridanDegistirilemez()
    {
        var bagis = YeniBagis();
        bagis.AddItem(new DonationItem());

        Assert.IsNotType<List<DonationItem>>(bagis.Items);
        var koleksiyon = Assert.IsAssignableFrom<ICollection<DonationItem>>(bagis.Items);
        Assert.True(koleksiyon.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => koleksiyon.Add(new DonationItem()));
        Assert.Throws<NotSupportedException>(() => koleksiyon.Clear());
        Assert.Single(bagis.Items);
    }

    [Fact]
    public void Items_CanliGorunumdur()
    {
        var bagis = YeniBagis();
        var gorunum = bagis.Items;

        bagis.AddItem(new DonationItem());

        Assert.Single(gorunum);
        Assert.Same(gorunum, bagis.Items);
    }

    [Fact]
    public void Kalemlerin_TaslakAlanlariBagistenSonraGuncellenebilir()
    {
        var bagis = YeniBagis();
        var kalem = new DonationItem();
        bagis.AddItem(kalem);

        kalem.ProductName = "Ekmek";
        kalem.TotalQuantity = 30;
        kalem.Category = FoodCategory.BakeryGoods;

        var saklanan = Assert.Single(bagis.Items);
        Assert.Equal("Ekmek", saklanan.ProductName);
        Assert.Equal(30m, saklanan.TotalQuantity);
        Assert.Equal(FoodCategory.BakeryGoods, saklanan.Category);
    }
}
