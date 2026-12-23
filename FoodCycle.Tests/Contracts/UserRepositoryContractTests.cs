using System.Globalization;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Contracts;

/// <summary><see cref="IUserRepository"/> sözleşmesi (DD-41, DD-49): okuma, aktiflik güncellemesi ve yetkili yönetici işlemi için <c>Add</c>.</summary>
public abstract class UserRepositoryContractTests : IDisposable
{
    private readonly IRepositoryContractFixture _fixture;

    protected UserRepositoryContractTests(Func<IRepositoryContractFixture> fixtureOlustur)
    {
        _fixture = fixtureOlustur();
    }

    public void Dispose() => _fixture.Dispose();

    private IUnitOfWork Okuma() => _fixture.Factory.Begin(UnitOfWorkMode.Read);

    private IUnitOfWork Yazma() => _fixture.Factory.Begin(UnitOfWorkMode.Write);

    [Theory]
    [InlineData(UserRole.Donor)]
    [InlineData(UserRole.Recipient)]
    [InlineData(UserRole.Volunteer)]
    [InlineData(UserRole.Admin)]
    public void GetById_RolunSomutTipiniVeBilgileriniKorur(UserRole rol)
    {
        var seed = TestData.NewUser(rol, 7, true);
        _fixture.SeedUsers(seed);

        using var uow = Okuma();
        var okunan = uow.Users.GetById(7);

        Assert.NotNull(okunan);
        Assert.Equal(seed.GetType(), okunan.GetType());
        EntityAssert.Equivalent(seed, okunan);
    }

    [Fact]
    public void GetById_Yoksa_Null()
    {
        using var uow = Okuma();

        Assert.Null(uow.Users.GetById(99));
    }

    [Fact]
    public void GetByEmail_BuluncaKullaniciyiDondurur()
    {
        _fixture.SeedUsers(TestData.NewDonor(1), TestData.NewRecipient(2));

        using var uow = Okuma();

        Assert.Equal(2, uow.Users.GetByEmail("alici2@example.com")!.Id);
    }

    [Fact]
    public void GetByEmail_BuyukKucukHarfDuyarsizdir()
    {
        _fixture.SeedUsers(TestData.NewRecipient(2));

        using var uow = Okuma();

        Assert.Equal(2, uow.Users.GetByEmail("ALICI2@Example.COM")!.Id);
    }

    [Theory]
    [InlineData("alici2@example.com")]
    [InlineData("ALICI2@EXAMPLE.COM")]
    [InlineData("Alici2@Example.Com")]
    public void GetByEmail_HerHarfYaziminda_TrTRKulturundeDe_AyniKullaniciyiSaklananYazimlaDondurur(string aranan)
    {
        // P-14: kültüre duyarlı karşılaştırma tr-TR altında "I" ile "i" harflerini eşlemez.
        _fixture.SeedUsers(TestData.NewRecipient(2));
        var onceki = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            using var uow = Okuma();

            var bulunan = uow.Users.GetByEmail(aranan);

            Assert.NotNull(bulunan);
            Assert.Equal(2, bulunan.Id);
            Assert.Equal("alici2@example.com", bulunan.Email);
        }
        finally
        {
            CultureInfo.CurrentCulture = onceki;
        }
    }

    [Fact]
    public void GetByEmail_Yoksa_Null_VeNullArgumanReddedilir()
    {
        using var uow = Okuma();

        Assert.Null(uow.Users.GetByEmail("yok@example.com"));
        Assert.Throws<ArgumentNullException>(() => uow.Users.GetByEmail(null!));
    }

    [Fact]
    public void GetAll_KimligeGoreArtanSiradadir()
    {
        _fixture.SeedUsers(TestData.NewAdmin(4), TestData.NewDonor(1), TestData.NewVolunteer(3), TestData.NewRecipient(2));

        using var uow = Okuma();

        Assert.Equal([1, 2, 3, 4], uow.Users.GetAll().Select(k => k.Id).ToArray());
    }

    [Fact]
    public void Update_AktiflikDurumunuKalicilastirir()
    {
        _fixture.SeedUsers(TestData.NewVolunteer(3));

        using (var yazma = Yazma())
        {
            var kullanici = yazma.Users.GetById(3)!;
            kullanici.Deactivate();
            yazma.Users.Update(kullanici);
            yazma.Commit();
        }

        using var okuma = Okuma();
        Assert.False(okuma.Users.GetById(3)!.IsActive);
    }

    [Fact]
    public void Update_CommitEdilmezse_GeriAlinir()
    {
        _fixture.SeedUsers(TestData.NewVolunteer(3));

        using (var yazma = Yazma())
        {
            var kullanici = yazma.Users.GetById(3)!;
            kullanici.Deactivate();
            yazma.Users.Update(kullanici);
        }

        using var okuma = Okuma();
        Assert.True(okuma.Users.GetById(3)!.IsActive);
    }

    [Fact]
    public void Update_OlmayanKullanici_InvalidOperationException()
    {
        using var yazma = Yazma();

        Assert.Throws<InvalidOperationException>(() => yazma.Users.Update(TestData.NewVolunteer(99)));
    }

    [Fact]
    public void Okumalar_BagimsizNesneUretir()
    {
        _fixture.SeedUsers(TestData.NewVolunteer(3));

        using var uow = Okuma();
        var birinci = uow.Users.GetById(3)!;
        var ikinci = uow.Users.GetById(3)!;

        Assert.NotSame(birinci, ikinci);
        birinci.Deactivate();
        Assert.True(ikinci.IsActive);
        Assert.True(uow.Users.GetById(3)!.IsActive);
    }

    [Theory]
    [InlineData(UserRole.Donor)]
    [InlineData(UserRole.Recipient)]
    [InlineData(UserRole.Volunteer)]
    [InlineData(UserRole.Admin)]
    public void Add_KimlikAtar_YeniOrnekDondurur_GirdiyiDegistirmez_VeKalicilastirir(UserRole rol)
    {
        _fixture.SeedUsers(TestData.NewAdmin(4));
        var girdi = TestData.NewUser(rol, 0, true);

        User eklenen;
        using (var yazma = Yazma())
        {
            eklenen = yazma.Users.Add(girdi);
            yazma.Commit();
        }

        Assert.Equal(5, eklenen.Id);
        Assert.Equal(0, girdi.Id);
        Assert.NotSame(girdi, eklenen);
        Assert.Equal(girdi.GetType(), eklenen.GetType());

        using var okuma = Okuma();
        var okunan = okuma.Users.GetById(5);
        Assert.NotNull(okunan);
        EntityAssert.Equivalent(eklenen, okunan);
        Assert.Equal(girdi.Email, okunan.Email);
        Assert.Equal(girdi.PasswordHash, okunan.PasswordHash);
        Assert.Equal(girdi.Role, okunan.Role);
    }

    [Fact]
    public void Add_BosDepoda_IlkKimlikBirdir_ArdisikEklemelerArtar()
    {
        using var yazma = Yazma();

        var birinci = yazma.Users.Add(TestData.NewVolunteer(0));
        var ikinci = yazma.Users.Add(new Volunteer(0, "İkinci", "ikinci@example.com", "hash"));

        Assert.Equal(1, birinci.Id);
        Assert.Equal(2, ikinci.Id);
    }

    [Fact]
    public void Add_KimlikSifirDegilse_ArgumentException_HicbirSeyYazilmaz()
    {
        using (var yazma = Yazma())
        {
            Assert.Throws<ArgumentException>(() => yazma.Users.Add(TestData.NewVolunteer(3)));
            yazma.Commit();
        }

        using var okuma = Okuma();
        Assert.Empty(okuma.Users.GetAll());
    }

    [Theory]
    [InlineData("donor1@example.com")]
    [InlineData("DONOR1@EXAMPLE.COM")]
    [InlineData("Donor1@Example.Com")]
    public void Add_AyniEposta_HarfYazimindanBagimsiz_Reddedilir(string eposta)
    {
        _fixture.SeedUsers(TestData.NewDonor(1));

        using (var yazma = Yazma())
        {
            Assert.Throws<InvalidOperationException>(() => yazma.Users.Add(new Volunteer(0, "Kopya", eposta, "hash")));
            yazma.Commit();
        }

        using var okuma = Okuma();
        Assert.Equal([1], okuma.Users.GetAll().Select(k => k.Id));
    }

    [Fact]
    public void Add_OkumaIsBiriminde_InvalidOperationException()
    {
        using var okuma = Okuma();

        Assert.Throws<InvalidOperationException>(() => okuma.Users.Add(TestData.NewVolunteer(0)));
    }

    [Fact]
    public void Add_CommitEdilmezse_GeriAlinir()
    {
        using (var yazma = Yazma())
        {
            yazma.Users.Add(TestData.NewVolunteer(0));
        }

        using var okuma = Okuma();
        Assert.Empty(okuma.Users.GetAll());
    }
}
