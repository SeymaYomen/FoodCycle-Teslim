using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Contracts;

/// <summary>
/// <see cref="IAllocationRepository"/> sözleşmesi (DD-41): <c>Add</c> kalıcı kimlikli yeni örnek döndürür; <c>TryUpdate</c>
/// durum koşulludur ve yanlış durumda ya da kayıt yoksa hiçbir şey yazmadan <c>false</c> döndürür (DD-24).
/// </summary>
public abstract class AllocationRepositoryContractTests : IDisposable
{
    private readonly IRepositoryContractFixture _fixture;

    protected AllocationRepositoryContractTests(Func<IRepositoryContractFixture> fixtureOlustur)
    {
        _fixture = fixtureOlustur();
        _fixture.SeedReferenceData(ReferenceData.Users | ReferenceData.DonationItems | ReferenceData.NeedRequests);
    }

    public void Dispose() => _fixture.Dispose();

    private IUnitOfWork Okuma() => _fixture.Factory.Begin(UnitOfWorkMode.Read);

    private IUnitOfWork Yazma() => _fixture.Factory.Begin(UnitOfWorkMode.Write);

    private static Allocation Yeni(int kalemId = 3, int talepId = 5) =>
        new(kalemId, talepId, 20m, TestData.T0, TestData.T0.AddHours(24));

    private Allocation Kaydet(int kalemId = 3, int talepId = 5)
    {
        using var uow = Yazma();
        var eklenen = uow.Allocations.Add(Yeni(kalemId, talepId));
        uow.Commit();
        return eklenen;
    }

    private AllocationStatus SaklananDurum(int id)
    {
        using var uow = Okuma();
        return uow.Allocations.GetById(id)!.Status;
    }

    // --- Add ---

    [Fact]
    public void Add_KalıcıKimlikliYeniOrnekDondurur_OrijinaliDegistirmez()
    {
        var orijinal = Yeni();

        using var uow = Yazma();
        var eklenen = uow.Allocations.Add(orijinal);

        Assert.NotSame(orijinal, eklenen);
        Assert.True(eklenen.Id > 0);
        Assert.Equal(0, orijinal.Id);
        Assert.Equal(orijinal.DonationItemId, eklenen.DonationItemId);
        Assert.Equal(orijinal.NeedRequestId, eklenen.NeedRequestId);
        Assert.Equal(orijinal.Quantity, eklenen.Quantity);
        Assert.Equal(orijinal.CreatedAt, eklenen.CreatedAt);
        Assert.Equal(orijinal.ReservedUntil, eklenen.ReservedUntil);
        Assert.Equal(AllocationStatus.Proposed, eklenen.Status);
    }

    [Fact]
    public void Add_KimliklerBenzersizdir()
    {
        using var uow = Yazma();

        var a = uow.Allocations.Add(Yeni());
        var b = uow.Allocations.Add(Yeni());

        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void Add_KaydedilmisTahsis_Reddedilir_VeNullArgumanReddedilir()
    {
        using var uow = Yazma();

        Assert.Throws<ArgumentException>(() => uow.Allocations.Add(TestData.NewAllocationIn(AllocationStatus.Proposed, 5)));
        Assert.Throws<ArgumentNullException>(() => uow.Allocations.Add(null!));
    }

    // --- Okuma ---

    [Fact]
    public void GetById_KayipsizDondurur_YoksaNull()
    {
        var eklenen = Kaydet();

        using var uow = Okuma();

        EntityAssert.Equivalent(eklenen, uow.Allocations.GetById(eklenen.Id));
        Assert.Null(uow.Allocations.GetById(99));
    }

    [Fact]
    public void GetByDonationItemVeGetByNeedRequest_FiltreleVeKimligeGoreArtanDondurur()
    {
        var a1 = Kaydet(kalemId: 3, talepId: 5);
        var a2 = Kaydet(kalemId: 4, talepId: 5);
        var a3 = Kaydet(kalemId: 3, talepId: 6);

        using var uow = Okuma();

        Assert.Equal([a1.Id, a3.Id], uow.Allocations.GetByDonationItem(3).Select(t => t.Id).ToArray());
        Assert.Equal([a1.Id, a2.Id], uow.Allocations.GetByNeedRequest(5).Select(t => t.Id).ToArray());
        Assert.Empty(uow.Allocations.GetByDonationItem(99));
        Assert.Empty(uow.Allocations.GetByNeedRequest(99));
    }

    [Fact]
    public void GetByStatuses_DurumlaraGoreSuzer_BosKumeBosDoner_NullReddedilir()
    {
        var proposed = Kaydet(3, 5);
        var accepted = Kaydet(3, 6);
        var rejected = Kaydet(4, 5);

        using (var yazma = Yazma())
        {
            var a = yazma.Allocations.GetById(accepted.Id)!;
            a.Accept();
            Assert.True(yazma.Allocations.TryUpdate(a, AllocationStatus.Proposed));
            var r = yazma.Allocations.GetById(rejected.Id)!;
            r.Reject();
            Assert.True(yazma.Allocations.TryUpdate(r, AllocationStatus.Proposed));
            yazma.Commit();
        }

        using var uow = Okuma();

        Assert.Equal([proposed.Id], uow.Allocations.GetByStatuses([AllocationStatus.Proposed]).Select(t => t.Id).ToArray());
        Assert.Equal(
            [accepted.Id, rejected.Id],
            uow.Allocations.GetByStatuses([AllocationStatus.Rejected, AllocationStatus.Accepted]).Select(t => t.Id).ToArray());
        Assert.Empty(uow.Allocations.GetByStatuses([]));
        Assert.Empty(uow.Allocations.GetByStatuses([AllocationStatus.Delivered]));
        Assert.Throws<ArgumentNullException>(() => uow.Allocations.GetByStatuses(null!));
    }

    [Fact]
    public void GetAll_KimligeGoreArtanSiradadir()
    {
        var a = Kaydet();
        var b = Kaydet();
        var c = Kaydet();

        using var uow = Okuma();

        Assert.Equal([a.Id, b.Id, c.Id], uow.Allocations.GetAll().Select(t => t.Id).ToArray());
    }

    [Fact]
    public void Okumalar_BagimsizNesneUretir()
    {
        var eklenen = Kaydet();

        using var uow = Okuma();
        var birinci = uow.Allocations.GetById(eklenen.Id)!;
        var ikinci = uow.Allocations.GetById(eklenen.Id)!;

        Assert.NotSame(birinci, ikinci);
        birinci.Accept();

        Assert.Equal(AllocationStatus.Proposed, ikinci.Status);
        Assert.Equal(AllocationStatus.Proposed, uow.Allocations.GetById(eklenen.Id)!.Status);
    }

    // --- TryUpdate ---

    [Fact]
    public void TryUpdate_BeklenenDurumEsitseYazarVeTrueDoner()
    {
        var eklenen = Kaydet();

        using (var yazma = Yazma())
        {
            var tahsis = yazma.Allocations.GetById(eklenen.Id)!;
            tahsis.Accept();

            Assert.True(yazma.Allocations.TryUpdate(tahsis, AllocationStatus.Proposed));
            yazma.Commit();
        }

        Assert.Equal(AllocationStatus.Accepted, SaklananDurum(eklenen.Id));
    }

    [Fact]
    public void TryUpdate_YanlisBeklenenDurumda_FalseDonerVeHicbirSeyYazmaz()
    {
        var eklenen = Kaydet();

        using (var yazma = Yazma())
        {
            var tahsis = yazma.Allocations.GetById(eklenen.Id)!;
            tahsis.Accept();

            Assert.False(yazma.Allocations.TryUpdate(tahsis, AllocationStatus.Assigned));
            yazma.Commit();
        }

        Assert.Equal(AllocationStatus.Proposed, SaklananDurum(eklenen.Id));
    }

    [Fact]
    public void TryUpdate_EskiBeklenenDurumlaIkinciGuncelleme_FalseDoner()
    {
        var eklenen = Kaydet();

        using var yazma = Yazma();
        var tahsis = yazma.Allocations.GetById(eklenen.Id)!;
        tahsis.Accept();
        Assert.True(yazma.Allocations.TryUpdate(tahsis, AllocationStatus.Proposed));

        tahsis.Assign();
        Assert.False(yazma.Allocations.TryUpdate(tahsis, AllocationStatus.Proposed));
        Assert.True(yazma.Allocations.TryUpdate(tahsis, AllocationStatus.Accepted));
    }

    [Fact]
    public void TryUpdate_KayitYoksaVeKaydedilmemisTahsis_FalseDoner()
    {
        using var yazma = Yazma();

        Assert.False(yazma.Allocations.TryUpdate(TestData.NewAllocationIn(AllocationStatus.Accepted, 99), AllocationStatus.Proposed));
        Assert.False(yazma.Allocations.TryUpdate(Yeni(), AllocationStatus.Proposed));
        Assert.Empty(yazma.Allocations.GetAll());
    }

    [Fact]
    public void TryUpdate_NullArgumanReddedilir()
    {
        using var yazma = Yazma();

        Assert.Throws<ArgumentNullException>(() => yazma.Allocations.TryUpdate(null!, AllocationStatus.Proposed));
    }

    [Fact]
    public void TryUpdate_CommitEdilmezse_GeriAlinir()
    {
        var eklenen = Kaydet();

        using (var yazma = Yazma())
        {
            var tahsis = yazma.Allocations.GetById(eklenen.Id)!;
            tahsis.Accept();
            Assert.True(yazma.Allocations.TryUpdate(tahsis, AllocationStatus.Proposed));
        }

        Assert.Equal(AllocationStatus.Proposed, SaklananDurum(eklenen.Id));
    }

    [Fact]
    public void TryUpdate_DurumZinciriBoyuncaHerAdimdaKayipsizKalicilastirir()
    {
        var eklenen = Kaydet();
        var zincir = new (AllocationStatus Onceki, Action<Allocation> Gecis)[]
        {
            (AllocationStatus.Proposed, a => a.Accept()),
            (AllocationStatus.Accepted, a => a.Assign()),
            (AllocationStatus.Assigned, a => a.MarkPickedUp()),
            (AllocationStatus.PickedUp, a => a.MarkDroppedOff()),
            (AllocationStatus.AwaitingConfirmation, a => a.FailDelivery())
        };

        foreach (var (onceki, gecis) in zincir)
        {
            using var yazma = Yazma();
            var tahsis = yazma.Allocations.GetById(eklenen.Id)!;
            gecis(tahsis);

            Assert.True(yazma.Allocations.TryUpdate(tahsis, onceki));
            yazma.Commit();

            using var okuma = Okuma();
            EntityAssert.Equivalent(tahsis, okuma.Allocations.GetById(eklenen.Id));
        }

        Assert.Equal(AllocationStatus.DeliveryFailed, SaklananDurum(eklenen.Id));
    }

    [Fact]
    public void CommitEdilmeyenTahsis_Gorunmez()
    {
        using (var yazma = Yazma())
        {
            yazma.Allocations.Add(Yeni());
        }

        using var okuma = Okuma();
        Assert.Empty(okuma.Allocations.GetAll());
    }
}
