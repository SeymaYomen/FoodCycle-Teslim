using FoodCycle.Business.Common;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.UI.Common;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Tests.Modules;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Reporting;

/// <summary>
/// DD-55: "PDF Olarak Kaydet" akışı gerçek rapor ekranı, gerçek Business servisleri ve gerçek SQLite ile. Yalnızca dosya seçme penceresinin
/// yanıtı sahtedir; bu pencerenin kendisi elle denetlenir.
/// </summary>
[Trait("Katman", "UI")]
public sealed class ReportPdfUiTests
{
    /// <summary>Hiçbir rolün PDF'inde bulunmaması gereken değerler (demo hesaplarının adres ve e-postaları).</summary>
    private static readonly string[] Sensitive = ["@", "foodcycle.example", "Çarşı Mahallesi", "Merkez Mahallesi", "Kampüs", "Parola", "PBKDF2"];

    [Theory]
    [InlineData(Yonetici, new[] { "Yönetici: bütün kayıtlar", "Ürünler", "İhtiyaçlar", "Kullanıcılar", "Umut Aşevi", "Öğrenci Merkezi", "Ayran" }, new string[0])]
    [InlineData(Firin, new[] { "Bağışçı: kendi bağışları", "Ürünler", "Umut Aşevi" }, new[] { "İhtiyaçlar", "Kullanıcılar", "Öğrenci Merkezi", "Ayran", "Gönüllü" })]
    [InlineData(Asevi, new[] { "Alıcı kurum: kendi talepleri", "İhtiyaçlar", "Umut Aşevi" }, new[] { "Ürünler", "Kullanıcılar", "Öğrenci Merkezi", "Ayran", "Gönüllü" })]
    [InlineData(Ogrenci, new[] { "Alıcı kurum: kendi talepleri", "Öğrenci Merkezi", "Ayran", "Bu kapsamda onaylı teslimat yok." }, new[] { "Umut Aşevi", "Ekmek", "Gönüllü" })]
    [InlineData(Gonullu, new[] { "Gönüllü: kendi teslimat görevleri", "Görev sayısı", "Umut Aşevi" }, new[] { "Ürünler", "İhtiyaçlar", "Kullanıcılar", "Öğrenci Merkezi", "Ayran" })]
    public void HerRol_YalnizcaKendiKapsaminiKaydeder_AdresVeEpostaYazilmaz(string email, string[] expected, string[] forbidden) => Sta.Run(async () =>
    {
        using var app = Demo();
        PrepareRecords(app);
        var admin = app.Login(Yonetici).UserId;
        var eventsBefore = app.Services.AuditLog.ListEvents(admin).Value.Count;
        var path = Path.Combine(app.Folder, "rapor.pdf");
        var module = new ReportsModule(app.Context(email, new RecordingDialogs { PdfPathAnswer = path }));
        using var host = Sta.Host(module);

        await module.SavePdfAsync();

        Assert.Equal("PDF kaydedildi: rapor.pdf", module.StatusLabel.Text);
        var text = PdfText.Read(path).All;
        Assert.All(expected, value => Assert.Contains(value, text, StringComparison.Ordinal));
        Assert.All(forbidden, value => Assert.DoesNotContain(value, text, StringComparison.Ordinal));
        Assert.All(Sensitive, value => Assert.DoesNotContain(value, text, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(eventsBefore, app.Services.AuditLog.ListEvents(admin).Value.Count);
    });

    [Fact]
    public void TarihAraligi_RaporYenidenGetirilmedenDegisse_PdfSeciliAraligiYazar() => Sta.Run(async () =>
    {
        using var app = Demo();
        PrepareRecords(app);
        var path = Path.Combine(app.Folder, "rapor.pdf");
        var module = new ReportsModule(app.Context(Yonetici, new RecordingDialogs { PdfPathAnswer = path }));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        Assert.NotEmpty(module.Report!.Products);

        // Kayıtlardan sonraki bir başlangıç seçilir ve "Raporu getir" kullanılmadan kaydedilir.
        var from = TimeDisplay.ToLocal(app.Time.GetUtcNow().UtcDateTime.AddDays(1));
        module.FromEdit.EditValue = from;
        await module.SavePdfAsync();

        var text = PdfText.Read(path).All;
        Assert.Contains($"{from:dd.MM.yyyy HH:mm} ve sonrası", text, StringComparison.Ordinal);
        Assert.Contains("Bu kapsamda bağışlanan ürün yok.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Ekmek", text, StringComparison.Ordinal);
        Assert.Empty(module.Report!.Products); // Ekran da aynı raporu gösterir.
    });

    [Fact]
    public void TersTarihAraligi_KonumSorulmaz_DosyaOlusmaz() => Sta.Run(async () =>
    {
        using var app = Demo();
        var dialogs = new RecordingDialogs { PdfPathAnswer = Path.Combine(app.Folder, "rapor.pdf") };
        var module = new ReportsModule(app.Context(Yonetici, dialogs));
        using var host = Sta.Host(module);
        module.FromEdit.EditValue = new DateTime(2026, 12, 20, 12, 0, 0);
        module.ToEdit.EditValue = new DateTime(2026, 12, 10, 12, 0, 0);

        await module.SavePdfAsync();

        Assert.Single(dialogs.Errors);
        Assert.Empty(dialogs.SuggestedPdfNames);
        Assert.False(File.Exists(dialogs.PdfPathAnswer));
    });

    [Fact]
    public void Vazgecme_DosyaOlusturmaz_HataGostermez_OnerilenAdPdfUzantilidir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var dialogs = new RecordingDialogs { PdfPathAnswer = null };
        var module = new ReportsModule(app.Context(Yonetici, dialogs));
        using var host = Sta.Host(module);

        await module.SavePdfAsync();

        Assert.Matches(@"^FoodCycle-Rapor-\d{4}-\d{2}-\d{2}-\d{4}\.pdf$", Assert.Single(dialogs.SuggestedPdfNames));
        Assert.Equal("PDF kaydedilmedi: işlemden vazgeçildi.", module.StatusLabel.Text);
        Assert.Empty(dialogs.Errors);
        Assert.Empty(dialogs.Warnings);
        Assert.Empty(Directory.GetFiles(app.Folder, "*.pdf", SearchOption.AllDirectories));
    });

    [Fact]
    public void AcikDosyayaYazma_AnlasilirUyariGosterir_EskiDosyaKorunur_SonraYenidenKaydedilebilir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var path = Path.Combine(app.Folder, "rapor.pdf");
        File.WriteAllText(path, "eski içerik");
        var dialogs = new RecordingDialogs { PdfPathAnswer = path };
        var module = new ReportsModule(app.Context(Yonetici, dialogs));
        using var host = Sta.Host(module);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await module.SavePdfAsync();
        }

        Assert.Equal((ReportsModule.PdfFailedTitle, ReportsModule.PdfFailedMessage), Assert.Single(dialogs.Warnings));
        Assert.Equal(ReportsModule.PdfFailedMessage, module.StatusLabel.Text);
        Assert.Equal("eski içerik", File.ReadAllText(path));

        await module.SavePdfAsync();
        Assert.Equal("PDF kaydedildi: rapor.pdf", module.StatusLabel.Text);
        Assert.Contains("Yönetici: bütün kayıtlar", PdfText.Read(path).All, StringComparison.Ordinal);
    });

    [Fact]
    public void OturumAcikkenPasiflestirilenKullanici_EkrandakiEskiRaporuPdfeAktaramaz() => Sta.Run(async () =>
    {
        using var app = Demo();
        PrepareRecords(app);
        var dialogs = new RecordingDialogs { PdfPathAnswer = Path.Combine(app.Folder, "rapor.pdf") };
        var module = new ReportsModule(app.Context(Firin, dialogs));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        Assert.NotNull(module.Report);

        Ok(app.Services.Users.Deactivate(app.Login(Yonetici).UserId, app.Login(Firin).UserId));
        await module.SavePdfAsync();

        Assert.Single(dialogs.Errors);
        Assert.Empty(dialogs.SuggestedPdfNames);
        Assert.False(File.Exists(dialogs.PdfPathAnswer));
    });

    [Fact]
    public void Dugme_GorunurVeRaporDugmesiyleAyniYuksekliktedir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var module = new ReportsModule(app.Context(Yonetici));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();

        Assert.Equal("PDF Olarak Kaydet", module.PdfButton.Text);
        Assert.True(module.PdfButton is { Visible: true, Enabled: true });
        Assert.Equal(module.RunButton.Height, module.PdfButton.Height);
        Assert.Equal(module.RunButton.Top, module.PdfButton.Top);
        Assert.True(module.PdfButton.Left >= module.RunButton.Right);
    });

    [Fact]
    public void DarPencere_DugmeAltSatiraGecer_TamamiGorunur() => Sta.Run(async () =>
    {
        using var app = Demo();
        var module = new ReportsModule(app.Context(Yonetici));
        using var host = Sta.Host(module);
        host.ClientSize = new Size(620, 600);
        await module.RefreshDataAsync();
        host.PerformLayout();

        var toolbar = module.PdfButton.Parent!;
        Assert.True(module.PdfButton.Top >= module.RunButton.Bottom || module.PdfButton.Left >= module.RunButton.Right);
        Assert.True(module.PdfButton.Right <= toolbar.ClientSize.Width, $"Düğme {module.PdfButton.Bounds}, çubuk {toolbar.ClientSize}");
        Assert.True(module.PdfButton.Bottom <= toolbar.ClientSize.Height, $"Düğme {module.PdfButton.Bounds}, çubuk {toolbar.ClientSize}");
        Assert.True(toolbar.Bottom <= module.SummaryLabel.Top);
    });

    /// <summary>Umut Aşevi'ne teslim edilip onaylanmış 10 ekmek ve Öğrenci Merkezi'nin karşılanmamış ayran talebi.</summary>
    private static void PrepareRecords(UiTestApp app)
    {
        var allocationId = AllocationActionsUiTests.CreateProposal(app);
        Ok(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId));
        var volunteer = app.Login(Gonullu).UserId;
        Ok(app.Services.Deliveries.ClaimTask(volunteer, allocationId));
        Ok(app.Services.Deliveries.ReportPickedUp(volunteer, allocationId));
        Ok(app.Services.Deliveries.ReportDroppedOff(volunteer, allocationId));
        Ok(app.Services.Deliveries.ConfirmDelivery(app.Login(Asevi).UserId, allocationId));
        var need = app.Services.NeedRequests.CreateNeedRequest(
            app.Login(Ogrenci).UserId,
            new NeedRequestInput(FoodCategory.DairyProducts, "Ayran", 12, Unit.Adet, Priority.Low,
                app.Time.GetUtcNow().UtcDateTime.AddDays(1), StorageCondition.Chilled));
        Assert.True(need.IsSuccess, need.Error?.Message);
    }

    private static void Ok(OperationResult result) => Assert.True(result.IsSuccess, result.Error?.Message);

    private static void Ok<T>(OperationResult<T> result)
        where T : notnull => Assert.True(result.IsSuccess, result.Error?.Message);
}
