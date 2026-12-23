using System.Reflection;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Tests.Entities;

public class NeedRequestTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static NeedRequest Bos() => new(5, T0);

    private static NeedRequest Gecerli() => new(5, T0)
    {
        Category = FoodCategory.BakeryGoods,
        ProductName = "Ekmek",
        RequestedQuantity = 20,
        Unit = Unit.Adet,
        Priority = Priority.High,
        RequiredBy = T0.AddDays(2),
        AcceptedStorageCondition = StorageCondition.Ambient
    };

    private static string[] Alanlar(ValidationResult sonuc) => sonuc.Errors.Select(e => e.Field).ToArray();

    // --- Oluşturma ---

    [Fact]
    public void GecerliOlusturma_VarsayilanlariAtar()
    {
        var talep = Bos();

        Assert.Equal(0, talep.Id);
        Assert.Equal(5, talep.RecipientId);
        Assert.Equal(T0, talep.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, talep.CreatedAt.Kind);
        Assert.Equal(NeedRequestStatus.Open, talep.Status);
    }

    [Fact]
    public void EksikAlanliTaslak_OlusturulabilirVeAlanlariBostur()
    {
        var talep = Bos();

        Assert.Null(talep.Category);
        Assert.Null(talep.ProductName);
        Assert.Equal(0m, talep.RequestedQuantity);
        Assert.Null(talep.Unit);
        Assert.Null(talep.Priority);
        Assert.Null(talep.RequiredBy);
        Assert.Null(talep.AcceptedStorageCondition);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SifirVeyaNegatifRecipientId_Reddedilir(int recipientId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NeedRequest(recipientId, T0));
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void UtcOlmayanCreatedAt_Reddedilir(DateTimeKind kind)
    {
        Assert.Throws<ArgumentException>(() => new NeedRequest(5, DateTime.SpecifyKind(T0, kind)));
    }

    [Fact]
    public void Id_NegatifReddedilirSifirVePozitifKabulEdilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NeedRequest(5, T0) { Id = -1 });
        Assert.Equal(0, new NeedRequest(5, T0) { Id = 0 }.Id);
        Assert.Equal(12, new NeedRequest(5, T0) { Id = 12 }.Id);
    }

    // --- Taslak alanları ve enum bütünlüğü ---

    [Fact]
    public void TaslakAlanlari_GuncellenebilirVeNulaDonebilir()
    {
        var talep = Gecerli();

        talep.Category = FoodCategory.DairyProducts;
        talep.ProductName = "Süt";
        talep.RequestedQuantity = 7.5m;
        talep.Unit = Unit.Kg;
        talep.Priority = Priority.Low;
        talep.RequiredBy = T0.AddDays(5);
        talep.AcceptedStorageCondition = StorageCondition.Chilled;

        Assert.Equal(FoodCategory.DairyProducts, talep.Category);
        Assert.Equal("Süt", talep.ProductName);
        Assert.Equal(7.5m, talep.RequestedQuantity);
        Assert.Equal(Unit.Kg, talep.Unit);
        Assert.Equal(Priority.Low, talep.Priority);
        Assert.Equal(T0.AddDays(5), talep.RequiredBy);
        Assert.Equal(StorageCondition.Chilled, talep.AcceptedStorageCondition);

        talep.Category = null;
        talep.Unit = null;
        talep.Priority = null;
        talep.AcceptedStorageCondition = null;

        Assert.Null(talep.Category);
        Assert.Null(talep.Unit);
        Assert.Null(talep.Priority);
        Assert.Null(talep.AcceptedStorageCondition);
    }

    [Fact]
    public void TanimsizEnumDegeri_Reddedilir()
    {
        var talep = Bos();

        Assert.Throws<ArgumentOutOfRangeException>(() => talep.Category = (FoodCategory)999);
        Assert.Throws<ArgumentOutOfRangeException>(() => talep.Unit = (Unit)999);
        Assert.Throws<ArgumentOutOfRangeException>(() => talep.Priority = (Priority)999);
        Assert.Throws<ArgumentOutOfRangeException>(() => talep.AcceptedStorageCondition = (StorageCondition)999);
        Assert.Null(talep.Category);
        Assert.Null(talep.Priority);
    }

    // --- Doğrulama: genel ---

    [Fact]
    public void TamGecerliTalep_GecerliSonucDoner()
    {
        Assert.True(Gecerli().Validate().IsValid);
    }

    [Fact]
    public void BosTaslak_TumZorunluHatalariSabitSiradaToplar()
    {
        var sonuc = Bos().Validate();

        Assert.False(sonuc.IsValid);
        Assert.Equal(
            ["Category", "ProductName", "RequestedQuantity", "Unit", "Priority", "RequiredBy", "AcceptedStorageCondition"],
            Alanlar(sonuc));
        Assert.All(sonuc.Errors, e => Assert.False(string.IsNullOrWhiteSpace(e.Message)));
    }

    [Fact]
    public void BirAlaninEksikligi_DigerAlanlarinDenetiminiDurdurmaz()
    {
        var talep = Gecerli();
        talep.Category = null;
        talep.RequestedQuantity = -3;
        talep.Priority = null;

        Assert.Equal(["Category", "RequestedQuantity", "Priority"], Alanlar(talep.Validate()));
    }

    [Fact]
    public void Validate_NesneyiDegistirmezVeAyniSonucuVerir()
    {
        var talep = Bos();
        talep.ProductName = "  Ekmek  ";
        talep.RequestedQuantity = 2.5m;
        talep.Unit = Unit.Adet;
        talep.RequiredBy = DateTime.SpecifyKind(T0, DateTimeKind.Local);

        var ilk = talep.Validate();
        var ikinci = talep.Validate();

        Assert.Equal(ilk.Errors, ikinci.Errors);
        Assert.Equal("  Ekmek  ", talep.ProductName);
        Assert.Equal(2.5m, talep.RequestedQuantity);
        Assert.Equal(Unit.Adet, talep.Unit);
        Assert.Equal(DateTimeKind.Local, talep.RequiredBy!.Value.Kind);
        Assert.Equal(NeedRequestStatus.Open, talep.Status);
    }

    // --- Doğrulama: alan bazlı ---

    [Fact]
    public void KategoriEksik_AlanHatasiVerir()
    {
        var talep = Gecerli();
        talep.Category = null;

        Assert.Equal(["Category"], Alanlar(talep.Validate()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UrunAdiBosVeyaBoslukSa_AlanHatasiVerir(string? ad)
    {
        var talep = Gecerli();
        talep.ProductName = ad;

        Assert.Equal(["ProductName"], Alanlar(talep.Validate()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-0.5)]
    public void SifirVeyaNegatifMiktar_TekHataVerir(double miktar)
    {
        var talep = Gecerli();
        talep.RequestedQuantity = (decimal)miktar;

        Assert.Equal(["RequestedQuantity"], Alanlar(talep.Validate()));
    }

    [Fact]
    public void BirimEksik_AlanHatasiVerir()
    {
        var talep = Gecerli();
        talep.Unit = null;

        Assert.Equal(["Unit"], Alanlar(talep.Validate()));
    }

    [Fact]
    public void OncelikEksik_AlanHatasiVerir()
    {
        var talep = Gecerli();
        talep.Priority = null;

        Assert.Equal(["Priority"], Alanlar(talep.Validate()));
    }

    [Fact]
    public void KabulEdilenSaklamaKosuluEksik_AlanHatasiVerir()
    {
        var talep = Gecerli();
        talep.AcceptedStorageCondition = null;

        Assert.Equal(["AcceptedStorageCondition"], Alanlar(talep.Validate()));
    }

    // --- Doğrulama: miktar–birim ---

    [Theory]
    [InlineData(Unit.Adet, 2.5, false)]
    [InlineData(Unit.Paket, 0.5, false)]
    [InlineData(Unit.Adet, 3, true)]
    [InlineData(Unit.Paket, 4, true)]
    [InlineData(Unit.Kg, 2.5, true)]
    [InlineData(Unit.Kg, 0.001, true)]
    public void MiktarBirimKurali_AdetVePaketTamSayiKgOndalikli(Unit birim, double miktar, bool gecerli)
    {
        var talep = Gecerli();
        talep.Unit = birim;
        talep.RequestedQuantity = (decimal)miktar;

        var sonuc = talep.Validate();

        Assert.Equal(gecerli, sonuc.IsValid);
        if (!gecerli)
        {
            Assert.Equal(["RequestedQuantity"], Alanlar(sonuc));
        }
    }

    [Fact]
    public void BirimSecilmemisken_KesirliMiktarYalnizcaBirimHatasiUretir()
    {
        var talep = Gecerli();
        talep.Unit = null;
        talep.RequestedQuantity = 2.5m;

        Assert.Equal(["Unit"], Alanlar(talep.Validate()));
    }

    // --- Doğrulama: zaman ---

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void UtcOlmayanRequiredBy_AlanHatasiVerirVeDonusturulmez(DateTimeKind kind)
    {
        var talep = Gecerli();
        talep.RequiredBy = DateTime.SpecifyKind(T0.AddDays(2), kind);

        Assert.Equal(["RequiredBy"], Alanlar(talep.Validate()));
        Assert.Equal(kind, talep.RequiredBy!.Value.Kind);
    }

    [Fact]
    public void RequiredBy_GecmisVeyaCreatedAtOncesiOlsaDaGecerlidir()
    {
        var talep = Gecerli();
        talep.RequiredBy = T0.AddYears(-1);

        Assert.True(talep.Validate().IsValid);
    }

    // --- Talep için kalem kuralları uygulanmaz ---

    [Theory]
    [InlineData(FoodCategory.DairyProducts, StorageCondition.Ambient)]
    [InlineData(FoodCategory.PreparedMeals, StorageCondition.Ambient)]
    public void KontrolluSaklamaKategorilerindeAmbientKabulEdilir_ShelfStableKuraliUygulanmaz(FoodCategory kategori, StorageCondition kosul)
    {
        var talep = Gecerli();
        talep.Category = kategori;
        talep.AcceptedStorageCondition = kosul;

        Assert.True(talep.Validate().IsValid);
        Assert.DoesNotContain(typeof(NeedRequest).GetProperties(), p => p.Name == "IsShelfStable");
    }

    // --- Status ---

    [Fact]
    public void Close_AcikTalebiKapatir()
    {
        var talep = Gecerli();

        talep.Close();

        Assert.Equal(NeedRequestStatus.Closed, talep.Status);
    }

    [Fact]
    public void Close_IkinciKezCagrilirsaReddedilirVeDurumKapaliKalir()
    {
        var talep = Gecerli();
        talep.Close();

        Assert.Throws<InvalidOperationException>(talep.Close);
        Assert.Equal(NeedRequestStatus.Closed, talep.Status);
    }

    [Fact]
    public void KapaliTalep_TaslakAlanlariVeDogrulamayiEtkilemez()
    {
        var talep = Gecerli();
        talep.Close();

        Assert.True(talep.Validate().IsValid);
        talep.ProductName = "Pasta";
        Assert.Equal("Pasta", talep.ProductName);
    }

    [Fact]
    public void Status_DisaridanAtanamazVeYenidenAcmaMetoduYoktur()
    {
        var status = typeof(NeedRequest).GetProperty(nameof(NeedRequest.Status))!;
        var disaridanAtanabilir = status.SetMethod is { IsPublic: true };
        var metotlar = typeof(NeedRequest).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(m => m.Name);

        Assert.False(disaridanAtanabilir);
        Assert.DoesNotContain(metotlar, ad => ad.Contains("Reopen", StringComparison.OrdinalIgnoreCase) || ad == "Open");
    }
}
