using FoodCycle.Business.Accounting;
using FoodCycle.Business.Reservations;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Reservations;

/// <summary>DD-40 / DD-24: etkin son tarih, sınır, uygulanan durumlar, kabulde sıfırlanmama ve R-11 bilinen sınırlaması.</summary>
public class ExpirationAssessmentTests
{
    private static readonly DateTime T = TestData.T0;
    private static readonly DateTime Son = T.AddHours(24); // ReservedUntil

    private static Allocation Tahsis(AllocationStatus durum, DateTime? reservedUntil = null, int kalemId = 1, int id = 1) =>
        EntityRebuilder.Rebuild(new AllocationRecord(id, kalemId, 5, 20m, T, reservedUntil ?? Son, durum));

    private static DonationItem Kalem(DateTime? sonKullanma = null, DateTime? teslim = null) =>
        new() { Id = 1, DonationId = 1, TotalQuantity = 30m, ExpiryAt = sonKullanma, DeliveryDeadline = teslim };

    public static TheoryData<AllocationStatus> TabiDurumlar() => new()
    {
        AllocationStatus.Proposed, AllocationStatus.Accepted, AllocationStatus.Assigned
    };

    public static TheoryData<AllocationStatus> TabiOlmayanDurumlar()
    {
        var veri = new TheoryData<AllocationStatus>();
        foreach (var durum in Enum.GetValues<AllocationStatus>().Where(d => !ReservationPolicy.AppliesTo(d)))
        {
            veri.Add(durum);
        }

        return veri;
    }

    // --- Sınır: T−1 tick, T, T+1 tick (Proposed, Accepted, Assigned) ---

    [Theory]
    [MemberData(nameof(TabiDurumlar))]
    public void SonTarihtenBirTickOnce_SuresiDolmamistir(AllocationStatus durum)
    {
        var sonuc = ReservationPolicy.Assess(Tahsis(durum), Kalem(), Son.AddTicks(-1));

        Assert.False(sonuc.DeadlineElapsed);
        Assert.False(sonuc.IsExpirable);
    }

    [Theory]
    [MemberData(nameof(TabiDurumlar))]
    public void TamSonTarihAninda_SuresiDolmustur(AllocationStatus durum)
    {
        var sonuc = ReservationPolicy.Assess(Tahsis(durum), Kalem(), Son);

        Assert.True(sonuc.DeadlineElapsed);
        Assert.True(sonuc.IsExpirable);
    }

    [Theory]
    [MemberData(nameof(TabiDurumlar))]
    public void SonTarihtenBirTickSonra_SuresiDolmustur(AllocationStatus durum)
    {
        var sonuc = ReservationPolicy.Assess(Tahsis(durum), Kalem(), Son.AddTicks(1));

        Assert.True(sonuc.DeadlineElapsed);
        Assert.True(sonuc.IsExpirable);
    }

    // --- PickedUp ve sonrası otomatik düşmez ---

    [Theory]
    [InlineData(AllocationStatus.PickedUp)]
    [InlineData(AllocationStatus.AwaitingConfirmation)]
    public void PickedUpVeAwaitingConfirmation_SureGecseBile_AsladaExpirableDegildir(AllocationStatus durum)
    {
        var sonuc = ReservationPolicy.Assess(Tahsis(durum), Kalem(), Son.AddDays(30));

        Assert.True(sonuc.DeadlineElapsed);
        Assert.False(sonuc.IsExpirable);
    }

    [Theory]
    [MemberData(nameof(TabiOlmayanDurumlar))]
    public void TabiOlmayanHerDurum_ExpirableDegildir(AllocationStatus durum)
    {
        Assert.False(ReservationPolicy.Assess(Tahsis(durum), Kalem(), Son.AddDays(30)).IsExpirable);
    }

    // --- Kabulde ve atamada süre sıfırlanmaz ---

    [Fact]
    public void KabulVeAtamadan_Sonra_SureYenidenBaslamaz()
    {
        var tahsis = new Allocation(1, 5, 20m, T, ReservationPolicy.ReservedUntilFor(T)) { Id = 1 };
        var oncesi = ReservationPolicy.Assess(tahsis, Kalem(), T.AddHours(2));

        tahsis.Accept();
        var kabulSonrasi = ReservationPolicy.Assess(tahsis, Kalem(), T.AddHours(2));
        tahsis.Assign();
        var atamaSonrasi = ReservationPolicy.Assess(tahsis, Kalem(), T.AddHours(2));

        Assert.Equal(T.AddHours(24), tahsis.ReservedUntil);
        Assert.Equal(oncesi.EffectiveDeadlineUtc, kabulSonrasi.EffectiveDeadlineUtc);
        Assert.Equal(oncesi.EffectiveDeadlineUtc, atamaSonrasi.EffectiveDeadlineUtc);
        Assert.Equal(T.AddHours(24), atamaSonrasi.EffectiveDeadlineUtc);
    }

    [Fact]
    public void KabulKaçinciSaattePursaOlsun_SonTarihCreatedAtArti24SaatKalir()
    {
        var tahsis = new Allocation(1, 5, 20m, T, ReservationPolicy.ReservedUntilFor(T)) { Id = 1 };
        tahsis.Accept();

        // 23. saatte kabul edilmiş olsa bile süre, kabulden 24 saat sonra değil CreatedAt + 24 saatte dolar.
        Assert.True(ReservationPolicy.Assess(tahsis, Kalem(), T.AddHours(23)).EffectiveDeadlineUtc == T.AddHours(24));
        Assert.True(ReservationPolicy.Assess(tahsis, Kalem(), T.AddHours(24)).IsExpirable);
    }

    // --- Etkin son tarih: en erken olan ---

    [Fact]
    public void KalemTarihiYoksa_EtkinSonTarihReservedUntildir()
    {
        var sonuc = ReservationPolicy.Assess(Tahsis(AllocationStatus.Proposed), Kalem(), T);

        Assert.Equal(Son, sonuc.EffectiveDeadlineUtc);
        Assert.Equal(ExpirationTrigger.ReservedUntil, sonuc.Trigger);
    }

    [Fact]
    public void KalemTeslimSonTarihiDahaErkenSe_OnuKullanir()
    {
        var sonuc = ReservationPolicy.Assess(Tahsis(AllocationStatus.Accepted), Kalem(teslim: T.AddHours(5)), T.AddHours(5));

        Assert.Equal(T.AddHours(5), sonuc.EffectiveDeadlineUtc);
        Assert.Equal(ExpirationTrigger.ItemDeliveryDeadline, sonuc.Trigger);
        Assert.True(sonuc.IsExpirable);
    }

    [Fact]
    public void KalemSonKullanmaDahaErkenSe_OnuKullanir()
    {
        var sonuc = ReservationPolicy.Assess(Tahsis(AllocationStatus.Assigned), Kalem(sonKullanma: T.AddHours(3)), T.AddHours(2));

        Assert.Equal(T.AddHours(3), sonuc.EffectiveDeadlineUtc);
        Assert.Equal(ExpirationTrigger.ItemExpiryAt, sonuc.Trigger);
        Assert.False(sonuc.IsExpirable);
    }

    [Fact]
    public void KalemTarihleriReservedUntildenGecse_ReservedUntilGecerlidir()
    {
        var sonuc = ReservationPolicy.Assess(Tahsis(AllocationStatus.Proposed), Kalem(sonKullanma: T.AddDays(5), teslim: T.AddDays(3)), T);

        Assert.Equal(Son, sonuc.EffectiveDeadlineUtc);
        Assert.Equal(ExpirationTrigger.ReservedUntil, sonuc.Trigger);
    }

    [Fact]
    public void Esitlikte_OncelikReservedUntilSonraTeslimSonraSonKullanma()
    {
        var reservedEsit = ReservationPolicy.Assess(Tahsis(AllocationStatus.Proposed), Kalem(sonKullanma: Son, teslim: Son), T);
        var teslimSonKullanmaEsit = ReservationPolicy.Assess(Tahsis(AllocationStatus.Proposed), Kalem(sonKullanma: T.AddHours(6), teslim: T.AddHours(6)), T);

        Assert.Equal(ExpirationTrigger.ReservedUntil, reservedEsit.Trigger);
        Assert.Equal(ExpirationTrigger.ItemDeliveryDeadline, teslimSonKullanmaEsit.Trigger);
    }

    [Fact]
    public void KalemSonTarihiGecmisseReservedUntilGecmemisOlsaBile_Expirabledir()
    {
        var sonuc = ReservationPolicy.Assess(Tahsis(AllocationStatus.Proposed), Kalem(teslim: T.AddHours(1)), T.AddHours(1).AddTicks(1));

        Assert.True(sonuc.IsExpirable);
    }

    // --- Girdi doğrulaması ---

    [Fact]
    public void BaskaKaleminTahsisi_ArgumentException()
    {
        Assert.Throws<ArgumentException>(() => ReservationPolicy.Assess(Tahsis(AllocationStatus.Proposed, kalemId: 2), Kalem(), T));
    }

    [Fact]
    public void NullArgumanlar_VeUtcOlmayanZaman_Reddedilir()
    {
        var tahsis = Tahsis(AllocationStatus.Proposed);

        Assert.Throws<ArgumentNullException>(() => ReservationPolicy.Assess(null!, Kalem(), T));
        Assert.Throws<ArgumentNullException>(() => ReservationPolicy.Assess(tahsis, null!, T));
        Assert.Throws<ArgumentException>(() => ReservationPolicy.Assess(tahsis, Kalem(), DateTime.SpecifyKind(T, DateTimeKind.Local)));
        Assert.Throws<ArgumentException>(() => ReservationPolicy.Assess(tahsis, Kalem(sonKullanma: DateTime.SpecifyKind(T.AddDays(1), DateTimeKind.Unspecified)), T));
        Assert.Throws<ArgumentException>(() => ReservationPolicy.Assess(tahsis, Kalem(teslim: DateTime.SpecifyKind(T.AddDays(1), DateTimeKind.Local)), T));
    }

    [Fact]
    public void Assess_TahsisiVeKalemiDegistirmez()
    {
        var tahsis = Tahsis(AllocationStatus.Assigned);
        var kalem = Kalem(sonKullanma: T.AddDays(2), teslim: T.AddDays(1));

        _ = ReservationPolicy.Assess(tahsis, kalem, Son.AddDays(1));

        Assert.Equal(AllocationStatus.Assigned, tahsis.Status);
        Assert.Equal(Son, tahsis.ReservedUntil);
        Assert.Equal(T.AddDays(2), kalem.ExpiryAt);
        Assert.Equal(T.AddDays(1), kalem.DeliveryDeadline);
    }

    // --- R-11: bilinen sınırlama (riski kaldırmaz) ---

    [Fact]
    public void R11_BilinenSinirlama_AssignedDaFizikselAlimKaydedilmedenSureDolarsa_Expirabledir()
    {
        // Gıda fiziksel olarak alınmış olabilir; yazılım bunu bilmez. PickedUp kaydı yoksa süre dolunca tahsis düşürülebilir.
        var assigned = Tahsis(AllocationStatus.Assigned);

        var sonuc = ReservationPolicy.Assess(assigned, Kalem(), Son);

        Assert.True(sonuc.IsExpirable);
    }

    [Fact]
    public void R11_BilinenSinirlama_ExpiredOlunca_MiktarSerbestKalirVeYenidenOnerilebilirGorunur()
    {
        var oncesi = QuantityLedger.ForItem(1, 30m, [AllocationEntry.From(Tahsis(AllocationStatus.Assigned))]);
        var sonrasi = QuantityLedger.ForItem(1, 30m, [AllocationEntry.From(Tahsis(AllocationStatus.Expired))]);

        Assert.Equal(10m, oncesi.Remaining);
        Assert.Equal(30m, sonrasi.Remaining);
    }

    [Fact]
    public void R11_PickedUpKaydedildiktenSonra_StokIadesiYokVeSureAsimiYoktur()
    {
        var pickedUp = Tahsis(AllocationStatus.PickedUp);

        Assert.False(ReservationPolicy.Assess(pickedUp, Kalem(), Son.AddDays(10)).IsExpirable);
        Assert.Equal(10m, QuantityLedger.ForItem(1, 30m, [AllocationEntry.From(pickedUp)]).Remaining);
    }
}
