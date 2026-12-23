using System.Text.RegularExpressions;
using FoodCycle.Business.Reporting;
using FoodCycle.UI.Reporting;

namespace FoodCycle.UI.Tests.Reporting;

/// <summary>DD-55: PDF çizimi ve dosyaya yazma. Metinler üretilen dosyanın baytlarından okunur (<see cref="PdfText"/>).</summary>
[Trait("Katman", "UI")]
public sealed class ReportPdfExporterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("foodcycle-pdf-").FullName;

    private string Target => Path.Combine(_folder, "rapor.pdf");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void NormalRapor_BaslikOzetVeButunTablolariIcerir()
    {
        var pdf = Export(SampleReports.Admin(2, "Ekmek"));

        Assert.StartsWith("FoodCycle – Gıda Köprüsü Faaliyet Raporu Kapsam: Yönetici: bütün kayıtlar", pdf.Pages[0], StringComparison.Ordinal);
        Assert.Contains("2 Bağış sayısı 2 Onaylı teslimat 1 Onay bekleyen 2 Teslim başarısız 3 Süresi doldu, işlenmedi", pdf.All, StringComparison.Ordinal);
        Assert.Contains("Hazırlanmış yemek Ekmek 1 Kg 2 1.251,5 100 50,125 25 1.076,375", pdf.All, StringComparison.Ordinal);
        foreach (var title in new[] { "Ürünler", "İhtiyaçlar", "Onaylı teslimatlar", "Tahsis durumları", "Kullanıcılar" })
        {
            Assert.Contains(title, pdf.All, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(ReportScope.All)]
    [InlineData(ReportScope.OwnDonations)]
    [InlineData(ReportScope.OwnNeedRequests)]
    [InlineData(ReportScope.OwnDeliveries)]
    public void BosRapor_TekSayfadaKayitOlmadiginiYazar(ReportScope scope)
    {
        var pdf = Export(SampleReports.Empty(scope));

        var page = Assert.Single(pdf.Pages);
        Assert.Contains("Bu kapsamda onaylı teslimat yok.", page, StringComparison.Ordinal);
        Assert.Contains("Bu kapsamda tahsis yok.", page, StringComparison.Ordinal);
        Assert.Contains("Sayfa 1 / 1", page, StringComparison.Ordinal);
    }

    [Fact]
    public void TurkceKarakterler_MetinOlarakOkunur_YaziTipleriGomuludur()
    {
        var pdf = Export(SampleReports.Admin(1));

        Assert.Contains(SampleReports.TurkishText + " 1", pdf.All, StringComparison.Ordinal);
        Assert.True(pdf.FontCount > 0);
        Assert.Equal(pdf.FontCount, pdf.EmbeddedFontCount);
    }

    [Fact]
    public void UzunTablolar_SatirKaybiOlmadanSayfalaraBolunur_BaslikHerSayfadaYinelenir()
    {
        const int Rows = 60;

        var pdf = Export(SampleReports.Admin(Rows, "Ürün-"));

        Assert.True(pdf.Pages.Count > 3, $"Sayfa sayısı: {pdf.Pages.Count}");
        for (var i = 0; i < pdf.Pages.Count; i++)
        {
            Assert.EndsWith($"Sayfa {i + 1} / {pdf.Pages.Count}", pdf.Pages[i], StringComparison.Ordinal);
            Assert.Matches("Kategori Ürün Birim|Alıcı kurum Ürün Birim Öncelik|Tahsis no Alıcı kurum|Tahsis durumu Kayıt sayısı|Rol Aktif Pasif", pdf.Pages[i]);
        }

        // Her satır üç tabloda (ürün, ihtiyaç, teslimat) birer kez bulunur; sayfa geçişinde satır kaybolmaz veya yinelenmez.
        for (var row = 1; row <= Rows; row++)
        {
            Assert.Equal(3, Regex.Count(pdf.All, $@"Ürün- {row} (Kg|Adet|5) "));
        }

        Assert.Contains("Ürünler (devam)", pdf.All, StringComparison.Ordinal);
        Assert.Contains("İhtiyaçlar (devam)", pdf.All, StringComparison.Ordinal);
    }

    [Fact]
    public void KisaTablo_IkiSayfayaBolunmez()
    {
        for (var rows = 0; rows <= 10; rows++)
        {
            var pdf = Export(SampleReports.Admin(rows, "Ekmek"));

            Assert.DoesNotContain("Tahsis durumları (devam)", pdf.All, StringComparison.Ordinal);
            Assert.DoesNotContain("Kullanıcılar (devam)", pdf.All, StringComparison.Ordinal);
            Assert.DoesNotContain("Onaylı teslimatlar (devam)", pdf.All, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SayfayaSigmayanMetin_BelgeyiBozmaz_SonrakiSatirlarYazilir()
    {
        var pdf = Export(SampleReports.Admin(2, string.Join(' ', Enumerable.Repeat("uzun ürün adı", 300))));

        Assert.Equal(2, Regex.Count(pdf.All, "Hazırlanmış yemek uzun ürün adı"));
        Assert.Contains("Kullanıcılar", pdf.Pages[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void VarOlanDosya_YenisiyleDegistirilir_GeciciDosyaKalmaz()
    {
        File.WriteAllText(Target, "eski içerik");

        Export(SampleReports.Admin(1));

        Assert.Equal([Target], Directory.GetFiles(_folder));
    }

    [Fact]
    public void BaskaProgramdaAcikDosya_HataVerir_EskiDosyaKorunur_GeciciDosyaKalmaz()
    {
        File.WriteAllText(Target, "eski içerik");
        using (new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var exception = Record.Exception(() => Save(SampleReports.Admin(1)));
            Assert.True(exception is IOException or UnauthorizedAccessException, exception?.ToString());
        }

        Assert.Equal("eski içerik", File.ReadAllText(Target));
        Assert.Equal([Target], Directory.GetFiles(_folder));
    }

    [Fact]
    public void OlmayanKlasor_HataVerir_KlasorOlusturmaz()
    {
        var folder = Path.Combine(_folder, "yok");

        Assert.Throws<DirectoryNotFoundException>(() =>
            ReportPdfExporter.Save(ReportDocument.From(SampleReports.Admin(1)), Path.Combine(folder, "rapor.pdf")));

        Assert.False(Directory.Exists(folder));
    }

    private void Save(ActivityReport report) => ReportPdfExporter.Save(ReportDocument.From(report), Target);

    private PdfText Export(ActivityReport report)
    {
        Save(report);
        return PdfText.Read(Target);
    }
}
