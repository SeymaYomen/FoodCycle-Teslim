using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraGrid;
using FoodCycle.Business.Accounting;
using FoodCycle.Business.Common;
using FoodCycle.Entities.Users;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Modules;

/// <summary>
/// UC-03, UC-04 / FR-05…FR-07: bağışçının bağışları (Admin için bütün bağışlar), seçili bağışın kalemleri ve hesaplanan miktarlar. Miktarlar
/// ve görünüm durumu Business'tan gelir (QuantityLedger, DonationStatusCalculator); burada hesaplanmaz. Kayıttan sonra düzenleme ve silme yoktur.
/// </summary>
internal sealed class DonationsModule : GridModule<DonationRow>
{
    public const string NewDonationText = "Yeni bağış";

    private readonly GridControl _itemsGrid;
    private readonly GridView _itemsView;
    private readonly SplitContainerControl _split;
    private readonly LabelControl _itemsHeader;
    private bool _itemsFormatted;

    /// <summary>Alt tabloda kaydırmadan görünmesi hedeflenen en çok kalem sayısı; daha uzun listeler tablo içinde kaydırılır.</summary>
    private const int MaxItemRows = 4;

    /// <summary>Bağış listesi bundan kısaysa arama kutusu sürekli gösterilmez (96 DPI).</summary>
    private const int MinHeightForFindPanel = 230;

    public DonationsModule(UiContext context)
        : base(
            context,
            context.Can(Permission.ViewAllRecords) ? "Bağışlar" : "Bağışlarım",
            "Saklama bilgileri bağışçı beyanıdır; yazılım doğrulamaz ve gıda güvenliğini garanti etmez. Kayıtlı bağış düzenlenemez ve silinemez.",
            context.Can(Permission.CreateDonation) ? "Henüz bağış yok. \"Yeni bağış\" ile ilk bağışınızı kaydedin." : "Henüz bağış kaydı yok.")
    {
        if (context.Can(Permission.CreateDonation))
        {
            AddCommand(NewDonationText, CreateDonationAsync);
        }

        (_itemsGrid, _itemsView) = Ui.ReadOnlyGrid("Kalemlerini görmek için yukarıdan bir bağış seçin.");
        _itemsView.OptionsView.ShowGroupPanel = false;
        _itemsView.OptionsFind.AlwaysVisible = false;
        var split = _split = new SplitContainerControl
        {
            Dock = DockStyle.Fill,
            Horizontal = false,
            FixedPanel = SplitFixedPanel.None
        };

        // Alt tablo yalnızca kalemlerine yetecek kadar yer alır; kalan yükseklik bağış listesinindir.
        split.SizeChanged += (_, _) => PlaceSplitter();
        Controls.Remove(Grid);
        split.Panel1.Controls.Add(Grid);
        var itemsHeader = _itemsHeader = new LabelControl
        {
            Text = "Seçili bağışın kalemleri",
            ToolTip = QuantityFormula,
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Padding = new Padding(0, 10, 0, 6)
        };
        itemsHeader.Appearance.Font = Theme.Semibold(10.5f);
        itemsHeader.Appearance.ForeColor = Theme.Text;
        split.Panel2.Controls.Add(_itemsGrid);
        split.Panel2.Controls.Add(itemsHeader);
        Controls.Add(split);
        split.BringToFront();
        View.FocusedRowChanged += (_, _) => ShowItems();
        AddFilters(
            (DisplayNames.Of(DonationDisplayStatus.Open), row => row.DisplayStatus == DonationDisplayStatus.Open),
            (DisplayNames.Of(DonationDisplayStatus.InProgress), row => row.DisplayStatus == DonationDisplayStatus.InProgress),
            (DisplayNames.Of(DonationDisplayStatus.PartiallyDelivered), row => row.DisplayStatus == DonationDisplayStatus.PartiallyDelivered),
            (DisplayNames.Of(DonationDisplayStatus.Completed), row => row.DisplayStatus == DonationDisplayStatus.Completed),
            (DisplayNames.Of(DonationDisplayStatus.Closed), row => row.DisplayStatus == DonationDisplayStatus.Closed));
        EnableDetails("Ayrıntıları görmek için listeden bir bağış seçin.");
    }

    private const string QuantityFormula = "Kullanılabilir = toplam − rezerve − onaylı teslim − başarısız teslim.";

    /// <summary>
    /// Bölücüyü, listedeki en kalabalık bağışın kalemleri (en çok <see cref="MaxItemRows"/>) alt tabloya sığacak biçimde yerleştirir. Seçilen
    /// bağışa göre değil bütün listeye göre hesaplandığı için satır değiştirirken bölücü oynamaz. Üst liste yüksekliğin %60'ını, kısa pencerede (alt tabloda bir
    /// satır tam görünsün diye) en az yarısını alır.
    /// Kısa pencerede boş arama kutusu gizlenir ve yerini kayıtlara bırakır; Ctrl+F ile açılır.
    /// </summary>
    private void PlaceSplitter()
    {
        if (_split.Height <= 0)
        {
            return;
        }

        var scale = DeviceDpi / 96f;
        var rows = Math.Clamp(Rows.Count == 0 ? 1 : Rows.Max(row => row.ItemCount), 2, MaxItemRows);

        // Alt başlık, sütun başlığı (iki satıra kadar), satırlar, yatay kaydırma çubuğu ve bölücü payı.
        var oneRow = Math.Min(_itemsHeader.Height + (int)((48 + 32 + 32) * scale), _split.Height / 2);
        var needed = _itemsHeader.Height + (int)((48 + rows * 32 + 32) * scale);
        _split.SplitterPosition = _split.Height - Math.Min(needed, Math.Max(oneRow, _split.Height * 2 / 5));
        var showFind = _split.SplitterPosition >= MinHeightForFindPanel * scale || !string.IsNullOrEmpty(View.FindFilterText);
        if (View.OptionsFind.AlwaysVisible != showFind)
        {
            View.OptionsFind.AlwaysVisible = showFind;
            if (!showFind)
            {
                View.HideFindPanel();
            }
        }
    }

    protected override RecordDetail? Describe(DonationRow row)
    {
        var fields = new List<DetailField> { new("Oluşturma", row.CreatedAt.ToString(TimeDisplay.DateTimeFormat)) };
        if (Context.Can(Permission.ViewAllRecords))
        {
            fields.Add(new("Bağışçı no", row.DonorId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        foreach (var item in row.Items)
        {
            fields.Add(new(
                $"Kalem {item.Id} · {item.ProductName} ({item.Category})",
                $"Toplam {item.Total:#,##0.###} {item.Unit} · kullanılabilir {item.Available:#,##0.###} · rezerve {item.Active:#,##0.###} · "
                + $"onaylı teslim {item.Delivered:#,##0.###}" + (item.DeliveryFailed > 0 ? $" · başarısız {item.DeliveryFailed:#,##0.###}" : "")
                + "\n" + StorageText(item)));
        }

        return new RecordDetail($"Bağış {row.Id}", row.Status, row.Tone, fields,
            Explanation: StatusMeaning(row.DisplayStatus) + " " + QuantityFormula,
            NextStep: NextStepFor(row.DisplayStatus));
    }

    /// <summary>Kalemin tarih ve saklama bilgileri (bağışçı beyanı); tabloda yer kaplamaması için ayrıntı panelinde gösterilir.</summary>
    private static string StorageText(DonationItemRow item)
    {
        var parts = new List<string>();
        if (item.DeliveryDeadline is { } deadline)
        {
            parts.Add("teslim son tarihi " + deadline.ToString(TimeDisplay.DateTimeFormat));
        }

        if (item.ExpiryAt is { } expiry)
        {
            parts.Add("son kullanma " + expiry.ToString(TimeDisplay.DateTimeFormat));
        }

        parts.Add("saklama (beyan) " + item.Storage);
        if (item.IsShelfStable)
        {
            parts.Add("raf ömürlü / kapalı ambalaj (beyan)");
        }

        if (!string.IsNullOrWhiteSpace(item.Packaging))
        {
            parts.Add("ambalaj " + item.Packaging);
        }

        var text = string.Join(" · ", parts);
        return char.ToUpper(text[0], System.Globalization.CultureInfo.GetCultureInfo("tr-TR")) + text[1..];
    }

    /// <summary>DD-23 görünüm durumunun anlamı (hesap Business'tadır; burada yalnızca açıklanır).</summary>
    internal static string StatusMeaning(DonationDisplayStatus status) => status switch
    {
        DonationDisplayStatus.Open => "En az bir kalemde dağıtılabilir miktar var; henüz onaylı teslim yok.",
        DonationDisplayStatus.InProgress => "En az bir kalemde aktif rezervasyon var (teklif, kabul, gönüllü ataması, yoldaki veya onay bekleyen teslim).",
        DonationDisplayStatus.PartiallyDelivered => "En az bir kalem hâlâ açık ve en az bir kalemde onaylı teslim var.",
        DonationDisplayStatus.Completed => "Bütün kalemler tamamen teslim edildi ve alıcı kurumlarca onaylandı.",
        DonationDisplayStatus.Closed => "Açık kalem ve aktif tahsis kalmadı; bağış tamamlanmadan kapandı (ör. son tarih geçti veya teslim başarısız oldu).",
        _ => ""
    };

    private static string NextStepFor(DonationDisplayStatus status) => status switch
    {
        DonationDisplayStatus.Open or DonationDisplayStatus.PartiallyDelivered =>
            "Yönetici eşleştirmeyi çalıştırdığında açık miktar uygun taleplere önerilir.",
        DonationDisplayStatus.InProgress => "Tahsislerin kabulü, gönüllü ataması ve teslimatı \"Tahsisler\" ekranından izlenir.",
        _ => "İşlem yok. Kayıtlı bağış düzenlenemez ve silinemez."
    };

    internal IReadOnlyList<DonationItemRow> VisibleItems => (_itemsGrid.DataSource as IReadOnlyList<DonationItemRow>) ?? [];

    protected override int KeyOf(DonationRow row) => row.Id;

    protected override OperationResult<IReadOnlyList<DonationRow>> LoadRows()
    {
        var result = Context.Services.Donations.ListDonations(Context.ActorId);
        return result.IsSuccess
            ? OperationResult<IReadOnlyList<DonationRow>>.Success(result.Value.OrderByDescending(d => d.Id).Select(DonationRow.From).ToList())
            : OperationResult<IReadOnlyList<DonationRow>>.Failure(result.Error!);
    }

    protected override void ConfigureView()
    {
        string[] columns =
            [nameof(DonationRow.Id), nameof(DonationRow.Status), nameof(DonationRow.ProductNames), nameof(DonationRow.CreatedAt), nameof(DonationRow.ItemCount)];
        Ui.ShowColumns(View, Context.Can(Permission.ViewAllRecords) ? [.. columns, nameof(DonationRow.DonorId)] : columns);
    }

    protected override void OnRowsLoaded()
    {
        PlaceSplitter();
        ShowItems();
    }

    internal GridView ItemsView => _itemsView;

    /// <summary>Bağış listesinin ve kalem tablosunun yükseklikleri (testler için).</summary>
    internal (int List, int Items) SplitHeights => (_split.Panel1.Height, _split.Panel2.Height);

    internal async Task CreateDonationAsync()
    {
        if (Context.Dialogs.ShowNewDonation(FindForm(), Context))
        {
            Ui.ShowSuccess(StatusLabel, "Bağış kaydedildi.");
            await RefreshAndRevealNewAsync();
        }
    }

    private void ShowItems()
    {
        _itemsGrid.DataSource = SelectedRow?.Items ?? [];
        if (!_itemsFormatted && _itemsView.Columns.Count > 0)
        {
            Ui.FormatColumns(_itemsView);
            Ui.ShowColumns(
                _itemsView,
                nameof(DonationItemRow.ProductName), nameof(DonationItemRow.Total), nameof(DonationItemRow.Unit),
                nameof(DonationItemRow.Available), nameof(DonationItemRow.Active), nameof(DonationItemRow.Delivered), nameof(DonationItemRow.Allocations),
                nameof(DonationItemRow.Id));
            _itemsFormatted = true;
        }

        if (_itemsFormatted)
        {
            Ui.ToggleColumn(_itemsView, nameof(DonationItemRow.DeliveryFailed), VisibleItems.Any(item => item.DeliveryFailed > 0), visibleIndex: 6);
            Ui.FitColumns(_itemsView);
        }
    }
}
