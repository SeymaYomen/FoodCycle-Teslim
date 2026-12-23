using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Contracts;

/// <summary>
/// <see cref="IUnitOfWork"/> yaşam döngüsü, mod, geri alma, görünürlük ve yazma kilidi sözleşmesi (DD-41). Aynı testler
/// Faz 4'te SQLite uygulamasına karşı çalışacaktır. Sahte depoya karşı geçmesi, gerçek SQLite transaction ve eşzamanlılık
/// güvenliğinin kanıtı değildir.
/// </summary>
public abstract class UnitOfWorkContractTests : IDisposable
{
    private readonly IRepositoryContractFixture _fixture;

    protected UnitOfWorkContractTests(Func<IRepositoryContractFixture> fixtureOlustur)
    {
        _fixture = fixtureOlustur();
        _fixture.SeedReferenceData(ReferenceData.Users | ReferenceData.DonationItems | ReferenceData.NeedRequests);
    }

    private IUnitOfWorkFactory Factory => _fixture.Factory;

    public void Dispose() => _fixture.Dispose();

    private static Allocation YeniTahsis() => new(3, 5, 20m, TestData.T0, TestData.T0.AddHours(24));

    // --- Mod ---

    [Theory]
    [InlineData(UnitOfWorkMode.Read)]
    [InlineData(UnitOfWorkMode.Write)]
    public void Begin_AcilanModuTasir(UnitOfWorkMode mod)
    {
        using var uow = Factory.Begin(mod);

        Assert.Equal(mod, uow.Mode);
    }

    [Fact]
    public void OkumaModu_Commit_InvalidOperationException()
    {
        using var uow = Factory.Begin(UnitOfWorkMode.Read);

        Assert.Throws<InvalidOperationException>(uow.Commit);
    }

    [Fact]
    public void OkumaModu_YazmaIslemleri_InvalidOperationException()
    {
        _fixture.SeedUsers(TestData.NewVolunteer(3));
        using var uow = Factory.Begin(UnitOfWorkMode.Read);
        var kullanici = uow.Users.GetById(3)!;

        Assert.Throws<InvalidOperationException>(() => uow.Users.Update(kullanici));
        Assert.Throws<InvalidOperationException>(() => uow.Donations.Add(TestData.NewDonation(1, 1)));
        Assert.Throws<InvalidOperationException>(() => uow.NeedRequests.Add(TestData.NewNeed()));
        Assert.Throws<InvalidOperationException>(() => uow.Allocations.Add(YeniTahsis()));
        Assert.Throws<InvalidOperationException>(() => uow.Allocations.TryUpdate(YeniTahsis(), AllocationStatus.Proposed));
        Assert.Throws<InvalidOperationException>(() => uow.Deliveries.Add(new Delivery(1)));
        Assert.Throws<InvalidOperationException>(() => uow.AuditEvents.Add(TestData.NewAuditEvent()));
    }

    // --- Yaşam döngüsü ---

    [Fact]
    public void IkinciCommit_InvalidOperationException()
    {
        using var uow = Factory.Begin(UnitOfWorkMode.Write);
        uow.Commit();

        Assert.Throws<InvalidOperationException>(uow.Commit);
    }

    [Fact]
    public void Commit_Sonrasi_DepoKullanimi_Hata()
    {
        using var uow = Factory.Begin(UnitOfWorkMode.Write);
        uow.Commit();

        Assert.ThrowsAny<InvalidOperationException>(() => uow.Allocations.GetAll());
        Assert.ThrowsAny<InvalidOperationException>(() => uow.Allocations.Add(YeniTahsis()));
    }

    [Fact]
    public void Dispose_Sonrasi_DepoKullanimiVeCommit_Hata()
    {
        var uow = Factory.Begin(UnitOfWorkMode.Write);
        uow.Dispose();

        Assert.ThrowsAny<InvalidOperationException>(() => uow.Allocations.GetAll());
        Assert.ThrowsAny<InvalidOperationException>(uow.Commit);
    }

    [Fact]
    public void Dispose_BirdenCokCagrilabilir()
    {
        var uow = Factory.Begin(UnitOfWorkMode.Write);

        uow.Dispose();
        uow.Dispose();

        using var sonraki = Factory.Begin(UnitOfWorkMode.Write);
        Assert.Equal(UnitOfWorkMode.Write, sonraki.Mode);
    }

    // --- Geri alma ve kalıcılaştırma ---

    [Fact]
    public void CommitEdilmeyenYazimlar_DisposeIleGeriAlinir()
    {
        using (var yazma = Factory.Begin(UnitOfWorkMode.Write))
        {
            yazma.Allocations.Add(YeniTahsis());
        }

        using var okuma = Factory.Begin(UnitOfWorkMode.Read);
        Assert.Empty(okuma.Allocations.GetAll());
    }

    [Fact]
    public void Commit_Yazimlari_SonrakiIsBirliklerineGorunurKilar()
    {
        using (var yazma = Factory.Begin(UnitOfWorkMode.Write))
        {
            yazma.Allocations.Add(YeniTahsis());
            yazma.Commit();
        }

        using var okuma = Factory.Begin(UnitOfWorkMode.Read);
        Assert.Single(okuma.Allocations.GetAll());
    }

    [Fact]
    public void AyniIsBirligi_KendiYazimlariniOkuyabilir()
    {
        using var uow = Factory.Begin(UnitOfWorkMode.Write);

        var eklenen = uow.Allocations.Add(YeniTahsis());

        Assert.Equal(eklenen.Id, Assert.Single(uow.Allocations.GetAll()).Id);
    }

    [Fact]
    public void CommitEdilmemisDegisiklik_EsZamanliOkumaIsBirligineGorunmez()
    {
        using var yazma = Factory.Begin(UnitOfWorkMode.Write);
        yazma.Allocations.Add(YeniTahsis());

        using (var okuma = Factory.Begin(UnitOfWorkMode.Read))
        {
            Assert.Empty(okuma.Allocations.GetAll());
        }

        yazma.Commit();

        using var sonraki = Factory.Begin(UnitOfWorkMode.Read);
        Assert.Single(sonraki.Allocations.GetAll());
    }

    [Fact]
    public void CokluDepo_TekCommitleBirlikteKalicilasir()
    {
        using (var yazma = Factory.Begin(UnitOfWorkMode.Write))
        {
            var tahsis = yazma.Allocations.Add(YeniTahsis());
            yazma.AuditEvents.Add(new FoodCycle.Entities.Audit.AuditEvent("Allocation", tahsis.Id, "Propose", 4, TestData.T0, "Öneri oluşturuldu."));
            yazma.Commit();
        }

        using var okuma = Factory.Begin(UnitOfWorkMode.Read);
        Assert.Single(okuma.Allocations.GetAll());
        Assert.Single(okuma.AuditEvents.GetAll());
    }

    [Fact]
    public void CokluDepo_CommitEdilmezseHicbiriKalmaz()
    {
        using (var yazma = Factory.Begin(UnitOfWorkMode.Write))
        {
            var tahsis = yazma.Allocations.Add(YeniTahsis());
            yazma.AuditEvents.Add(new FoodCycle.Entities.Audit.AuditEvent("Allocation", tahsis.Id, "Propose", 4, TestData.T0, "Öneri oluşturuldu."));
        }

        using var okuma = Factory.Begin(UnitOfWorkMode.Read);
        Assert.Empty(okuma.Allocations.GetAll());
        Assert.Empty(okuma.AuditEvents.GetAll());
    }

    // --- Yazma kilidi ---

    [Fact]
    public void AcikYazma_OkumaIsBirliginiEngellemez()
    {
        using var yazma = Factory.Begin(UnitOfWorkMode.Write);

        using var okuma = Factory.Begin(UnitOfWorkMode.Read);

        Assert.Equal(UnitOfWorkMode.Read, okuma.Mode);
    }

    [Fact]
    public void AcikYazma_IkinciYazmayiStoreBusyExceptionIleReddeder()
    {
        using var birinci = Factory.Begin(UnitOfWorkMode.Write);

        var hata = Assert.Throws<StoreBusyException>(() => Factory.Begin(UnitOfWorkMode.Write));

        Assert.False(string.IsNullOrWhiteSpace(hata.Message));
    }

    [Fact]
    public void YazmaKilidi_CommitIleBirakilir()
    {
        var birinci = Factory.Begin(UnitOfWorkMode.Write);
        birinci.Commit();

        using var ikinci = Factory.Begin(UnitOfWorkMode.Write);
        Assert.Equal(UnitOfWorkMode.Write, ikinci.Mode);

        birinci.Dispose();
    }

    [Fact]
    public void YazmaKilidi_DisposeIleBirakilir()
    {
        var birinci = Factory.Begin(UnitOfWorkMode.Write);
        birinci.Dispose();

        using var ikinci = Factory.Begin(UnitOfWorkMode.Write);
        Assert.Equal(UnitOfWorkMode.Write, ikinci.Mode);
    }
}
