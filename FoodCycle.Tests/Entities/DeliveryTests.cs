using System.Reflection;
using FoodCycle.Entities.Allocations;

namespace FoodCycle.Tests.Entities;

public class DeliveryTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static readonly string[] Islemler = ["AssignVolunteer", "RecordPickUp", "RecordDropOff", "RecordConfirmation"];

    private static Delivery Yeni() => new(7);

    // Aşama: 0 boş, 1 atanmış, 2 teslim alınmış, 3 bırakılmış, 4 onaylanmış. Yalnızca genel metotlar kullanılır.
    private static Delivery Asamada(int asama)
    {
        var teslimat = Yeni();
        for (var i = 0; i < asama; i++)
        {
            Uygula(teslimat, Islemler[i], T0.AddMinutes(i));
        }

        return teslimat;
    }

    private static void Uygula(Delivery teslimat, string islem, DateTime zaman)
    {
        switch (islem)
        {
            case "AssignVolunteer": teslimat.AssignVolunteer(11, zaman); break;
            case "RecordPickUp": teslimat.RecordPickUp(zaman); break;
            case "RecordDropOff": teslimat.RecordDropOff(zaman); break;
            case "RecordConfirmation": teslimat.RecordConfirmation(zaman); break;
            default: throw new ArgumentOutOfRangeException(nameof(islem));
        }
    }

    private static (int? Gonullu, DateTime? Atama, DateTime? Alim, DateTime? Birakma, DateTime? Onay) Goruntu(Delivery d) =>
        (d.VolunteerId, d.AssignedAt, d.PickedUpAt, d.DropOffAt, d.ConfirmedAt);

    public static IEnumerable<object[]> IslemAsamaMatrisi() =>
        from islem in Enumerable.Range(0, Islemler.Length)
        from asama in Enumerable.Range(0, 5)
        select new object[] { Islemler[islem], asama, islem == asama };

    public static IEnumerable<object[]> UtcOlmayanZamanlar() =>
        from islem in Enumerable.Range(0, Islemler.Length)
        from kind in new[] { DateTimeKind.Local, DateTimeKind.Unspecified }
        select new object[] { Islemler[islem], islem, kind };

    // --- Oluşturma ---

    [Fact]
    public void GecerliOlusturma_KaydedilmemisVeAlanlarBostur()
    {
        var teslimat = Yeni();

        Assert.Equal(0, teslimat.Id);
        Assert.Equal(7, teslimat.AllocationId);
        Assert.Equal((null, null, null, null, null), Goruntu(teslimat));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SifirVeyaNegatifAllocationId_Reddedilir(int allocationId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Delivery(allocationId));
    }

    [Fact]
    public void Id_NegatifReddedilirSifirVePozitifKabulEdilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Delivery(7) { Id = -1 });
        Assert.Equal(0, new Delivery(7) { Id = 0 }.Id);
        Assert.Equal(25, new Delivery(7) { Id = 25 }.Id);
    }

    // --- Gönüllü ataması ---

    [Fact]
    public void AssignVolunteer_GonulluVeAtamaZamaniniBirlikteYazar()
    {
        var teslimat = Yeni();

        teslimat.AssignVolunteer(11, T0);

        Assert.Equal(11, teslimat.VolunteerId);
        Assert.Equal(T0, teslimat.AssignedAt);
        Assert.Null(teslimat.PickedUpAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SifirVeyaNegatifVolunteerId_ReddedilirVeAlanlarBosKalir(int volunteerId)
    {
        var teslimat = Yeni();

        Assert.Throws<ArgumentOutOfRangeException>(() => teslimat.AssignVolunteer(volunteerId, T0));
        Assert.Equal((null, null, null, null, null), Goruntu(teslimat));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    public void IkinciGonulluAtamasi_ReddedilirVeIlkAtamaKorunur(int ikinciGonullu)
    {
        var teslimat = Yeni();
        teslimat.AssignVolunteer(11, T0);

        Assert.Throws<InvalidOperationException>(() => teslimat.AssignVolunteer(ikinciGonullu, T0.AddHours(1)));

        Assert.Equal(11, teslimat.VolunteerId);
        Assert.Equal(T0, teslimat.AssignedAt);
    }

    // --- UTC ---

    [Theory]
    [MemberData(nameof(UtcOlmayanZamanlar))]
    public void UtcOlmayanZaman_HerMetotundaReddedilirVeDegerlerKorunur(string islem, int asama, DateTimeKind kind)
    {
        var teslimat = Asamada(asama);
        var onceki = Goruntu(teslimat);

        Assert.Throws<ArgumentException>(() => Uygula(teslimat, islem, DateTime.SpecifyKind(T0, kind)));

        Assert.Equal(onceki, Goruntu(teslimat));
    }

    // --- İşlem sırası ---

    [Fact]
    public void DogruSira_DortIslemiTamamlar()
    {
        var teslimat = Yeni();

        teslimat.AssignVolunteer(11, T0);
        teslimat.RecordPickUp(T0.AddHours(1));
        teslimat.RecordDropOff(T0.AddHours(2));
        teslimat.RecordConfirmation(T0.AddHours(3));

        Assert.Equal((11, T0, T0.AddHours(1), T0.AddHours(2), T0.AddHours(3)), Goruntu(teslimat));
    }

    [Theory]
    [MemberData(nameof(IslemAsamaMatrisi))]
    public void DortIslemBesAsama_YalnizcaKendiAsamasindaBasarilidir(string islem, int asama, bool beklenenBasari)
    {
        var teslimat = Asamada(asama);
        var onceki = Goruntu(teslimat);

        if (beklenenBasari)
        {
            Uygula(teslimat, islem, T0.AddDays(1));
            Assert.NotEqual(onceki, Goruntu(teslimat));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => Uygula(teslimat, islem, T0.AddDays(1)));
            Assert.Equal(onceki, Goruntu(teslimat));
        }
    }

    [Theory]
    [InlineData("RecordPickUp", 2)]
    [InlineData("RecordDropOff", 3)]
    [InlineData("RecordConfirmation", 4)]
    public void TekrarlananIslem_ReddedilirVeIlkDegerKorunur(string islem, int asama)
    {
        var teslimat = Asamada(asama);
        var onceki = Goruntu(teslimat);

        Assert.Throws<InvalidOperationException>(() => Uygula(teslimat, islem, T0.AddDays(5)));

        Assert.Equal(onceki, Goruntu(teslimat));
    }

    [Fact]
    public void IlerleyenIslemler_OncekiZamanlariDegistirmez()
    {
        var teslimat = Asamada(2);
        var atama = teslimat.AssignedAt;
        var alim = teslimat.PickedUpAt;

        teslimat.RecordDropOff(T0.AddHours(5));

        Assert.Equal(atama, teslimat.AssignedAt);
        Assert.Equal(alim, teslimat.PickedUpAt);
        Assert.Equal(11, teslimat.VolunteerId);
    }

    // --- Zaman değerleri: belgelenmemiş kronolojik kural yok ---

    [Fact]
    public void AyniUtcZaman_FarkliOlaylardaKullanilabilir()
    {
        var teslimat = Yeni();

        teslimat.AssignVolunteer(11, T0);
        teslimat.RecordPickUp(T0);
        teslimat.RecordDropOff(T0);
        teslimat.RecordConfirmation(T0);

        Assert.Equal((11, T0, T0, T0, T0), Goruntu(teslimat));
    }

    [Fact]
    public void FarkliZamanDegerleri_BuyuklukSirasinaGoreReddedilmez()
    {
        var teslimat = Yeni();

        teslimat.AssignVolunteer(11, T0.AddHours(10));
        teslimat.RecordPickUp(T0.AddHours(5));
        teslimat.RecordDropOff(T0.AddHours(1));
        teslimat.RecordConfirmation(T0.AddHours(-3));

        Assert.Equal(T0.AddHours(-3), teslimat.ConfirmedAt);
    }

    // --- Kapsülleme ve sorumluluk sınırı ---

    [Fact]
    public void Ozellikler_DisaridanDegistirilemez()
    {
        var ozellikler = typeof(Delivery).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var ad in new[] { "AllocationId", "VolunteerId", "AssignedAt", "PickedUpAt", "DropOffAt", "ConfirmedAt" })
        {
            var set = ozellikler.Single(p => p.Name == ad).SetMethod;
            Assert.True(set is null || !set.IsPublic, $"{ad} dışarıdan atanabilir olmamalı.");
        }

        var id = ozellikler.Single(p => p.Name == "Id").SetMethod!;
        Assert.Contains(id.ReturnParameter.GetRequiredCustomModifiers(), m => m.Name == "IsExternalInit");
    }

    [Fact]
    public void GenelMetotlar_YalnizcaDortKayitMetodudur()
    {
        var metotlar = typeof(Delivery)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name)
            .Order()
            .ToArray();

        Assert.Equal(Islemler.Order().ToArray(), metotlar);
    }

    [Fact]
    public void Delivery_DurumVeyaAllocationNesnesiTutmaz()
    {
        var ozellikler = typeof(Delivery).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        Assert.DoesNotContain(ozellikler, p => p.Name is "Status" or "IsOpenTask");
        Assert.DoesNotContain(ozellikler, p => p.PropertyType == typeof(Allocation) || p.PropertyType == typeof(AllocationStatus));
        Assert.Equal(
            ["AllocationId", "AssignedAt", "ConfirmedAt", "DropOffAt", "Id", "PickedUpAt", "VolunteerId"],
            ozellikler.Select(p => p.Name).Order().ToArray());
    }

    [Fact]
    public void IkiTeslimat_BirbirindenBagimsizdir()
    {
        var birinci = new Delivery(7);
        var ikinci = new Delivery(8);

        birinci.AssignVolunteer(11, T0);
        birinci.RecordPickUp(T0);

        Assert.Equal(11, birinci.VolunteerId);
        Assert.Null(ikinci.VolunteerId);
        Assert.Null(ikinci.AssignedAt);
        Assert.Null(ikinci.PickedUpAt);
    }
}
