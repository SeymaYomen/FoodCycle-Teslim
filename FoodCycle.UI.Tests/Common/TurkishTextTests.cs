using System.ComponentModel;
using FoodCycle.Business.Auditing;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Tests.Common;

/// <summary>NFR-05: işlem geçmişi ve talep alanı adları Türkçedir; denetim kaydında saklanan sabitler değişmez.</summary>
public sealed class TurkishTextTests
{
    [Fact]
    public void HerDenetimEyleminin_TurkceAdiVardir() =>
        Assert.All(AuditActions.All, action => Assert.NotEqual(action, DisplayNames.AuditAction(action)));

    [Fact]
    public void HerDenetimKayitTurunun_TurkceAdiVardir() =>
        Assert.All(AuditEntityTypes.All, type => Assert.NotEqual(type, DisplayNames.AuditEntity(type)));

    [Fact]
    public void IslemGecmisiSatiri_TurkceAdlariGosterir()
    {
        var row = AuditRow.From(new AuditEventView(
            1, AuditEntityTypes.Allocation, 2, AuditActions.PickUp, 3, "Gönüllü", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), "-"));

        Assert.Equal("Tahsis", row.EntityType);
        Assert.Equal("Teslim alma", row.Action);
    }

    [Fact]
    public void TalepListesindekiTarihSutunu_IletiyleAyniAdiTasir()
    {
        var name = typeof(NeedRow).GetProperty(nameof(NeedRow.RequiredBy))!
            .GetCustomAttributes(typeof(DisplayNameAttribute), false).Cast<DisplayNameAttribute>().Single().DisplayName;

        Assert.Equal("Gerekli tarih", name);
    }
}
