using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Audit;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Contracts;

/// <summary>
/// <see cref="IAuditEventRepository"/> sözleşmesi (DD-41, DD-38): kayıtlar değişmezdir; yalnızca eklenir ve okunur.
/// </summary>
public abstract class AuditEventRepositoryContractTests : IDisposable
{
    private readonly IRepositoryContractFixture _fixture;

    protected AuditEventRepositoryContractTests(Func<IRepositoryContractFixture> fixtureOlustur)
    {
        _fixture = fixtureOlustur();
        _fixture.SeedReferenceData(ReferenceData.Users);
    }

    public void Dispose() => _fixture.Dispose();

    private IUnitOfWork Okuma() => _fixture.Factory.Begin(UnitOfWorkMode.Read);

    private IUnitOfWork Yazma() => _fixture.Factory.Begin(UnitOfWorkMode.Write);

    private static AuditEvent Yeni(string tur = "Allocation", int varlikId = 12, string eylem = "Accept") =>
        new(tur, varlikId, eylem, 2, TestData.T0, "  Açıklama (boşluklar korunur)  ");

    private AuditEvent Kaydet(string tur = "Allocation", int varlikId = 12, string eylem = "Accept")
    {
        using var uow = Yazma();
        var eklenen = uow.AuditEvents.Add(Yeni(tur, varlikId, eylem));
        uow.Commit();
        return eklenen;
    }

    [Fact]
    public void Add_KalıcıKimlikliYeniOrnekDondurur_OrijinaliDegistirmez()
    {
        var orijinal = Yeni();

        using var uow = Yazma();
        var eklenen = uow.AuditEvents.Add(orijinal);

        Assert.NotSame(orijinal, eklenen);
        Assert.True(eklenen.Id > 0);
        Assert.Equal(0, orijinal.Id);
        Assert.Equal(orijinal.EntityType, eklenen.EntityType);
        Assert.Equal(orijinal.EntityId, eklenen.EntityId);
        Assert.Equal(orijinal.Action, eklenen.Action);
        Assert.Equal(orijinal.ActorId, eklenen.ActorId);
        Assert.Equal(orijinal.Timestamp, eklenen.Timestamp);
        Assert.Equal(orijinal.Description, eklenen.Description);
    }

    [Fact]
    public void Add_KimliklerBenzersizdir()
    {
        using var uow = Yazma();

        var a = uow.AuditEvents.Add(Yeni());
        var b = uow.AuditEvents.Add(Yeni());

        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void Add_KaydedilmisOlay_Reddedilir_VeNullArgumanReddedilir()
    {
        using var uow = Yazma();

        Assert.Throws<ArgumentException>(() => uow.AuditEvents.Add(TestData.NewAuditEvent(id: 5)));
        Assert.Throws<ArgumentNullException>(() => uow.AuditEvents.Add(null!));
    }

    [Fact]
    public void GetAll_TumAlanlariVeKirpilmamisMetniKayipsizDondurur_KimligeGoreArtan()
    {
        var a = Kaydet(varlikId: 1);
        var b = Kaydet(varlikId: 2);

        using var uow = Okuma();
        var hepsi = uow.AuditEvents.GetAll();

        Assert.Equal([a.Id, b.Id], hepsi.Select(o => o.Id).ToArray());
        EntityAssert.Equivalent(a, hepsi[0]);
        Assert.StartsWith("  ", hepsi[0].Description);
        Assert.EndsWith("  ", hepsi[0].Description);
    }

    [Fact]
    public void GetByEntity_TuruVeKimligeGoreFiltreler_KimligeGoreArtanDondurur()
    {
        var o1 = Kaydet("Allocation", 12, "Accept");
        Kaydet("Allocation", 13, "Accept");
        Kaydet("Delivery", 12, "PickUp");
        var o4 = Kaydet("Allocation", 12, "Assign");

        using var uow = Okuma();

        Assert.Equal([o1.Id, o4.Id], uow.AuditEvents.GetByEntity("Allocation", 12).Select(o => o.Id).ToArray());
        Assert.Single(uow.AuditEvents.GetByEntity("Delivery", 12));
        Assert.Empty(uow.AuditEvents.GetByEntity("Allocation", 99));
        Assert.Empty(uow.AuditEvents.GetByEntity("allocation", 12));
    }

    [Fact]
    public void GetByEntity_NullTurReddedilir()
    {
        using var uow = Okuma();

        Assert.Throws<ArgumentNullException>(() => uow.AuditEvents.GetByEntity(null!, 1));
    }

    [Fact]
    public void CommitEdilmeyenOlay_Gorunmez()
    {
        using (var yazma = Yazma())
        {
            yazma.AuditEvents.Add(Yeni());
        }

        using var okuma = Okuma();
        Assert.Empty(okuma.AuditEvents.GetAll());
    }
}
