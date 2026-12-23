using FoodCycle.Business.Reporting;
using FoodCycle.UI.Common;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Reporting;

namespace FoodCycle.UI.Tests.Reporting;

/// <summary>DD-55: PDF'e yazılacak içeriğin rapor kapsamından türetilmesi (çizim ve dosya olmadan).</summary>
[Trait("Katman", "UI")]
public sealed class ReportDocumentTests
{
    [Theory]
    [InlineData(ReportScope.All, new[] { "Ürünler", "İhtiyaçlar", "Onaylı teslimatlar", "Tahsis durumları", "Kullanıcılar" })]
    [InlineData(ReportScope.OwnDonations, new[] { "Ürünler", "Onaylı teslimatlar", "Tahsis durumları" })]
    [InlineData(ReportScope.OwnNeedRequests, new[] { "İhtiyaçlar", "Onaylı teslimatlar", "Tahsis durumları" })]
    [InlineData(ReportScope.OwnDeliveries, new[] { "Onaylı teslimatlar", "Tahsis durumları" })]
    public void Tablolar_YalnizcaRaporKapsamindakilerdir(ReportScope scope, string[] titles)
    {
        // Kapsam dışı satır rapora yanlışlıkla girse bile tablosu belgeye eklenmez.
        var document = ReportDocument.From(SampleReports.Admin(1) with { Scope = scope });

        Assert.Equal(titles, document.Tables.Select(table => table.Title));
        Assert.All(document.Tables, table => Assert.All(table.Rows, row => Assert.Equal(table.Columns.Count, row.Count)));
    }

    [Fact]
    public void GonulluAdiVerilmemisse_GonulluSutunuVeKimligiYazilmaz()
    {
        var report = SampleReports.Admin(1);
        var hidden = report with { ConfirmedDeliveries = [report.ConfirmedDeliveries[0] with { VolunteerId = 987654, VolunteerName = null }] };

        var table = ReportDocument.From(hidden).Tables.Single(t => t.Title == "Onaylı teslimatlar");

        Assert.DoesNotContain(table.Columns, column => column.Caption.Contains("Gönüllü", StringComparison.Ordinal));
        Assert.DoesNotContain(table.Rows[0], cell => cell.Contains("987", StringComparison.Ordinal));
        Assert.Contains(ReportDocument.From(report).Tables.Single(t => t.Title == "Onaylı teslimatlar").Columns, column => column.Caption == "Gönüllü");
    }

    [Fact]
    public void TarihAraligi_YerelSaatleVeBitisHaricOlarakYazilir()
    {
        var from = new DateTime(2026, 12, 1, 6, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 12, 20, 6, 0, 0, DateTimeKind.Utc);
        var fromText = TimeDisplay.ToLocal(from).ToString("dd.MM.yyyy HH:mm");
        var toText = TimeDisplay.ToLocal(to).ToString("dd.MM.yyyy HH:mm");

        Assert.Equal("Bütün kayıtlar", PeriodText(ReportPeriod.All));
        Assert.Equal($"{fromText} – {toText} (bitiş hariç)", PeriodText(new ReportPeriod(from, to)));
        Assert.Equal($"{fromText} ve sonrası", PeriodText(new ReportPeriod(from, null)));
        Assert.Equal($"{toText} öncesi", PeriodText(new ReportPeriod(null, to)));
    }

    [Fact]
    public void OzetSayilari_EkrandakiOzetSatiriylaAynidir()
    {
        var report = SampleReports.Admin(4);

        Assert.Equal(
            "Bağış sayısı: 4   ·   Onaylı teslimat: 4   ·   Onay bekleyen: 1   ·   Teslim başarısız: 2   ·   Süresi doldu, işlenmedi: 3",
            ReportsModule.SummaryText(report));
        Assert.Equal([4, 4, 1, 2, 3], ReportDocument.From(report).Metrics.Select(metric => metric.Value));
    }

    private static string PeriodText(ReportPeriod period) => ReportDocument.From(SampleReports.Admin(1, period: period)).PeriodText;
}
