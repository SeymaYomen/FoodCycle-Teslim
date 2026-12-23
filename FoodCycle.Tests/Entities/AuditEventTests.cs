using System.Reflection;
using FoodCycle.Entities.Audit;

namespace FoodCycle.Tests.Entities;

public class AuditEventTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static AuditEvent Yeni() => new("Allocation", 17, "Cancel", 3, T0, "Admin iptali: ürün bozuldu");

    // --- Oluşturma ---

    [Fact]
    public void GecerliOlusturma_ButunAlanlariAtarVeIdSifirdir()
    {
        var olay = Yeni();

        Assert.Equal(0, olay.Id);
        Assert.Equal("Allocation", olay.EntityType);
        Assert.Equal(17, olay.EntityId);
        Assert.Equal("Cancel", olay.Action);
        Assert.Equal(3, olay.ActorId);
        Assert.Equal(T0, olay.Timestamp);
        Assert.Equal(DateTimeKind.Utc, olay.Timestamp.Kind);
        Assert.Equal("Admin iptali: ürün bozuldu", olay.Description);
    }

    [Fact]
    public void Id_NegatifReddedilirSifirVePozitifKabulEdilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AuditEvent("Allocation", 17, "Cancel", 3, T0, "x") { Id = -1 });
        Assert.Equal(0, new AuditEvent("Allocation", 17, "Cancel", 3, T0, "x") { Id = 0 }.Id);
        Assert.Equal(41, new AuditEvent("Allocation", 17, "Cancel", 3, T0, "x") { Id = 41 }.Id);
    }

    // --- Kimlikler ---

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SifirVeyaNegatifEntityId_ReddedilirVeParametreAdiKorunur(int entityId)
    {
        var hata = Assert.Throws<ArgumentOutOfRangeException>(() => new AuditEvent("Allocation", entityId, "Cancel", 3, T0, "x"));

        Assert.Equal("entityId", hata.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SifirVeyaNegatifActorId_ReddedilirVeParametreAdiKorunur(int actorId)
    {
        var hata = Assert.Throws<ArgumentOutOfRangeException>(() => new AuditEvent("Allocation", 17, "Cancel", actorId, T0, "x"));

        Assert.Equal("actorId", hata.ParamName);
    }

    // --- Metin alanları ---

    public static IEnumerable<object[]> MetinAlanlari() =>
        new[] { "entityType", "action", "description" }.Select(ad => new object[] { ad });

    private static AuditEvent MetinleOlustur(string alan, string? deger) => alan switch
    {
        "entityType" => new AuditEvent(deger!, 17, "Cancel", 3, T0, "x"),
        "action" => new AuditEvent("Allocation", 17, deger!, 3, T0, "x"),
        "description" => new AuditEvent("Allocation", 17, "Cancel", 3, T0, deger!),
        _ => throw new ArgumentOutOfRangeException(nameof(alan))
    };

    [Theory]
    [MemberData(nameof(MetinAlanlari))]
    public void NullMetin_ArgumentNullExceptionUretirVeParametreAdiKorunur(string alan)
    {
        var hata = Assert.Throws<ArgumentNullException>(() => MetinleOlustur(alan, null));

        Assert.Equal(alan, hata.ParamName);
    }

    [Theory]
    [InlineData("entityType", "")]
    [InlineData("entityType", "   ")]
    [InlineData("action", "")]
    [InlineData("action", "\t \n")]
    [InlineData("description", "")]
    [InlineData("description", "   ")]
    public void BosVeyaYalnizcaBoslukMetin_ArgumentExceptionUretirVeParametreAdiKorunur(string alan, string deger)
    {
        var hata = Assert.Throws<ArgumentException>(() => MetinleOlustur(alan, deger));

        Assert.Equal(alan, hata.ParamName);
    }

    [Fact]
    public void Metinler_KirpilmadanVeDonusturulmedenAynenSaklanir()
    {
        var olay = new AuditEvent("  Allocation ", 17, " CANCEL\t", 3, T0, "  Gerekçe:  Ürün BOZULDU \n");

        Assert.Equal("  Allocation ", olay.EntityType);
        Assert.Equal(" CANCEL\t", olay.Action);
        Assert.Equal("  Gerekçe:  Ürün BOZULDU \n", olay.Description);
    }

    // --- Zaman ---

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void UtcOlmayanZaman_ReddedilirVeParametreAdiKorunur(DateTimeKind kind)
    {
        var hata = Assert.Throws<ArgumentException>(() => new AuditEvent("Allocation", 17, "Cancel", 3, DateTime.SpecifyKind(T0, kind), "x"));

        Assert.Equal("timestampUtc", hata.ParamName);
    }

    // --- Değişmezlik ve tip yapısı ---

    [Fact]
    public void Ozellikler_OlusturmaSonrasiDisaridanDegistirilemez()
    {
        var ozellikler = typeof(AuditEvent).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var ad in new[] { "EntityType", "EntityId", "Action", "ActorId", "Timestamp", "Description" })
        {
            var set = ozellikler.Single(p => p.Name == ad).SetMethod;
            Assert.True(set is null || !set.IsPublic, $"{ad} dışarıdan atanabilir olmamalı.");
        }

        var id = ozellikler.Single(p => p.Name == "Id").SetMethod!;
        Assert.Contains(id.ReturnParameter.GetRequiredCustomModifiers(), m => m.Name == "IsExternalInit");
        Assert.Equal(
            ["Action", "ActorId", "Description", "EntityId", "EntityType", "Id", "Timestamp"],
            ozellikler.Select(p => p.Name).Order().ToArray());
    }

    [Fact]
    public void GenelMetotYoktur_UpdateDeleteResetSetDescriptionDahil()
    {
        var metotlar = typeof(AuditEvent)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name)
            .ToArray();

        Assert.Empty(metotlar);
    }

    [Fact]
    public void Sinif_MuhurluBirSinifTirRecordDegildirVeDegerEsitligiYoktur()
    {
        var tip = typeof(AuditEvent);

        Assert.True(tip.IsSealed);
        Assert.True(tip.IsClass);
        Assert.Null(tip.GetMethod("<Clone>$"));
        Assert.Null(tip.GetProperty("EqualityContract", BindingFlags.NonPublic | BindingFlags.Instance));
        Assert.Equal(typeof(object), tip.GetMethod("Equals", [typeof(object)])!.DeclaringType);
        Assert.Equal(typeof(object), tip.GetMethod("GetHashCode", Type.EmptyTypes)!.DeclaringType);
    }

    [Fact]
    public void Ozellik_TurleriBasitTurlerdirDigerEntitiesNesnesiTutulmaz()
    {
        var turler = typeof(AuditEvent).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.PropertyType);

        Assert.All(turler, t => Assert.True(t == typeof(int) || t == typeof(string) || t == typeof(DateTime), $"{t.Name} beklenmeyen tür."));
    }

    // --- Bağımsızlık ---

    [Fact]
    public void AyniIcerigeSahipIkiOlay_BagimsizNesnelerdirVeDegerEsitligiYoktur()
    {
        var birinci = Yeni();
        var ikinci = Yeni();

        Assert.NotSame(birinci, ikinci);
        Assert.False(birinci.Equals(ikinci));
        Assert.NotEqual(birinci, ikinci);
    }

    [Fact]
    public void IkiOlay_BirbirindenBagimsizIdAlir()
    {
        var birinci = new AuditEvent("Allocation", 17, "Accept", 3, T0, "x") { Id = 1 };
        var ikinci = new AuditEvent("Allocation", 17, "Accept", 3, T0, "x") { Id = 2 };

        Assert.Equal(1, birinci.Id);
        Assert.Equal(2, ikinci.Id);
    }
}
