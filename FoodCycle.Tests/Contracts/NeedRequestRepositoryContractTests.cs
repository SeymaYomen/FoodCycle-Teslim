using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Requests;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Contracts;

/// <summary>
/// <see cref="INeedRequestRepository"/> sözleşmesi (DD-41): <c>Update</c> yalnızca <see cref="NeedRequest.Close"/> ile oluşan
/// durum değişimini kalıcılaştırır; silme yoktur (DD-42, P-3).
/// </summary>
public abstract class NeedRequestRepositoryContractTests : IDisposable
{
    private readonly IRepositoryContractFixture _fixture;

    protected NeedRequestRepositoryContractTests(Func<IRepositoryContractFixture> fixtureOlustur)
    {
        _fixture = fixtureOlustur();
        _fixture.SeedReferenceData(ReferenceData.Users);
    }

    public void Dispose() => _fixture.Dispose();

    private IUnitOfWork Okuma() => _fixture.Factory.Begin(UnitOfWorkMode.Read);

    private IUnitOfWork Yazma() => _fixture.Factory.Begin(UnitOfWorkMode.Write);

    private NeedRequest Kaydet(int recipientId)
    {
        var talep = new NeedRequest(recipientId, TestData.T0)
        {
            Category = FoodCycle.Entities.Food.FoodCategory.BakeryGoods,
            ProductName = "Ekmek",
            RequestedQuantity = 20m,
            Unit = FoodCycle.Entities.Food.Unit.Adet,
            Priority = Priority.High,
            RequiredBy = TestData.T0.AddDays(3),
            AcceptedStorageCondition = FoodCycle.Entities.Food.StorageCondition.Ambient
        };

        using var uow = Yazma();
        var eklenen = uow.NeedRequests.Add(talep);
        uow.Commit();
        return eklenen;
    }

    [Fact]
    public void Add_KalıcıKimlikliYeniOrnekDondurur_OrijinaliDegistirmez()
    {
        var orijinal = TestData.NewNeed();

        using var uow = Yazma();
        var eklenen = uow.NeedRequests.Add(orijinal);

        Assert.NotSame(orijinal, eklenen);
        Assert.True(eklenen.Id > 0);
        Assert.Equal(0, orijinal.Id);
    }

    [Fact]
    public void Add_KimliklerBenzersizdir()
    {
        using var uow = Yazma();

        var a = uow.NeedRequests.Add(TestData.NewNeed());
        var b = uow.NeedRequests.Add(TestData.NewNeed());

        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void Add_KaydedilmisTalep_Reddedilir_VeNullArgumanReddedilir()
    {
        using var uow = Yazma();

        Assert.Throws<ArgumentException>(() => uow.NeedRequests.Add(TestData.NewNeed(id: 5)));
        Assert.Throws<ArgumentNullException>(() => uow.NeedRequests.Add(null!));
    }

    [Fact]
    public void GetById_TumTaslakAlanlariKayipsizDondurur()
    {
        var eklenen = Kaydet(2);

        using var uow = Okuma();
        var okunan = uow.NeedRequests.GetById(eklenen.Id);

        Assert.NotNull(okunan);
        EntityAssert.Equivalent(eklenen, okunan);
    }

    [Fact]
    public void GetById_Yoksa_Null()
    {
        using var uow = Okuma();

        Assert.Null(uow.NeedRequests.GetById(99));
    }

    [Fact]
    public void GetByRecipient_YalnizcaSahibininTalepleriniKimligeGoreArtanDondurur()
    {
        var a1 = Kaydet(2);
        Kaydet(3);
        var a2 = Kaydet(2);

        using var uow = Okuma();

        Assert.Equal([a1.Id, a2.Id], uow.NeedRequests.GetByRecipient(2).Select(t => t.Id).ToArray());
        Assert.Empty(uow.NeedRequests.GetByRecipient(99));
    }

    [Fact]
    public void Update_KapanisiKalicilastirir_GetOpenKapaliTalebiDislar()
    {
        var acik = Kaydet(2);
        var kapanacak = Kaydet(2);

        using (var yazma = Yazma())
        {
            var talep = yazma.NeedRequests.GetById(kapanacak.Id)!;
            talep.Close();
            yazma.NeedRequests.Update(talep);
            yazma.Commit();
        }

        using var okuma = Okuma();
        Assert.Equal(NeedRequestStatus.Closed, okuma.NeedRequests.GetById(kapanacak.Id)!.Status);
        Assert.Equal([acik.Id], okuma.NeedRequests.GetOpen().Select(t => t.Id).ToArray());
        Assert.Equal([acik.Id, kapanacak.Id], okuma.NeedRequests.GetAll().Select(t => t.Id).ToArray());
    }

    [Fact]
    public void Update_CommitEdilmezse_GeriAlinir()
    {
        var eklenen = Kaydet(2);

        using (var yazma = Yazma())
        {
            var talep = yazma.NeedRequests.GetById(eklenen.Id)!;
            talep.Close();
            yazma.NeedRequests.Update(talep);
        }

        using var okuma = Okuma();
        Assert.Equal(NeedRequestStatus.Open, okuma.NeedRequests.GetById(eklenen.Id)!.Status);
    }

    [Fact]
    public void Update_OlmayanTalep_InvalidOperationException()
    {
        using var yazma = Yazma();

        Assert.Throws<InvalidOperationException>(() => yazma.NeedRequests.Update(TestData.NewNeed(id: 99)));
    }

    [Fact]
    public void Okumalar_BagimsizNesneUretir()
    {
        var eklenen = Kaydet(2);

        using var uow = Okuma();
        var birinci = uow.NeedRequests.GetById(eklenen.Id)!;
        var ikinci = uow.NeedRequests.GetById(eklenen.Id)!;

        Assert.NotSame(birinci, ikinci);
        birinci.ProductName = "Değiştirildi";
        birinci.Close();

        Assert.Equal("Ekmek", ikinci.ProductName);
        Assert.Equal(NeedRequestStatus.Open, uow.NeedRequests.GetById(eklenen.Id)!.Status);
    }

    [Fact]
    public void CommitEdilmeyenTalep_Gorunmez()
    {
        using (var yazma = Yazma())
        {
            yazma.NeedRequests.Add(TestData.NewNeed());
        }

        using var okuma = Okuma();
        Assert.Empty(okuma.NeedRequests.GetAll());
    }
}
