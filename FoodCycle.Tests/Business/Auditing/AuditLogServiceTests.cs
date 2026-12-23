using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Auditing;

/// <summary>DD-47, FR-25, UC-14: işlem geçmişinin yalnızca Admin tarafından, salt okunur görüntülenmesi.</summary>
[Trait("Depo", "Sahte")]
public class AuditLogServiceTests
{
    private const int BagisciId = 1;
    private const int AliciId = 2;
    private const int GonulluId = 3;
    private const int YoneticiId = 4;

    [Fact]
    public void Yonetici_ButunKayitlariKimlikSirasiylaVeAktorAdiylaGorur()
    {
        var (servis, _) = Kur();

        var sonuc = servis.ListEvents(YoneticiId);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal([1, 2, 3], sonuc.Value.Select(o => o.Id));
        var ilk = sonuc.Value[0];
        Assert.Equal(AuditEntityTypes.Allocation, ilk.EntityType);
        Assert.Equal(7, ilk.EntityId);
        Assert.Equal(AuditActions.Accept, ilk.Action);
        Assert.Equal(AliciId, ilk.ActorId);
        Assert.Equal("Aşevi Yetkilisi", ilk.ActorName);
        Assert.Equal(TestData.T0, ilk.Timestamp);
        Assert.Equal("Teklif kabul edildi.", ilk.Description);
    }

    [Fact]
    public void KayitGecmisi_YalnizcaIstenenKaydinOlaylariniDondurur()
    {
        var (servis, _) = Kur();

        var sonuc = servis.ListEntityHistory(YoneticiId, AuditEntityTypes.Allocation, 7);

        Assert.Equal([1, 3], sonuc.Value.Select(o => o.Id));
        Assert.Empty(servis.ListEntityHistory(YoneticiId, AuditEntityTypes.Allocation, 999).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("allocation")]
    [InlineData("Bilinmeyen")]
    public void KayitGecmisi_TanimsizKayitTuru_Validation(string? tur)
    {
        var (servis, harness) = Kur();

        Assert.Equal(BusinessErrorCode.Validation, servis.ListEntityHistory(YoneticiId, tur, 7).Error!.Code);
        Assert.Empty(harness.Fabrika.Acilanlar);
    }

    [Theory]
    [InlineData(BagisciId)]
    [InlineData(AliciId)]
    [InlineData(GonulluId)]
    public void YoneticiOlmayanRol_PermissionDenied(int aktorId)
    {
        var (servis, _) = Kur();

        Assert.Equal(BusinessErrorCode.PermissionDenied, servis.ListEvents(aktorId).Error!.Code);
        Assert.Equal(
            BusinessErrorCode.PermissionDenied,
            servis.ListEntityHistory(aktorId, AuditEntityTypes.Allocation, 7).Error!.Code);
    }

    [Fact]
    public void PasifYonetici_InactiveUser_BilinmeyenAktor_PermissionDenied()
    {
        var harness = new ServiceHarness(TestData.NewAdmin(YoneticiId, isActive: false));
        var servis = new AuditLogService(harness.Fabrika);

        Assert.Equal(BusinessErrorCode.InactiveUser, servis.ListEvents(YoneticiId).Error!.Code);
        Assert.Equal(BusinessErrorCode.PermissionDenied, servis.ListEvents(99).Error!.Code);
    }

    [Fact]
    public void SilinmisAktorAdi_BosDoner()
    {
        var harness = new ServiceHarness(TestData.NewAdmin(YoneticiId));
        harness.Hazirla(uow => uow.AuditEvents.Add(new AuditEvent(AuditEntityTypes.User, 5, AuditActions.Deactivate, 42, TestData.T0, "x")));

        var olay = Assert.Single(new AuditLogService(harness.Fabrika).ListEvents(YoneticiId).Value);

        Assert.Equal(42, olay.ActorId);
        Assert.Null(olay.ActorName);
    }

    [Fact]
    public void Okuma_HicbirSeyYazmaz_IsBirimiKapanir()
    {
        var (servis, harness) = Kur();
        var once = harness.Olaylar();

        servis.ListEvents(YoneticiId);
        servis.ListEntityHistory(YoneticiId, AuditEntityTypes.User, 2);

        Assert.Equal(once, harness.Olaylar());
        Assert.Empty(harness.Yazimlar);
        Assert.Equal(0, harness.Commits);
        Assert.All(harness.Fabrika.Acilanlar, a => Assert.Equal(UnitOfWorkMode.Read, a.Mod));
        Assert.All(harness.Fabrika.Acilanlar, a => ServiceHarness.IsBirimiKapali(a.IsBirimi));
    }

    [Fact]
    public void DepoMesgul_StoreBusy_BeklenmeyenHataGizlenmez()
    {
        var (servis, harness) = Kur();
        harness.Fabrika.BeginHatasi = new StoreBusyException("kilit");
        Assert.Equal(BusinessErrorCode.StoreBusy, servis.ListEvents(YoneticiId).Error!.Code);

        harness.Fabrika.BeginHatasi = new InvalidOperationException("disk");
        Assert.Throws<InvalidOperationException>(() => servis.ListEvents(YoneticiId));
    }

    [Fact]
    public void Kurucu_NullFabrika_Reddedilir() =>
        Assert.Throws<ArgumentNullException>(() => new AuditLogService(null!));

    private static (AuditLogService Servis, ServiceHarness Harness) Kur()
    {
        var harness = new ServiceHarness(
            TestData.NewDonor(BagisciId),
            TestData.NewRecipient(AliciId),
            TestData.NewVolunteer(GonulluId),
            TestData.NewAdmin(YoneticiId));
        harness.Hazirla(uow =>
        {
            uow.AuditEvents.Add(new AuditEvent(AuditEntityTypes.Allocation, 7, AuditActions.Accept, AliciId, TestData.T0, "Teklif kabul edildi."));
            uow.AuditEvents.Add(new AuditEvent(AuditEntityTypes.User, 2, AuditActions.Deactivate, YoneticiId, TestData.T0.AddHours(1), "Kullanıcı pasifleştirildi."));
            uow.AuditEvents.Add(new AuditEvent(AuditEntityTypes.Allocation, 7, AuditActions.Assign, GonulluId, TestData.T0.AddHours(2), "Görev üstlenildi."));
        });

        return (new AuditLogService(harness.Fabrika), harness);
    }
}
