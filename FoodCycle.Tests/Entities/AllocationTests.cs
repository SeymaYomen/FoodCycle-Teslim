using System.Reflection;
using FoodCycle.Entities.Allocations;

namespace FoodCycle.Tests.Entities;

public class AllocationTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static Allocation Yeni() => new(3, 5, 20m, T0, T0.AddHours(24));

    // Hedef duruma yalnızca genel geçiş metotlarıyla ulaşılır.
    private static Allocation Durumda(AllocationStatus durum)
    {
        var tahsis = Yeni();
        foreach (var adim in Yol(durum))
        {
            Uygula(tahsis, adim);
        }

        return tahsis;
    }

    private static string[] Yol(AllocationStatus durum) => durum switch
    {
        AllocationStatus.Proposed => [],
        AllocationStatus.Accepted => ["Accept"],
        AllocationStatus.Assigned => ["Accept", "Assign"],
        AllocationStatus.PickedUp => ["Accept", "Assign", "MarkPickedUp"],
        AllocationStatus.AwaitingConfirmation => ["Accept", "Assign", "MarkPickedUp", "MarkDroppedOff"],
        AllocationStatus.Delivered => ["Accept", "Assign", "MarkPickedUp", "MarkDroppedOff", "Confirm"],
        AllocationStatus.Rejected => ["Reject"],
        AllocationStatus.Cancelled => ["Cancel"],
        AllocationStatus.Expired => ["Expire"],
        AllocationStatus.DeliveryFailed => ["Accept", "Assign", "MarkPickedUp", "FailDelivery"],
        _ => throw new ArgumentOutOfRangeException(nameof(durum))
    };

    private static void Uygula(Allocation tahsis, string metot)
    {
        switch (metot)
        {
            case "Accept": tahsis.Accept(); break;
            case "Assign": tahsis.Assign(); break;
            case "MarkPickedUp": tahsis.MarkPickedUp(); break;
            case "MarkDroppedOff": tahsis.MarkDroppedOff(); break;
            case "Confirm": tahsis.Confirm(); break;
            case "Reject": tahsis.Reject(); break;
            case "Cancel": tahsis.Cancel(); break;
            case "Expire": tahsis.Expire(); break;
            case "FailDelivery": tahsis.FailDelivery(); break;
            default: throw new ArgumentOutOfRangeException(nameof(metot));
        }
    }

    // Belgedeki (allocation-state.puml, DD-39) on dört izinli geçiş; testin bağımsız beklentisidir.
    private static readonly (string Metot, AllocationStatus Kaynak, AllocationStatus Hedef)[] IzinliGecisler =
    [
        ("Accept", AllocationStatus.Proposed, AllocationStatus.Accepted),
        ("Assign", AllocationStatus.Accepted, AllocationStatus.Assigned),
        ("MarkPickedUp", AllocationStatus.Assigned, AllocationStatus.PickedUp),
        ("MarkDroppedOff", AllocationStatus.PickedUp, AllocationStatus.AwaitingConfirmation),
        ("Confirm", AllocationStatus.AwaitingConfirmation, AllocationStatus.Delivered),
        ("Reject", AllocationStatus.Proposed, AllocationStatus.Rejected),
        ("Cancel", AllocationStatus.Proposed, AllocationStatus.Cancelled),
        ("Cancel", AllocationStatus.Accepted, AllocationStatus.Cancelled),
        ("Cancel", AllocationStatus.Assigned, AllocationStatus.Cancelled),
        ("Expire", AllocationStatus.Proposed, AllocationStatus.Expired),
        ("Expire", AllocationStatus.Accepted, AllocationStatus.Expired),
        ("Expire", AllocationStatus.Assigned, AllocationStatus.Expired),
        ("FailDelivery", AllocationStatus.PickedUp, AllocationStatus.DeliveryFailed),
        ("FailDelivery", AllocationStatus.AwaitingConfirmation, AllocationStatus.DeliveryFailed)
    ];

    private static readonly string[] Metotlar =
        ["Accept", "Assign", "MarkPickedUp", "MarkDroppedOff", "Confirm", "Reject", "Cancel", "Expire", "FailDelivery"];

    private static readonly AllocationStatus[] Terminaller =
        [AllocationStatus.Delivered, AllocationStatus.Rejected, AllocationStatus.Cancelled, AllocationStatus.Expired, AllocationStatus.DeliveryFailed];

    private static IEnumerable<(string Metot, AllocationStatus Durum)> TumKombinasyonlar() =>
        from metot in Metotlar
        from durum in Enum.GetValues<AllocationStatus>()
        select (metot, durum);

    private static bool Izinli(string metot, AllocationStatus durum) =>
        IzinliGecisler.Any(g => g.Metot == metot && g.Kaynak == durum);

    public static IEnumerable<object[]> IzinsizGecisVerisi() =>
        TumKombinasyonlar().Where(k => !Izinli(k.Metot, k.Durum)).Select(k => new object[] { k.Metot, k.Durum });

    public static IEnumerable<object[]> IzinliGecisVerisi() =>
        IzinliGecisler.Select(g => new object[] { g.Metot, g.Kaynak, g.Hedef });

    // --- Oluşturma ---

    [Fact]
    public void GecerliOlusturma_VarsayilanlariAtar()
    {
        var tahsis = Yeni();

        Assert.Equal(0, tahsis.Id);
        Assert.Equal(3, tahsis.DonationItemId);
        Assert.Equal(5, tahsis.NeedRequestId);
        Assert.Equal(20m, tahsis.Quantity);
        Assert.Equal(AllocationStatus.Proposed, tahsis.Status);
        Assert.Equal(T0, tahsis.CreatedAt);
        Assert.Equal(T0.AddHours(24), tahsis.ReservedUntil);
        Assert.True(tahsis.IsActiveReservation);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(-1, 5)]
    [InlineData(3, 0)]
    [InlineData(3, -1)]
    public void SifirVeyaNegatifKimlik_Reddedilir(int kalemId, int talepId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Allocation(kalemId, talepId, 1m, T0, T0));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-0,5")]
    public void SifirVeyaNegatifMiktar_Reddedilir(string miktar)
    {
        var deger = decimal.Parse(miktar, System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));

        Assert.Throws<ArgumentOutOfRangeException>(() => new Allocation(3, 5, deger, T0, T0));
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void UtcOlmayanZamanlar_Reddedilir(DateTimeKind kind)
    {
        var utcDegil = DateTime.SpecifyKind(T0, kind);

        Assert.Throws<ArgumentException>(() => new Allocation(3, 5, 1m, utcDegil, T0));
        Assert.Throws<ArgumentException>(() => new Allocation(3, 5, 1m, T0, utcDegil));
    }

    [Fact]
    public void ReservedUntil_CreatedAtOncesiOlsaDaKabulEdilir()
    {
        var tahsis = new Allocation(3, 5, 1m, T0, T0.AddDays(-1));

        Assert.Equal(T0.AddDays(-1), tahsis.ReservedUntil);
    }

    [Fact]
    public void Id_NegatifReddedilirSifirVePozitifKabulEdilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Allocation(3, 5, 1m, T0, T0) { Id = -1 });
        Assert.Equal(0, new Allocation(3, 5, 1m, T0, T0) { Id = 0 }.Id);
        Assert.Equal(41, new Allocation(3, 5, 1m, T0, T0) { Id = 41 }.Id);
    }

    [Theory]
    [InlineData("2,5")]
    [InlineData("0,001")]
    [InlineData("20")]
    public void PozitifMiktar_OndalikliOlsaDaKabulEdilirVeBirimDenetlenmez(string miktar)
    {
        var deger = decimal.Parse(miktar, System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));

        var tahsis = new Allocation(3, 5, deger, T0, T0);

        Assert.Equal(deger, tahsis.Quantity);
        Assert.DoesNotContain(typeof(Allocation).GetProperties(), p => p.Name == "Unit");
    }

    // --- Geçişler ---

    [Fact]
    public void AnaIsAkisi_BesGecisleDeliveredOlur()
    {
        var tahsis = Yeni();

        tahsis.Accept();
        Assert.Equal(AllocationStatus.Accepted, tahsis.Status);
        tahsis.Assign();
        Assert.Equal(AllocationStatus.Assigned, tahsis.Status);
        tahsis.MarkPickedUp();
        Assert.Equal(AllocationStatus.PickedUp, tahsis.Status);
        tahsis.MarkDroppedOff();
        Assert.Equal(AllocationStatus.AwaitingConfirmation, tahsis.Status);
        tahsis.Confirm();
        Assert.Equal(AllocationStatus.Delivered, tahsis.Status);
    }

    [Fact]
    public void Proposed_RejectedOlabilir()
    {
        var tahsis = Yeni();

        tahsis.Reject();

        Assert.Equal(AllocationStatus.Rejected, tahsis.Status);
    }

    [Theory]
    [InlineData(AllocationStatus.Proposed)]
    [InlineData(AllocationStatus.Accepted)]
    [InlineData(AllocationStatus.Assigned)]
    public void ErkenAsamalar_CancelledOlabilir(AllocationStatus baslangic)
    {
        var tahsis = Durumda(baslangic);

        tahsis.Cancel();

        Assert.Equal(AllocationStatus.Cancelled, tahsis.Status);
    }

    [Theory]
    [InlineData(AllocationStatus.Proposed)]
    [InlineData(AllocationStatus.Accepted)]
    [InlineData(AllocationStatus.Assigned)]
    public void ErkenAsamalar_ExpiredOlabilir(AllocationStatus baslangic)
    {
        var tahsis = Durumda(baslangic);

        tahsis.Expire();

        Assert.Equal(AllocationStatus.Expired, tahsis.Status);
    }

    // --- Geçiş matrisi: on durum x dokuz metot ---

    [Fact]
    public void GecisMatrisi_OnDurumDokuzMetotOnDortIzinli()
    {
        Assert.Equal(10, Enum.GetValues<AllocationStatus>().Length);
        Assert.Equal(9, Metotlar.Length);
        Assert.Equal(90, TumKombinasyonlar().Count());
        Assert.Equal(14, IzinliGecisler.Length);
        Assert.Equal(14, TumKombinasyonlar().Count(k => Izinli(k.Metot, k.Durum)));
        Assert.Equal(76, IzinsizGecisVerisi().Count());
        Assert.Equal(5, Terminaller.Length);
    }

    [Theory]
    [MemberData(nameof(IzinliGecisVerisi))]
    public void IzinliGecis_HedefDurumaGecirir(string metot, AllocationStatus kaynak, AllocationStatus hedef)
    {
        var tahsis = Durumda(kaynak);

        Uygula(tahsis, metot);

        Assert.Equal(hedef, tahsis.Status);
    }

    [Theory]
    [MemberData(nameof(IzinsizGecisVerisi))]
    public void IzinsizGecis_ReddedilirVeDurumDegismez(string metot, AllocationStatus kaynak)
    {
        var tahsis = Durumda(kaynak);

        Assert.Throws<InvalidOperationException>(() => Uygula(tahsis, metot));
        Assert.Equal(kaynak, tahsis.Status);
    }

    [Theory]
    [InlineData(AllocationStatus.Delivered)]
    [InlineData(AllocationStatus.Rejected)]
    [InlineData(AllocationStatus.Cancelled)]
    [InlineData(AllocationStatus.Expired)]
    [InlineData(AllocationStatus.DeliveryFailed)]
    public void TerminalDurum_HicbirGecisYapilamaz(AllocationStatus terminal)
    {
        Assert.Contains(terminal, Terminaller);
        foreach (var metot in Metotlar)
        {
            var tahsis = Durumda(terminal);

            Assert.Throws<InvalidOperationException>(() => Uygula(tahsis, metot));
            Assert.Equal(terminal, tahsis.Status);
        }
    }

    [Fact]
    public void IkinciOnay_ReddedilirVeDeliveredKalir()
    {
        var tahsis = Durumda(AllocationStatus.Delivered);

        Assert.Throws<InvalidOperationException>(tahsis.Confirm);
        Assert.Equal(AllocationStatus.Delivered, tahsis.Status);
    }

    [Theory]
    [InlineData(AllocationStatus.PickedUp)]
    [InlineData(AllocationStatus.AwaitingConfirmation)]
    public void FizikselTeslimSonrasi_CancelVeExpireReddedilir(AllocationStatus durum)
    {
        var tahsis = Durumda(durum);

        Assert.Throws<InvalidOperationException>(tahsis.Cancel);
        Assert.Throws<InvalidOperationException>(tahsis.Expire);
        Assert.Equal(durum, tahsis.Status);
        Assert.True(tahsis.IsActiveReservation);
    }

    // --- IsActiveReservation ---

    [Theory]
    [InlineData(AllocationStatus.Proposed, true)]
    [InlineData(AllocationStatus.Accepted, true)]
    [InlineData(AllocationStatus.Assigned, true)]
    [InlineData(AllocationStatus.PickedUp, true)]
    [InlineData(AllocationStatus.AwaitingConfirmation, true)]
    [InlineData(AllocationStatus.Delivered, false)]
    [InlineData(AllocationStatus.Rejected, false)]
    [InlineData(AllocationStatus.Cancelled, false)]
    [InlineData(AllocationStatus.Expired, false)]
    [InlineData(AllocationStatus.DeliveryFailed, false)]
    public void IsActiveReservation_OnDurumdaDogruDegerVerir(AllocationStatus durum, bool beklenen)
    {
        Assert.Equal(beklenen, Durumda(durum).IsActiveReservation);
    }

    [Fact]
    public void AllocationStatus_OnDegerdirYeniDurumSondadirVeMevcutDegerlerKorunur()
    {
        Assert.Equal(
            ["Proposed", "Accepted", "Assigned", "PickedUp", "AwaitingConfirmation", "Delivered", "Rejected", "Cancelled", "Expired", "DeliveryFailed"],
            Enum.GetNames<AllocationStatus>());
        Assert.Equal(
            [0, 1, 2, 3, 4, 5, 6, 7, 8, 9],
            Enum.GetValues<AllocationStatus>().Select(d => (int)d).ToArray());
    }

    // --- Kapsülleme ve bağımsızlık ---

    [Fact]
    public void Status_Miktar_VeIliskiKimlikleriDisaridanDegistirilemez()
    {
        var ozellikler = typeof(Allocation).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var ad in new[] { "Status", "Quantity", "DonationItemId", "NeedRequestId", "CreatedAt", "ReservedUntil", "IsActiveReservation" })
        {
            var set = ozellikler.Single(p => p.Name == ad).SetMethod;
            Assert.True(set is null || !set.IsPublic, $"{ad} dışarıdan atanabilir olmamalı.");
        }

        var id = ozellikler.Single(p => p.Name == "Id").SetMethod!;
        Assert.Contains(id.ReturnParameter.GetRequiredCustomModifiers(), m => m.Name == "IsExternalInit");
    }

    [Fact]
    public void GenelMetotlar_YalnizcaDokuzGecisMetodudur()
    {
        var metotlar = typeof(Allocation)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name)
            .Order()
            .ToArray();

        Assert.Equal(Metotlar.Order().ToArray(), metotlar);
    }

    [Fact]
    public void IkiTahsis_DurumlariBirbirindenBagimsizdir()
    {
        var birinci = Yeni();
        var ikinci = Yeni();

        birinci.Accept();
        birinci.Assign();
        ikinci.Reject();

        Assert.Equal(AllocationStatus.Assigned, birinci.Status);
        Assert.Equal(AllocationStatus.Rejected, ikinci.Status);
        Assert.True(birinci.IsActiveReservation);
        Assert.False(ikinci.IsActiveReservation);
    }
}
