using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraTab;
using FoodCycle.Business.Reporting;
using FoodCycle.Entities.Allocations;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Reporting;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Modules;

/// <summary>
/// F3-9 / FR-26, AT-28: rol kapsamlı rapor ekranı. Kapsam, miktarlar ve sayılar Business'tan gelir (<see cref="ReportingService"/>); burada
/// hesaplanmaz. Rapor salt okunurdur ve veri tabanına yazmaz. Tarih aralığı isteğe bağlıdır (başlangıç dahil, bitiş hariç). PDF içeriğini
/// <see cref="ReportDocument"/>, çizimini ve dosyaya yazımını <see cref="ReportPdfExporter"/> üstlenir (DD-55).
/// </summary>
internal sealed class ReportsModule : ModuleBase
{
    public const string RunText = "Raporu getir";
    public const string PdfText = "PDF Olarak Kaydet";
    public const string PdfFailedTitle = "PDF kaydedilemedi";
    public const string PdfFailedMessage =
        "Dosya seçilen konuma yazılamadı. Dosya başka bir programda açıksa kapatın; klasöre yazma izniniz ve boş disk alanı olduğundan emin olun "
        + "veya başka bir konum seçin.";

    private readonly XtraTabControl _tabs;
    private readonly List<(XtraTabPage Page, GridControl Grid, GridView View, bool Formatted)> _pages = [];

    public ReportsModule(UiContext context)
        : base(context, "Raporlar")
    {
        FromEdit = Editors.DateTimeEdit();
        FromEdit.Width = 170;
        ToEdit = Editors.DateTimeEdit();
        ToEdit.Width = 170;
        RunButton = Ui.Button(RunText, icon: Icons.Chart, primary: true);
        RunButton.Click += async (_, _) => await RefreshDataAsync();
        PdfButton = Ui.Button(PdfText, icon: Icons.Save);
        PdfButton.Click += async (_, _) => await SavePdfAsync();
        StatusLabel = Ui.Message();
        SummaryLabel = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Top, Padding = new Padding(0, 6, 0, 10) };
        SummaryLabel.Appearance.Font = Theme.Semibold(10f);
        SummaryLabel.Appearance.ForeColor = Theme.BrandDark;
        SummaryLabel.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        // Dar pencerede düğmeler alt satıra geçer; hiçbir işlem ekran dışında kalmaz.
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        AddToolbarLabel("Oluşturulma tarihi", 0, Theme.Semibold(9f));
        AddToolbarLabel("Başlangıç", 14, Theme.Regular(9f));
        AddToolbarEdit(FromEdit);
        AddToolbarLabel("Bitiş", 10, Theme.Regular(9f));
        AddToolbarEdit(ToEdit);
        RunButton.Margin = new Padding(10, 0, 8, 6);
        toolbar.Controls.Add(RunButton);
        PdfButton.Margin = new Padding(0, 0, 0, 6);
        toolbar.Controls.Add(PdfButton);

        _tabs = new XtraTabControl { Dock = DockStyle.Fill };
        StatusChart = new BarChart(StatusChartTitle, "Bu kapsamda tahsis yok.") { Dock = DockStyle.Top };
        OutcomeChart = new BarChart(OutcomeChartTitle, "Bu kapsamda teslimat sonucu yok.") { Dock = DockStyle.Top };
        var charts = new XtraScrollableControl { Dock = DockStyle.Fill, Padding = new Padding(12) };
        charts.Controls.Add(StatusChart);
        charts.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Color.Transparent });
        charts.Controls.Add(OutcomeChart);
        var chartHint = new LabelControl { Text = ChartHintText, Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(0, 0, 0, 10) };
        chartHint.Appearance.ForeColor = Theme.TextMuted;
        chartHint.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        charts.Controls.Add(chartHint);
        _tabs.TabPages.Add(new XtraTabPage { Text = ChartsTabText, Controls = { charts } });
        Products = AddPage("Ürünler");
        _pages[0].Page.Tooltip = "Kullanılabilir = bağışlanan − aktif rezervasyon − onaylı teslim − teslim başarısız. Onay bekleyen teslimat teslim edilmiş sayılmaz.";
        Needs = AddPage("İhtiyaçlar");
        Deliveries = AddPage("Onaylı teslimatlar");
        Statuses = AddPage("Tahsis durumları");
        Users = AddPage("Kullanıcılar");

        void AddToolbarLabel(string text, int left, Font font)
        {
            var label = new LabelControl { Text = text, Margin = new Padding(left, 9, 6, 0) };
            label.Appearance.Font = font;
            toolbar.Controls.Add(label);
        }

        void AddToolbarEdit(DateEdit edit)
        {
            // Tarih alanı, etiket ve düğme aynı satır ortasına hizalanır.
            edit.Margin = new Padding(0, Math.Max(0, (Ui.ButtonHeight - edit.Height) / 2), 0, 0);
            toolbar.Controls.Add(edit);
        }

        Controls.Add(_tabs);
        Controls.Add(StatusLabel);
        Controls.Add(SummaryLabel);
        Controls.Add(toolbar);
        Controls.Add(Ui.Note(
            "Rapor yetkinizdeki kayıtların şu anki durumunu gösterir; tarih aralığı oluşturulma zamanına uygulanır. Miktarlar birim bazında "
            + "ayrı listelenir, toplanmaz."));
    }

    internal DateEdit FromEdit { get; }

    internal DateEdit ToEdit { get; }

    internal SimpleButton RunButton { get; }

    internal SimpleButton PdfButton { get; }

    internal LabelControl StatusLabel { get; }

    internal LabelControl SummaryLabel { get; }

    internal GridControl Products { get; }

    internal GridControl Needs { get; }

    internal GridControl Deliveries { get; }

    internal GridControl Statuses { get; }

    internal GridControl Users { get; }

    internal ActivityReport? Report { get; private set; }

    public const string ChartsTabText = "Özet grafikler";
    public const string ChartHintText = "Grafikler kayıt sayısını gösterir. Gıda miktarları, birimleriyle birlikte tablo sekmelerindedir.";
    public const string StatusChartTitle = "Tahsis durumları (kayıt sayısı)";
    public const string OutcomeChartTitle = "Teslimat sonuçları (kayıt sayısı)";

    /// <summary>Durumlara göre tahsis sayıları.</summary>
    internal BarChart StatusChart { get; }

    /// <summary>Onaylı, onay bekleyen ve başarısız teslimat sayıları.</summary>
    internal BarChart OutcomeChart { get; }

    /// <summary>Rapordan grafik çubukları: yalnızca sayılar; birimli miktarlar karıştırılmaz.</summary>
    internal static IReadOnlyList<ChartBar> StatusBars(ActivityReport report) =>
        report.AllocationsByStatus
            .Where(count => count.Count > 0)
            .Select(count => new ChartBar(DisplayNames.Of(count.Status), count.Count, StatusTones.Of(count.Status)))
            .ToList();

    internal static IReadOnlyList<ChartBar> OutcomeBars(ActivityReport report) =>
    [
        new("Onaylı teslimat", report.ConfirmedDeliveries.Count, StatusTones.Of(AllocationStatus.Delivered)),
        new("Onay bekleyen", report.AwaitingConfirmationCount, StatusTones.Of(AllocationStatus.AwaitingConfirmation)),
        new("Teslim başarısız", report.DeliveryFailedCount, StatusTones.Of(AllocationStatus.DeliveryFailed))
    ];

    /// <summary>Görünen sekmelerin başlıkları (testler için).</summary>
    internal IReadOnlyList<string> VisibleTabs => _tabs.TabPages.Where(page => page.PageVisible).Select(page => page.Text).ToList();

    public override async Task RefreshDataAsync() => await LoadReportAsync();

    /// <summary>
    /// Raporu PDF olarak kaydeder. Ekrandaki eski veri değil, seçili tarih aralığıyla o anda yeniden alınan rapor yazılır; böylece yetki,
    /// kapsam ve hesap etkinliği dışa aktarmada da Business'ta denetlenir ve ekran ile belge aynı raporu gösterir.
    /// </summary>
    internal async Task SavePdfAsync()
    {
        if (await LoadReportAsync() is not { } report)
        {
            return;
        }

        var fileName = $"FoodCycle-Rapor-{TimeDisplay.ToLocal(report.GeneratedAtUtc):yyyy-MM-dd-HHmm}.pdf";
        if (Context.Dialogs.AskPdfPath(FindForm(), PdfText, fileName) is not { } path)
        {
            Ui.ShowSuccess(StatusLabel, "PDF kaydedilmedi: işlemden vazgeçildi.");
            return;
        }

        var saved = await UiOperation.RunAsync(this, () => TrySavePdf(report, path));
        if (IsClosed)
        {
            return;
        }

        if (saved)
        {
            Ui.ShowSuccess(StatusLabel, $"PDF kaydedildi: {Path.GetFileName(path)}");
            return;
        }

        Ui.ShowError(StatusLabel, PdfFailedMessage);
        Context.Dialogs.ShowWarning(FindForm(), PdfFailedTitle, PdfFailedMessage);
    }

    /// <summary>Yalnızca dosya hataları beklenen sonuçtur; diğer istisnalar gizlenmez ve genel hata yoluna gider.</summary>
    private static bool TrySavePdf(ActivityReport report, string path)
    {
        try
        {
            ReportPdfExporter.Save(ReportDocument.From(report), path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Raporu alır ve ekrana yazar; hata bildirildiyse veya ekran kapandıysa <c>null</c>.</summary>
    private async Task<ActivityReport?> LoadReportAsync()
    {
        var period = new ReportPeriod(Editors.Value(FromEdit), Editors.Value(ToEdit));
        var result = await UiOperation.RunAsync(this, () => Context.Services.Reports.GetReport(Context.ActorId, period));
        if (IsClosed)
        {
            return null;
        }

        if (!result.IsSuccess)
        {
            Ui.ShowError(StatusLabel, ErrorTexts.Message(result.Error!));
            Context.Dialogs.ShowError(FindForm(), result.Error!);
            return null;
        }

        Report = result.Value;
        Show(0, Report.Products.Select(ProductReportRow.From).ToList(), Report.Scope is ReportScope.All or ReportScope.OwnDonations);
        Show(1, Report.Needs.Select(NeedReportRowView.From).ToList(), Report.Scope is ReportScope.All or ReportScope.OwnNeedRequests);
        Show(2, Report.ConfirmedDeliveries.Select(DeliveryReportRow.From).ToList(), true);
        Show(3, Report.AllocationsByStatus.Select(StatusCountRow.From).ToList(), true);
        Show(4, Report.UserCounts.Select(UserCountReportRow.From).ToList(), Report.Scope == ReportScope.All);
        StatusChart.SetBars(StatusBars(Report));
        OutcomeChart.SetBars(OutcomeBars(Report));
        SummaryLabel.Text = SummaryText(Report);
        Ui.ShowSuccess(StatusLabel, $"Rapor alındı: {TimeDisplay.ToLocal(Report.GeneratedAtUtc).ToString(TimeDisplay.DateTimeFormat)}.");
        return Report;
    }

    internal static string SummaryText(ActivityReport report) =>
        string.Join("   ·   ", ReportDocument.MetricsOf(report).Select(metric => $"{metric.Label}: {metric.Value}"));

    private GridControl AddPage(string title)
    {
        var (grid, view) = Ui.ReadOnlyGrid("Bu bölümde gösterilecek kayıt yok.");
        var page = new XtraTabPage { Text = title };
        page.Controls.Add(grid);
        _tabs.TabPages.Add(page);
        _pages.Add((page, grid, view, false));
        return grid;
    }

    private void Show<TRow>(int index, IReadOnlyList<TRow> rows, bool visible)
    {
        var (page, grid, view, formatted) = _pages[index];
        page.PageVisible = visible;
        grid.DataSource = rows;
        if (!formatted)
        {
            Ui.FormatColumns(view);
            _pages[index] = (page, grid, view, true);
        }
    }
}
