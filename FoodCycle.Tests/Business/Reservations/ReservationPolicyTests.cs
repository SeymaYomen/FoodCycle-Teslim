using FoodCycle.Business.Reservations;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Reservations;

/// <summary>DD-40: 24 saatlik sabit süre, uygulanan durumlar, sınır kuralı ve kalem son tarihi (saf hesaplar).</summary>
public class ReservationPolicyTests
{
    private static readonly DateTime T = TestData.T0;

    public static TheoryData<AllocationStatus, bool> UygulananDurumlar()
    {
        var veri = new TheoryData<AllocationStatus, bool>();
        foreach (var durum in Enum.GetValues<AllocationStatus>())
        {
            veri.Add(durum, durum is AllocationStatus.Proposed or AllocationStatus.Accepted or AllocationStatus.Assigned);
        }

        return veri;
    }

    // --- Süre ve ReservedUntil ---

    [Fact]
    public void Duration_24SaattirVeYapilandirilamaz()
    {
        Assert.Equal(TimeSpan.FromHours(24), ReservationPolicy.Duration);
        Assert.True(typeof(ReservationPolicy).IsAbstract && typeof(ReservationPolicy).IsSealed, "ReservationPolicy statik olmalıdır (örneklenemez, farklı süreyle oluşturulamaz).");
        Assert.Empty(typeof(ReservationPolicy).GetConstructors());
    }

    [Fact]
    public void ReservedUntilFor_CreatedAtArti24Saattir_VeUtcKalir()
    {
        var sonuc = ReservationPolicy.ReservedUntilFor(T);

        Assert.Equal(T.AddHours(24), sonuc);
        Assert.Equal(DateTimeKind.Utc, sonuc.Kind);
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void ReservedUntilFor_UtcOlmayanZaman_Reddedilir(DateTimeKind kind)
    {
        Assert.Throws<ArgumentException>(() => ReservationPolicy.ReservedUntilFor(DateTime.SpecifyKind(T, kind)));
    }

    [Fact]
    public void ReservedUntilFor_TarihTasmasi_SessizDuzeltilmezHataVerir()
    {
        var sinira = DateTime.SpecifyKind(DateTime.MaxValue.AddHours(-1), DateTimeKind.Utc);

        Assert.Throws<ArgumentOutOfRangeException>(() => ReservationPolicy.ReservedUntilFor(sinira));
    }

    [Fact]
    public void ReservedUntilFor_AllocationOlusturucusuylaUyumludur()
    {
        var olusturma = T.AddMinutes(17);

        var tahsis = new Allocation(3, 5, 20m, olusturma, ReservationPolicy.ReservedUntilFor(olusturma));

        Assert.Equal(olusturma.AddHours(24), tahsis.ReservedUntil);
    }

    // --- Uygulanan durumlar ---

    [Theory]
    [MemberData(nameof(UygulananDurumlar))]
    public void AppliesTo_YalnizcaProposedAcceptedAssigned(AllocationStatus durum, bool beklenen)
    {
        Assert.Equal(beklenen, ReservationPolicy.AppliesTo(durum));
    }

    [Theory]
    [InlineData(AllocationStatus.PickedUp)]
    [InlineData(AllocationStatus.AwaitingConfirmation)]
    public void PickedUpVeSonrasi_OtomatikSureAsimiyaTabiDegildir(AllocationStatus durum)
    {
        Assert.False(ReservationPolicy.AppliesTo(durum));
    }

    [Fact]
    public void TanimsizDurum_SureAsimiyaTabiDegildir_GuvenliYon()
    {
        Assert.False(ReservationPolicy.AppliesTo((AllocationStatus)99));
    }

    // --- Sınır: T−1 tick, T, T+1 tick ---

    [Fact]
    public void IsElapsed_SinirDavranisi()
    {
        Assert.False(ReservationPolicy.IsElapsed(T, T.AddTicks(-1)));
        Assert.True(ReservationPolicy.IsElapsed(T, T));
        Assert.True(ReservationPolicy.IsElapsed(T, T.AddTicks(1)));
    }

    [Fact]
    public void IsElapsed_24SaatSinirinda()
    {
        var son = ReservationPolicy.ReservedUntilFor(T);

        Assert.False(ReservationPolicy.IsElapsed(son, son.AddTicks(-1)));
        Assert.True(ReservationPolicy.IsElapsed(son, son));
        Assert.True(ReservationPolicy.IsElapsed(son, son.AddTicks(1)));
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void IsElapsed_UtcOlmayanZaman_Reddedilir(DateTimeKind kind)
    {
        var yanlis = DateTime.SpecifyKind(T, kind);

        Assert.Throws<ArgumentException>(() => ReservationPolicy.IsElapsed(yanlis, T));
        Assert.Throws<ArgumentException>(() => ReservationPolicy.IsElapsed(T, yanlis));
    }

    // --- Kalem son tarihi ---

    [Fact]
    public void ItemDeadline_IkisiDeBossaNull()
    {
        Assert.Null(ReservationPolicy.ItemDeadline(new DonationItem()));
    }

    [Fact]
    public void ItemDeadline_YalnizcaBiriDoluysaOdur()
    {
        Assert.Equal(T.AddDays(2), ReservationPolicy.ItemDeadline(new DonationItem { ExpiryAt = T.AddDays(2) }));
        Assert.Equal(T.AddDays(1), ReservationPolicy.ItemDeadline(new DonationItem { DeliveryDeadline = T.AddDays(1) }));
    }

    [Fact]
    public void ItemDeadline_IkisiDeDoluysaEnErkenidir()
    {
        Assert.Equal(T.AddDays(1), ReservationPolicy.ItemDeadline(new DonationItem { ExpiryAt = T.AddDays(2), DeliveryDeadline = T.AddDays(1) }));
        Assert.Equal(T.AddHours(3), ReservationPolicy.ItemDeadline(new DonationItem { ExpiryAt = T.AddHours(3), DeliveryDeadline = T.AddDays(1) }));
    }

    [Fact]
    public void ItemDeadline_UtcOlmayanZaman_Reddedilir_VeNullKalemReddedilir()
    {
        var yerel = DateTime.SpecifyKind(T, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => ReservationPolicy.ItemDeadline(new DonationItem { ExpiryAt = yerel }));
        Assert.Throws<ArgumentException>(() => ReservationPolicy.ItemDeadline(new DonationItem { DeliveryDeadline = yerel }));
        Assert.Throws<ArgumentNullException>(() => ReservationPolicy.ItemDeadline(null!));
    }

    [Fact]
    public void ItemDeadline_KalemiDegistirmez()
    {
        var kalem = new DonationItem { Id = 1, ExpiryAt = T.AddDays(2), DeliveryDeadline = T.AddDays(1) };

        _ = ReservationPolicy.ItemDeadline(kalem);

        Assert.Equal(T.AddDays(2), kalem.ExpiryAt);
        Assert.Equal(T.AddDays(1), kalem.DeliveryDeadline);
    }
}
