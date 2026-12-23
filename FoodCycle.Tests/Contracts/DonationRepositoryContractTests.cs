using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Donations;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Contracts;

/// <summary>
/// <see cref="IDonationRepository"/> sözleşmesi (DD-41): <c>Add</c> kalıcı kimlikli yeni örnek döndürür ve bağışın ile
/// kalemlerin kimlik ilişkisini korur; <c>Update</c> ve <c>Delete</c> yoktur (DD-42, P-3).
/// </summary>
public abstract class DonationRepositoryContractTests : IDisposable
{
    private readonly IRepositoryContractFixture _fixture;

    protected DonationRepositoryContractTests(Func<IRepositoryContractFixture> fixtureOlustur)
    {
        _fixture = fixtureOlustur();
        _fixture.SeedReferenceData(ReferenceData.Users);
    }

    public void Dispose() => _fixture.Dispose();

    private IUnitOfWork Okuma() => _fixture.Factory.Begin(UnitOfWorkMode.Read);

    private IUnitOfWork Yazma() => _fixture.Factory.Begin(UnitOfWorkMode.Write);

    private Donation Kaydet(int donorId, int kalemSayisi)
    {
        using var uow = Yazma();
        var eklenen = uow.Donations.Add(TestData.NewDonation(donorId, kalemSayisi));
        uow.Commit();
        return eklenen;
    }

    [Fact]
    public void Add_KalıcıKimlikliYeniOrnekDondurur_OrijinaliDegistirmez()
    {
        var orijinal = TestData.NewDonation(1, 2);

        using var uow = Yazma();
        var eklenen = uow.Donations.Add(orijinal);

        Assert.NotSame(orijinal, eklenen);
        Assert.True(eklenen.Id > 0);
        Assert.Equal(0, orijinal.Id);
        Assert.All(orijinal.Items, kalem => Assert.Equal(0, kalem.Id));
        Assert.All(orijinal.Items, kalem => Assert.Equal(0, kalem.DonationId));
    }

    [Fact]
    public void Add_KalemKimlikleriVeDonationIdAtanir_SiraKorunur()
    {
        using var uow = Yazma();
        var orijinal = TestData.NewDonation(1, 3);
        for (var i = 0; i < orijinal.Items.Count; i++)
        {
            orijinal.Items[i].ProductName = $"Ürün {i}";
        }

        var eklenen = uow.Donations.Add(orijinal);

        Assert.Equal(3, eklenen.Items.Count);
        Assert.All(eklenen.Items, kalem => Assert.True(kalem.Id > 0));
        Assert.All(eklenen.Items, kalem => Assert.Equal(eklenen.Id, kalem.DonationId));
        Assert.Equal(["Ürün 0", "Ürün 1", "Ürün 2"], eklenen.Items.Select(k => k.ProductName!).ToArray());
        Assert.Equal(eklenen.Items.Count, eklenen.Items.Select(k => k.Id).Distinct().Count());
    }

    [Fact]
    public void Add_KimliklerBagislarVeKalemlerArasindaBenzersizdir()
    {
        using var uow = Yazma();

        var birinci = uow.Donations.Add(TestData.NewDonation(1, 2));
        var ikinci = uow.Donations.Add(TestData.NewDonation(1, 2));

        Assert.NotEqual(birinci.Id, ikinci.Id);
        var kalemKimlikleri = birinci.Items.Concat(ikinci.Items).Select(k => k.Id).ToArray();
        Assert.Equal(kalemKimlikleri.Length, kalemKimlikleri.Distinct().Count());
    }

    [Fact]
    public void Add_KaydedilmisBagisVeKaydedilmisKalem_Reddedilir()
    {
        using var uow = Yazma();

        Assert.Throws<ArgumentException>(() => uow.Donations.Add(TestData.SavedDonation(5, 1, 1)));

        var kalemKimlikliBagis = new Donation(1, TestData.T0);
        kalemKimlikliBagis.AddItem(TestData.NewItem(id: 7, donationId: 0));
        Assert.Throws<ArgumentException>(() => uow.Donations.Add(kalemKimlikliBagis));
    }

    [Fact]
    public void Add_NullArgumanReddedilir()
    {
        using var uow = Yazma();

        Assert.Throws<ArgumentNullException>(() => uow.Donations.Add(null!));
    }

    [Fact]
    public void GetById_EkleneniKayipsizDondurur()
    {
        var eklenen = Kaydet(1, 2);

        using var uow = Okuma();
        var okunan = uow.Donations.GetById(eklenen.Id);

        Assert.NotNull(okunan);
        EntityAssert.Equivalent(eklenen, okunan);
    }

    [Fact]
    public void GetById_Yoksa_Null()
    {
        using var uow = Okuma();

        Assert.Null(uow.Donations.GetById(99));
    }

    [Fact]
    public void GetByItemId_KalemiIcerenBagisiDondurur_YoksaNull()
    {
        var eklenen = Kaydet(1, 2);
        Kaydet(1, 1);

        using var uow = Okuma();

        Assert.Equal(eklenen.Id, uow.Donations.GetByItemId(eklenen.Items[1].Id)!.Id);
        Assert.Null(uow.Donations.GetByItemId(9999));
    }

    [Fact]
    public void GetByDonor_YalnizcaSahibininBagislariniKimligeGoreArtanDondurur()
    {
        var a1 = Kaydet(1, 1);
        Kaydet(2, 1);
        var a2 = Kaydet(1, 2);

        using var uow = Okuma();

        Assert.Equal([a1.Id, a2.Id], uow.Donations.GetByDonor(1).Select(b => b.Id).ToArray());
        Assert.Empty(uow.Donations.GetByDonor(99));
    }

    [Fact]
    public void GetAll_KimligeGoreArtanSiradadir()
    {
        var ilk = Kaydet(1, 1);
        var ikinci = Kaydet(2, 0);
        var ucuncu = Kaydet(3, 2);

        using var uow = Okuma();

        Assert.Equal([ilk.Id, ikinci.Id, ucuncu.Id], uow.Donations.GetAll().Select(b => b.Id).ToArray());
    }

    [Fact]
    public void Okumalar_BagimsizNesneUretir()
    {
        var eklenen = Kaydet(1, 1);

        using var uow = Okuma();
        var birinci = uow.Donations.GetById(eklenen.Id)!;
        var ikinci = uow.Donations.GetById(eklenen.Id)!;

        Assert.NotSame(birinci, ikinci);
        birinci.Items[0].ProductName = "Değiştirildi";

        Assert.Equal("Ekmek", ikinci.Items[0].ProductName);
        Assert.Equal("Ekmek", uow.Donations.GetById(eklenen.Id)!.Items[0].ProductName);
    }

    [Fact]
    public void CommitEdilmeyenBagis_Gorunmez()
    {
        using (var yazma = Yazma())
        {
            yazma.Donations.Add(TestData.NewDonation(1, 1));
        }

        using var okuma = Okuma();
        Assert.Empty(okuma.Donations.GetAll());
    }
}
