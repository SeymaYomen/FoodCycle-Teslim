using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Rebuilding;

/// <summary>
/// Bozuk veya Entities değişmezleriyle çelişen kayıtlar sessizce düzeltilmez ve dönüştürülmez; <see cref="RebuildException"/> ile reddedilir.
/// </summary>
public class EntityRebuilderInvalidRecordTests
{
    private static readonly DateTime Utc = TestData.T0;
    private static readonly DateTime Yerel = DateTime.SpecifyKind(TestData.T0, DateTimeKind.Local);
    private static readonly DateTime Belirsiz = DateTime.SpecifyKind(TestData.T0, DateTimeKind.Unspecified);

    private static AllocationRecord GecerliTahsis() =>
        EntityRebuilder.ToRecord(TestData.NewAllocationIn(AllocationStatus.Proposed, 1));

    private static DeliveryRecord GecerliTeslimat(int asama) =>
        EntityRebuilder.ToRecord(TestData.NewDeliveryAtStage(asama, 1));

    private static void ReddedilirIcIstisnayla<TIc>(Action yeniden)
        where TIc : Exception
    {
        var hata = Assert.Throws<RebuildException>(yeniden);

        Assert.IsAssignableFrom<TIc>(hata.InnerException);
        Assert.False(string.IsNullOrWhiteSpace(hata.Message));
    }

    // --- Null kayıt / null varlık: programlama hatası ---

    [Fact]
    public void NullKayit_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.Rebuild((UserRecord)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.Rebuild((DonationRecord)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.Rebuild((NeedRequestRecord)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.Rebuild((AllocationRecord)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.Rebuild((DeliveryRecord)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.Rebuild((AuditEventRecord)null!));
    }

    [Fact]
    public void NullVarlik_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.ToRecord((User)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.ToRecord((Donation)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.ToRecord((NeedRequest)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.ToRecord((Allocation)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.ToRecord((Delivery)null!));
        Assert.Throws<ArgumentNullException>(() => EntityRebuilder.ToRecord((AuditEvent)null!));
    }

    // --- Tahsis ---

    [Fact]
    public void Tahsis_TanimsizDurum_Reddedilir()
    {
        ReddedilirIcIstisnayla<ArgumentOutOfRangeException>(() =>
            EntityRebuilder.Rebuild(GecerliTahsis() with { Status = (AllocationStatus)99 }));
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Tahsis_UtcOlmayanZaman_SessizDonusturulmezReddedilir(DateTimeKind kind)
    {
        var zaman = DateTime.SpecifyKind(TestData.T0, kind);

        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(GecerliTahsis() with { CreatedAt = zaman }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(GecerliTahsis() with { ReservedUntil = zaman }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Tahsis_PozitifOlmayanMiktar_Reddedilir(int miktar)
    {
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(GecerliTahsis() with { Quantity = miktar }));
    }

    [Fact]
    public void Tahsis_NegatifKimlikVeGecersizIliskiKimligi_Reddedilir()
    {
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(GecerliTahsis() with { Id = -1 }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(GecerliTahsis() with { DonationItemId = 0 }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(GecerliTahsis() with { NeedRequestId = 0 }));
    }

    // --- Teslimat ---

    [Fact]
    public void Teslimat_GonullusuzTeslimAlma_Reddedilir()
    {
        ReddedilirIcIstisnayla<InvalidOperationException>(() =>
            EntityRebuilder.Rebuild(GecerliTeslimat(0) with { PickedUpAt = Utc }));
    }

    [Fact]
    public void Teslimat_TeslimAlmasizBirakma_Reddedilir()
    {
        ReddedilirIcIstisnayla<InvalidOperationException>(() =>
            EntityRebuilder.Rebuild(GecerliTeslimat(1) with { DropOffAt = Utc }));
    }

    [Fact]
    public void Teslimat_BirakmasizOnay_Reddedilir()
    {
        ReddedilirIcIstisnayla<InvalidOperationException>(() =>
            EntityRebuilder.Rebuild(GecerliTeslimat(2) with { ConfirmedAt = Utc }));
    }

    [Fact]
    public void Teslimat_GonulluVeAtamaZamaniTutarsiz_Reddedilir()
    {
        ReddedilirIcIstisnayla<ArgumentException>(() =>
            EntityRebuilder.Rebuild(GecerliTeslimat(0) with { VolunteerId = 4 }));
        ReddedilirIcIstisnayla<ArgumentException>(() =>
            EntityRebuilder.Rebuild(GecerliTeslimat(0) with { AssignedAt = Utc }));
    }

    [Fact]
    public void Teslimat_UtcOlmayanZaman_Reddedilir()
    {
        ReddedilirIcIstisnayla<ArgumentException>(() =>
            EntityRebuilder.Rebuild(GecerliTeslimat(1) with { AssignedAt = Yerel }));
        ReddedilirIcIstisnayla<ArgumentException>(() =>
            EntityRebuilder.Rebuild(GecerliTeslimat(2) with { PickedUpAt = Belirsiz }));
    }

    // --- Talep ---

    [Fact]
    public void Talep_TanimsizDurumVeTanimsizEnum_Reddedilir()
    {
        var gecerli = EntityRebuilder.ToRecord(TestData.NewNeed(3));

        ReddedilirIcIstisnayla<ArgumentOutOfRangeException>(() =>
            EntityRebuilder.Rebuild(gecerli with { Status = (NeedRequestStatus)9 }));
        ReddedilirIcIstisnayla<ArgumentOutOfRangeException>(() =>
            EntityRebuilder.Rebuild(gecerli with { Category = (FoodCategory)99 }));
        ReddedilirIcIstisnayla<ArgumentOutOfRangeException>(() =>
            EntityRebuilder.Rebuild(gecerli with { Priority = (Priority)99 }));
    }

    [Fact]
    public void Talep_UtcOlmayanOlusturmaZamani_Reddedilir()
    {
        ReddedilirIcIstisnayla<ArgumentException>(() =>
            EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(TestData.NewNeed(3)) with { CreatedAt = Yerel }));
    }

    // --- Kullanıcı ---

    [Fact]
    public void Kullanici_TanimsizRol_Reddedilir()
    {
        ReddedilirIcIstisnayla<ArgumentOutOfRangeException>(() =>
            EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(TestData.NewAdmin()) with { Role = (UserRole)99 }));
    }

    [Theory]
    [InlineData(UserRole.Donor)]
    [InlineData(UserRole.Recipient)]
    public void Kullanici_KurumRolundeEksikKurumAlani_Reddedilir(UserRole rol)
    {
        var gecerli = EntityRebuilder.ToRecord(TestData.NewUser(rol, 5, true));

        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { OrganizationName = null }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { Address = null }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { LocationX = null }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { LocationY = null }));
    }

    [Theory]
    [InlineData(UserRole.Volunteer)]
    [InlineData(UserRole.Admin)]
    public void Kullanici_KurumDisiRoldeKurumAlani_Reddedilir(UserRole rol)
    {
        var gecerli = EntityRebuilder.ToRecord(TestData.NewUser(rol, 5, true));

        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { OrganizationName = "Kurum" }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { LocationX = 1 }));
    }

    [Fact]
    public void Kullanici_BozukAlanlar_Reddedilir()
    {
        var gecerli = EntityRebuilder.ToRecord(TestData.NewVolunteer(3));

        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { Email = "bozuk" }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { Name = " " }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { Id = -1 }));
    }

    // --- Bağış ---

    [Fact]
    public void Bagis_KalemDonationIdUyumsuz_Reddedilir()
    {
        var gecerli = EntityRebuilder.ToRecord(TestData.SavedDonation(5, 1, 2));
        var bozuk = gecerli with { Items = [gecerli.Items[0] with { DonationId = 99 }, gecerli.Items[1]] };

        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(bozuk));
    }

    [Fact]
    public void Bagis_NullKalemVeNullListe_Reddedilir()
    {
        var gecerli = EntityRebuilder.ToRecord(TestData.SavedDonation(5, 1, 1));

        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { Items = [null!] }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { Items = null! }));
    }

    [Fact]
    public void Bagis_TanimsizKalemEnumuVeUtcOlmayanOlusturmaZamani_Reddedilir()
    {
        var gecerli = EntityRebuilder.ToRecord(TestData.SavedDonation(5, 1, 1));

        ReddedilirIcIstisnayla<ArgumentOutOfRangeException>(() =>
            EntityRebuilder.Rebuild(gecerli with { Items = [gecerli.Items[0] with { Unit = (Unit)99 }] }));
        ReddedilirIcIstisnayla<ArgumentException>(() =>
            EntityRebuilder.Rebuild(gecerli with { CreatedAt = Yerel }));
    }

    // --- Denetim olayı ---

    [Fact]
    public void DenetimOlayi_BozukAlanlar_Reddedilir()
    {
        var gecerli = EntityRebuilder.ToRecord(TestData.NewAuditEvent(1));

        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { EntityId = 0 }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { ActorId = 0 }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { Description = "  " }));
        ReddedilirIcIstisnayla<ArgumentException>(() => EntityRebuilder.Rebuild(gecerli with { Timestamp = Belirsiz }));
    }

    // --- Hata iletisi ---

    [Fact]
    public void RebuildException_KayitKimliginiIletiyeKatar()
    {
        var hata = Assert.Throws<RebuildException>(() =>
            EntityRebuilder.Rebuild(GecerliTahsis() with { Id = 42, Status = (AllocationStatus)99 }));

        Assert.Contains("42", hata.Message);
    }
}
