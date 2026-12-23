using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Contracts;

/// <summary>
/// <see cref="IDeliveryRepository"/> sözleşmesi (DD-41): <c>Update</c> gönüllü ve zaman alanlarını kalıcılaştırır; silme yoktur.
/// </summary>
public abstract class DeliveryRepositoryContractTests : IDisposable
{
    private readonly IRepositoryContractFixture _fixture;

    protected DeliveryRepositoryContractTests(Func<IRepositoryContractFixture> fixtureOlustur)
    {
        _fixture = fixtureOlustur();
        _fixture.SeedReferenceData(ReferenceData.Users | ReferenceData.DonationItems | ReferenceData.NeedRequests | ReferenceData.Allocations);
    }

    public void Dispose() => _fixture.Dispose();

    private IUnitOfWork Okuma() => _fixture.Factory.Begin(UnitOfWorkMode.Read);

    private IUnitOfWork Yazma() => _fixture.Factory.Begin(UnitOfWorkMode.Write);

    private Delivery Kaydet(int allocationId)
    {
        using var uow = Yazma();
        var eklenen = uow.Deliveries.Add(new Delivery(allocationId));
        uow.Commit();
        return eklenen;
    }

    [Fact]
    public void Add_KalıcıKimlikliYeniOrnekDondurur_OrijinaliDegistirmez()
    {
        var orijinal = new Delivery(9);

        using var uow = Yazma();
        var eklenen = uow.Deliveries.Add(orijinal);

        Assert.NotSame(orijinal, eklenen);
        Assert.True(eklenen.Id > 0);
        Assert.Equal(0, orijinal.Id);
        Assert.Equal(9, eklenen.AllocationId);
        Assert.Null(eklenen.VolunteerId);
    }

    [Fact]
    public void Add_KimliklerBenzersizdir()
    {
        using var uow = Yazma();

        var a = uow.Deliveries.Add(new Delivery(1));
        var b = uow.Deliveries.Add(new Delivery(2));

        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void Add_KaydedilmisTeslimat_Reddedilir_VeNullArgumanReddedilir()
    {
        using var uow = Yazma();

        Assert.Throws<ArgumentException>(() => uow.Deliveries.Add(TestData.NewDeliveryAtStage(0, 5)));
        Assert.Throws<ArgumentNullException>(() => uow.Deliveries.Add(null!));
    }

    [Fact]
    public void GetByAllocationId_BuluncaDondurur_YoksaNull()
    {
        var eklenen = Kaydet(9);
        Kaydet(10);

        using var uow = Okuma();

        Assert.Equal(eklenen.Id, uow.Deliveries.GetByAllocationId(9)!.Id);
        Assert.Null(uow.Deliveries.GetByAllocationId(99));
    }

    [Fact]
    public void GetUnassigned_YalnizcaGonullusuzTeslimatlariKimligeGoreArtanDondurur()
    {
        var a = Kaydet(1);
        var b = Kaydet(2);
        var c = Kaydet(3);

        using (var yazma = Yazma())
        {
            var teslimat = yazma.Deliveries.GetByAllocationId(2)!;
            teslimat.AssignVolunteer(7, TestData.T0.AddHours(1));
            yazma.Deliveries.Update(teslimat);
            yazma.Commit();
        }

        using var okuma = Okuma();
        Assert.Equal([a.Id, c.Id], okuma.Deliveries.GetUnassigned().Select(t => t.Id).ToArray());
    }

    [Fact]
    public void GetByVolunteer_YalnizcaGonullununTeslimatlariniDondurur()
    {
        var a = Kaydet(1);
        Kaydet(2);
        var c = Kaydet(3);

        using (var yazma = Yazma())
        {
            foreach (var tahsisId in new[] { 1, 3 })
            {
                var teslimat = yazma.Deliveries.GetByAllocationId(tahsisId)!;
                teslimat.AssignVolunteer(7, TestData.T0.AddHours(1));
                yazma.Deliveries.Update(teslimat);
            }

            yazma.Commit();
        }

        using var okuma = Okuma();
        Assert.Equal([a.Id, c.Id], okuma.Deliveries.GetByVolunteer(7).Select(t => t.Id).ToArray());
        Assert.Empty(okuma.Deliveries.GetByVolunteer(99));
    }

    [Fact]
    public void GetAll_KimligeGoreArtanSiradadir()
    {
        var a = Kaydet(1);
        var b = Kaydet(2);

        using var uow = Okuma();

        Assert.Equal([a.Id, b.Id], uow.Deliveries.GetAll().Select(t => t.Id).ToArray());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Update_HerAsamadaGonulluVeZamanlariKayipsizKalicilastirir(int asama)
    {
        var eklenen = Kaydet(9);

        using (var yazma = Yazma())
        {
            var teslimat = yazma.Deliveries.GetByAllocationId(9)!;
            Ilerlet(teslimat, asama);
            yazma.Deliveries.Update(teslimat);
            yazma.Commit();
        }

        using var okuma = Okuma();
        var beklenen = TestData.NewDeliveryAtStage(asama, eklenen.Id);
        EntityAssert.Equivalent(beklenen, okuma.Deliveries.GetByAllocationId(9));
    }

    [Fact]
    public void Update_CommitEdilmezse_GeriAlinir()
    {
        var eklenen = Kaydet(9);

        using (var yazma = Yazma())
        {
            var teslimat = yazma.Deliveries.GetByAllocationId(9)!;
            teslimat.AssignVolunteer(7, TestData.T0);
            yazma.Deliveries.Update(teslimat);
        }

        using var okuma = Okuma();
        Assert.Null(okuma.Deliveries.GetByAllocationId(9)!.VolunteerId);
    }

    [Fact]
    public void Update_OlmayanTeslimat_InvalidOperationException()
    {
        using var yazma = Yazma();

        Assert.Throws<InvalidOperationException>(() => yazma.Deliveries.Update(TestData.NewDeliveryAtStage(0, 99)));
    }

    [Fact]
    public void Okumalar_BagimsizNesneUretir()
    {
        var eklenen = Kaydet(9);

        using var uow = Okuma();
        var birinci = uow.Deliveries.GetByAllocationId(9)!;
        var ikinci = uow.Deliveries.GetByAllocationId(9)!;

        Assert.NotSame(birinci, ikinci);
        birinci.AssignVolunteer(7, TestData.T0);

        Assert.Null(ikinci.VolunteerId);
        Assert.Null(uow.Deliveries.GetByAllocationId(9)!.VolunteerId);
        Assert.Equal(eklenen.Id, birinci.Id);
    }

    [Fact]
    public void CommitEdilmeyenTeslimat_Gorunmez()
    {
        using (var yazma = Yazma())
        {
            yazma.Deliveries.Add(new Delivery(9));
        }

        using var okuma = Okuma();
        Assert.Empty(okuma.Deliveries.GetAll());
    }

    private static void Ilerlet(Delivery teslimat, int asama)
    {
        if (asama >= 1)
        {
            teslimat.AssignVolunteer(4, TestData.T0.AddHours(1));
        }

        if (asama >= 2)
        {
            teslimat.RecordPickUp(TestData.T0.AddHours(2));
        }

        if (asama >= 3)
        {
            teslimat.RecordDropOff(TestData.T0.AddHours(3));
        }

        if (asama >= 4)
        {
            teslimat.RecordConfirmation(TestData.T0.AddHours(4));
        }
    }
}
