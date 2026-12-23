using System.Drawing.Drawing2D;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Base;
using DevExpress.XtraGrid.Views.Grid;
using FoodCycle.UI.Forms;

namespace FoodCycle.UI.Common;

/// <summary>Ekranlarda ortak görünüm için küçük yardımcılar (açıklama kutusu, durum metni, düğme, tablo ayarları). Tema: <see cref="Theme"/>.</summary>
internal static class Ui
{
    public const string DecimalFormat = "#,##0.###";
    public const string DistanceFormat = "0.##";

    /// <summary>Komut ve süzgeç düğmelerinin ortak yüksekliği (96 DPI).</summary>
    public const int ButtonHeight = 34;

    /// <summary>Durum sütunlarının başlığı; bu sütunlar renkli rozet olarak çizilir.</summary>
    public const string StatusCaption = "Durum";

    public static readonly Color ErrorColor = Theme.Danger;
    public static readonly Color SuccessColor = Theme.BrandDark;
    public static readonly Color WarningBack = Theme.WarningLight;

    /// <summary>Ekran veya pencere açıklaması: açık yeşil kutu, satır kaydırmalı metin.</summary>
    public static Callout Note(string text, CalloutKind kind = CalloutKind.Info) => new(text, kind);

    public static LabelControl Heading(string text, float size = 15f)
    {
        var label = new LabelControl { Text = text, AutoSizeMode = LabelAutoSizeMode.None, Dock = DockStyle.Top, Height = 34 };
        label.Appearance.Font = Theme.Semibold(size);
        label.Appearance.ForeColor = Theme.Text;
        return label;
    }

    public static LabelControl Message()
    {
        var label = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Bottom, Padding = new Padding(2, 8, 2, 2) };
        label.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
        label.Appearance.Font = Theme.Semibold(9.75f);
        return label;
    }

    public static void ShowError(LabelControl label, string text)
    {
        label.Appearance.ForeColor = ErrorColor;
        label.Text = text;
    }

    public static void ShowSuccess(LabelControl label, string text)
    {
        label.Appearance.ForeColor = SuccessColor;
        label.Text = text;
    }

    /// <summary>Komut düğmesi; isteğe bağlı simge ve birincil (yeşil) görünüm.</summary>
    public static SimpleButton Button(string text, int width = 0, string? icon = null, bool primary = false)
    {
        var button = new SimpleButton
        {
            Text = text,
            AutoSize = width == 0,
            Height = ButtonHeight,
            Margin = new Padding(0, 0, 8, 0),
            Padding = new Padding(10, 0, 10, 0),
            MinimumSize = new Size(0, ButtonHeight)
        };
        if (width > 0)
        {
            button.Width = width;
        }

        if (primary)
        {
            Theme.Primary(button);
        }

        if (icon is not null)
        {
            SetIcon(button, icon, primary ? Color.White : Theme.Brand);
        }

        return button;
    }

    public static void SetIcon(SimpleButton button, string icon, Color color)
    {
        IconPaths.AddOrUpdate(button, icon);
        button.ImageOptions.SvgImage = Icons.Get(icon, color);
        button.ImageOptions.SvgImageSize = new Size(18, 18);
        button.ImageOptions.ImageToTextIndent = 6;
    }

    /// <summary>Düğmenin simgesini yeni renkle yeniden çizer (ör. düğme sonradan birincil stile geçtiğinde beyaz simge).</summary>
    public static void RecolorIcon(SimpleButton button, Color color)
    {
        if (IconPaths.TryGetValue(button, out var icon))
        {
            SetIcon(button, icon, color);
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SimpleButton, string> IconPaths = new();

    /// <summary>
    /// Salt okunur, aranabilir tablo görünümü. Satırlar ferah, seçili satır marka renginde; "Durum" sütunu renkli rozet olarak çizilir; liste
    /// boşken <paramref name="emptyText"/> ortada gösterilir.
    /// </summary>
    public static (GridControl Grid, GridView View) ReadOnlyGrid(string? emptyText = null, Func<string?>? emptyTextOverride = null)
    {
        var grid = new GridControl { Dock = DockStyle.Fill };
        var view = new GridView(grid);
        grid.MainView = view;
        grid.ViewCollection.Add(view);
        view.OptionsBehavior.Editable = false;
        view.OptionsBehavior.ReadOnly = true;
        view.OptionsSelection.EnableAppearanceFocusedCell = false;
        view.FocusRectStyle = DrawFocusRectStyle.RowFullFocus;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsView.ShowFooter = false;
        view.OptionsView.ShowIndicator = false;
        view.OptionsView.ColumnAutoWidth = false;
        view.OptionsView.EnableAppearanceEvenRow = true;
        view.OptionsView.ShowVerticalLines = DefaultBoolean.False;
        view.OptionsView.ShowAutoFilterRow = false;
        view.OptionsFind.AlwaysVisible = true;
        view.OptionsFind.ShowFindButton = false;
        view.OptionsFind.ShowClearButton = false;
        view.OptionsDetail.EnableMasterViewMode = false;
        view.OptionsCustomization.AllowGroup = false;
        view.GroupPanelText = "Gruplamak için bir sütun başlığını buraya sürükleyin";
        view.RowHeight = 30;
        view.ColumnPanelRowHeight = 34;
        view.Appearance.HeaderPanel.Font = Theme.Semibold(9f);
        view.Appearance.HeaderPanel.ForeColor = Theme.TextMuted;
        view.Appearance.HeaderPanel.Options.UseFont = true;
        view.Appearance.HeaderPanel.Options.UseForeColor = true;
        view.Appearance.HeaderPanel.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        view.Appearance.HeaderPanel.Options.UseTextOptions = true;
        view.OptionsView.ColumnHeaderAutoHeight = DevExpress.Utils.DefaultBoolean.True;
        view.Appearance.EvenRow.BackColor = Theme.Surface;
        view.Appearance.EvenRow.Options.UseBackColor = true;
        foreach (var selected in new[] { view.Appearance.FocusedRow, view.Appearance.SelectedRow, view.Appearance.HideSelectionRow })
        {
            selected.BackColor = Theme.BrandLight;
            selected.ForeColor = Theme.Text;
            selected.Options.UseBackColor = true;
            selected.Options.UseForeColor = true;
        }

        grid.SizeChanged += (_, _) =>
        {
            // Pencere genişliği değişince sütunların sığıp sığmadığı yeniden değerlendirilir; yalnızca sonuç değişirse genişlikler yenilenir.
            if (NaturalWidths.TryGetValue(view, out var natural) && view.OptionsView.ColumnAutoWidth != natural.Value <= AvailableWidth(view))
            {
                FitColumns(view);
            }
        };
        view.CustomDrawCell += DrawStatusBadge;
        view.CustomDrawEmptyForeground += (_, e) =>
        {
            var text = emptyTextOverride?.Invoke() ?? emptyText;
            if (string.IsNullOrEmpty(text) || view.RowCount > 0)
            {
                return;
            }

            var bounds = e.Bounds;
            bounds.Inflate(-24, -24);
            e.Cache.DrawString(
                text,
                Theme.Regular(10f),
                e.Cache.GetSolidBrush(Theme.TextMuted),
                bounds,
                new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            e.Handled = true;
        };
        return (grid, view);
    }

    /// <summary>Veri bağlandıktan sonra sütunları biçimlendirir: tarih, miktar ve mesafe biçimi, sütun genişlikleri.</summary>
    public static void FormatColumns(GridView view)
    {
        if (view.Columns.Count == 0 && view.GridControl is { DataSource: not null } grid)
        {
            // Pencere kurucusunda bağlanan tablonun sütunları tablo yüklenene kadar oluşmaz; o anda biçimlendirilecek sütun yoktur ve
            // tarihler saatsiz görünür. Biçimlendirme tablo yüklendiğinde bir kez yapılır.
            void OnLoad(object? sender, EventArgs e)
            {
                grid.Load -= OnLoad;
                if (view.Columns.Count > 0)
                {
                    FormatColumns(view);
                }
            }

            grid.Load += OnLoad;
            return;
        }

        foreach (GridColumn column in view.Columns)
        {
            var type = Nullable.GetUnderlyingType(column.ColumnType) ?? column.ColumnType;
            if (type == typeof(DateTime))
            {
                column.DisplayFormat.FormatType = FormatType.DateTime;
                column.DisplayFormat.FormatString = TimeDisplay.DateTimeFormat;
            }
            else if (type == typeof(decimal))
            {
                column.DisplayFormat.FormatType = FormatType.Numeric;
                column.DisplayFormat.FormatString = DecimalFormat;
            }
            else if (type == typeof(double))
            {
                column.DisplayFormat.FormatType = FormatType.Numeric;
                column.DisplayFormat.FormatString = DistanceFormat;
            }

            if (column.GetCaption() == StatusCaption)
            {
                column.MinWidth = 130;
            }
        }

        FitColumns(view);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GridView, System.Runtime.CompilerServices.StrongBox<int>> NaturalWidths = new();

    /// <summary>Uzun olabilen "Tahsisler" metninin en büyük sütun genişliği; tam metin ipucunda ve ayrıntı panelinde görülür.</summary>
    private const int MaxAllocationsWidth = 300;

    /// <summary>
    /// Yalnızca verilen alanların sütunlarını, verilen sırayla gösterir. Gizlenen sütunların değerleri ayrıntı panelindedir; kullanıcı onları
    /// başlığın sağ tık menüsündeki sütun seçiciden tabloya ekleyebilir.
    /// </summary>
    public static void ShowColumns(GridView view, params string[] fields)
    {
        foreach (GridColumn column in view.Columns)
        {
            column.Visible = false;
        }

        for (var index = 0; index < fields.Length; index++)
        {
            view.Columns[fields[index]].VisibleIndex = index;
        }
    }

    /// <summary>Yalnızca değeri olduğunda anlamlı bir sütunu (ör. "Uyarı") gösterir veya gizler; boş sütun yer kaplamaz.</summary>
    public static void ToggleColumn(GridView view, string field, bool visible, int visibleIndex)
    {
        var column = view.Columns[field];
        if (column is null || column.Visible == visible)
        {
            return;
        }

        if (visible)
        {
            column.VisibleIndex = visibleIndex;
        }
        else
        {
            column.Visible = false;
        }
    }

    /// <summary>
    /// Sütun genişliklerini içeriğe göre ayarlar; başlık metni kesilmez. Sütunların toplamı tabloya sığıyorsa sütunlar tabloyu doldurur
    /// (sağda boş alan ve yatay kaydırma olmaz); sığmıyorsa metinler sıkıştırılmaz, tablo yatay kaydırılır.
    /// </summary>
    public static void FitColumns(GridView view)
    {
        view.OptionsView.ColumnAutoWidth = false;
        view.BestFitMaxRowCount = 200;
        view.BestFitColumns();
        // Genişlik değişikliği görünür sütun koleksiyonunu yeniden kurabilir; önce kopyası alınır.
        foreach (var column in view.VisibleColumns.Cast<GridColumn>().ToList())
        {
            var header = TextRenderer.MeasureText(column.GetCaption(), Theme.Semibold(9f)).Width + 28;
            if (column.Width < header)
            {
                column.Width = header;
            }

            if (column.FieldName == nameof(Rows.NeedRow.Allocations))
            {
                column.Width = Math.Min(column.Width, (int)(MaxAllocationsWidth * view.GridControl.DeviceDpi / 96f));
            }
        }

        var natural = view.VisibleColumns.Cast<GridColumn>().Sum(column => column.Width);
        NaturalWidths.AddOrUpdate(view, new(natural));
        view.OptionsView.ColumnAutoWidth = natural <= AvailableWidth(view);
    }

    /// <summary>Tablonun sütunlara kalan genişliği (kenarlık ve dikey kaydırma çubuğu payı düşülür).</summary>
    private static int AvailableWidth(GridView view) => view.GridControl.Width - (int)(20 * view.GridControl.DeviceDpi / 96f);

    private static void DrawStatusBadge(object sender, RowCellCustomDrawEventArgs e)
    {
        var text = e.DisplayText;
        if (e.Column.GetCaption() != StatusCaption || string.IsNullOrEmpty(text))
        {
            return;
        }

        e.Appearance.FillRectangle(e.Cache, e.Bounds);
        var tone = (sender as GridView)?.GetRow(e.RowHandle) is IStatusRow row ? row.Tone : StatusTones.OfDisplayName(text);
        var (fore, back) = Theme.ToneColors(tone);
        var font = Theme.Semibold(8.5f);
        var size = TextRenderer.MeasureText(text, font);
        var height = Math.Min(e.Bounds.Height - 6, size.Height + 6);
        var badge = new RectangleF(e.Bounds.X + 4, e.Bounds.Y + (e.Bounds.Height - height) / 2f, Math.Min(e.Bounds.Width - 8, size.Width + 14), height);
        var graphics = e.Cache.Graphics;
        var smoothing = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Theme.Rounded(badge, height / 2f))
        using (var brush = new SolidBrush(back))
        {
            graphics.FillPath(brush, path);
        }

        graphics.SmoothingMode = smoothing;
        TextRenderer.DrawText(
            graphics,
            text,
            font,
            Rectangle.Round(badge),
            fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }
}
