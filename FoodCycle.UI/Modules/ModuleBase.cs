using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Views.Base;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using FoodCycle.Business.Common;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;

namespace FoodCycle.UI.Modules;

/// <summary>Ana penceredeki bir ekran (modül). Her modül kendi verisini Business servisinden okur.</summary>
internal abstract class ModuleBase : XtraUserControl
{
    protected ModuleBase(UiContext context, string title)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        Title = title;
        AutoScaleMode = AutoScaleMode.None;
        Padding = new Padding(20, 14, 20, 12);
    }

    public string Title { get; }

    protected UiContext Context { get; }

    /// <summary>Ekranın verisini yeniden okur.</summary>
    public abstract Task RefreshDataAsync();

    /// <summary>
    /// Arka plan işlemi sürerken pencere kapatılmış veya oturum kapatılmışsa doğrudur. Bu durumda işlemin sonucu ekrana yazılmaz: denetimler
    /// serbest bırakılmıştır ve sonuç Business tarafında zaten kalıcıdır (veya hiç yazılmamıştır).
    /// </summary>
    protected bool IsClosed => IsDisposed || Disposing;

    protected override void OnLoad(EventArgs e)
    {
        // Modül, ana pencere ölçeklendikten sonra oluşturulduğu için kendi sabit boyutlarını (araç çubuğu, düğmeler) kendisi ölçekler.
        DpiScaling.Apply(this);
        base.OnLoad(e);
    }
}

/// <summary>Durum süzgeci olan ekran; genel bakıştan bir süzgeçle açılabilir.</summary>
internal interface IFilterableModule
{
    bool ApplyFilter(string text);
}

/// <summary>
/// Üstte komut düğmeleri ve açıklama, ortada salt okunur tablo bulunan modül. İşlem düğmeleri seçili satıra göre etkinleşir; bu yalnızca
/// kullanıcıya yol gösterir, kuralı Business uygular. Her işlemden sonra liste yeniden okunur.
/// </summary>
internal abstract class GridModule<TRow> : ModuleBase, IFilterableModule
    where TRow : class
{
    public const string AllFilterText = "Tümü";
    public const string FilteredEmptyText = "Bu süzgece uyan kayıt yok. \"Tümü\" ile bütün kayıtları görebilirsiniz.";
    public const string DetailEmptyText = "Ayrıntıları görmek için listeden bir kayıt seçin.";

    private readonly FlowLayoutPanel _toolbar;
    private readonly Panel _bar;
    private readonly List<(SimpleButton Button, Func<TRow, bool> IsEnabled)> _rowActions = [];
    private readonly List<(SimpleButton Button, Func<TRow, bool>? Match)> _filters = [];
    private int _activeFilter = -1;
    private IReadOnlyList<TRow> _rows = [];
    private Func<TRow, bool>? _filter;
    private bool _formatted;

    protected GridModule(UiContext context, string title, string note, string emptyText = "Gösterilecek kayıt yok.")
        : base(context, title)
    {
        (Grid, View) = Ui.ReadOnlyGrid(emptyText, () => _filter is not null && _rows.Count > 0 ? FilteredEmptyText : null);
        View.FocusedRowChanged += (_, _) =>
        {
            UpdateActionStates();
            UpdateDetail();
        };
        View.CustomRowFilter += FilterRow;
        View.RowCountChanged += (_, _) =>
        {
            UpdateActionStates();
            UpdateCount();
        };

        _toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = true,
            Padding = new Padding(0),
            BackColor = Color.Transparent
        };
        StatusLabel = Ui.Message();
        CountLabel = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Padding = new Padding(0, 9, 10, 0) };
        CountLabel.Appearance.ForeColor = Theme.TextMuted;

        var refresh = Ui.Button(RefreshText, icon: Icons.Refresh);
        refresh.Click += async (_, _) => await RefreshDataAsync();
        _refresh = refresh;
        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Color.Transparent
        };
        right.Controls.Add(CountLabel);
        right.Controls.Add(refresh);
        var bar = new Panel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(0, 0, 0, 10), BackColor = Color.Transparent };
        bar.Controls.Add(_toolbar);
        bar.Controls.Add(right);
        _bar = bar;

        // Dar pencerede komut düğmeleri kesilmez veya kaydırılmaz; alt satıra geçer ve çubuk yüksekliği içeriğe uyar.
        _toolbar.Layout += (_, _) => FitBar(_bar, _toolbar);

        Controls.Add(Grid);
        Controls.Add(StatusLabel);
        Controls.Add(bar);
        if (!string.IsNullOrWhiteSpace(note))
        {
            Controls.Add(Ui.Note(note));
        }
    }

    public const string RefreshText = "Yenile";

    private readonly SimpleButton _refresh;

    /// <summary>Listede görünen kayıt sayısı (arama süzgecinden sonra).</summary>
    internal LabelControl CountLabel { get; }

    protected GridControl Grid { get; }

    protected internal GridView View { get; }

    /// <summary>Son işlemin sonucu (başarı veya hata) burada gösterilir.</summary>
    internal LabelControl StatusLabel { get; }

    internal IReadOnlyList<TRow> Rows => _rows;

    /// <summary>Ayrıntı paneli; modül ayrıntı göstermiyorsa <c>null</c>.</summary>
    internal DetailPanel? Detail { get; private set; }

    /// <summary>Seçili süzgecin başlığı; süzgeç yoksa <c>null</c>.</summary>
    internal string? ActiveFilter => _activeFilter >= 0 ? _filters[_activeFilter].Button.Text : null;

    internal IReadOnlyList<string> FilterNames => _filters.Select(filter => filter.Button.Text).ToList();

    internal TRow? SelectedRow => View.GetFocusedRow() as TRow;

    /// <summary>Alanın sütunu tabloda görünüyor mu (testler için).</summary>
    internal bool IsColumnVisible(string fieldName) => View.Columns[fieldName]?.Visible == true;

    /// <summary>Satır anahtarı; yenilemeden sonra aynı satırı yeniden seçmek için kullanılır.</summary>
    protected abstract int KeyOf(TRow row);

    /// <summary>Arka plan iş parçacığında çalışır: servisten okur ve satırlara çevirir.</summary>
    protected abstract OperationResult<IReadOnlyList<TRow>> LoadRows();

    /// <summary>Kimliği verilen satırı seçer (testler ve yenileme sonrası için).</summary>
    internal bool Select(int key)
    {
        for (var handle = 0; handle < View.RowCount; handle++)
        {
            if (View.GetRow(handle) is TRow row && KeyOf(row) == key)
            {
                View.FocusedRowHandle = handle;
                return true;
            }
        }

        return false;
    }

    internal SimpleButton? FindAction(string text) =>
        text == RefreshText ? _refresh : _toolbar.Controls.OfType<SimpleButton>().FirstOrDefault(button => button.Text == text);

    public override async Task RefreshDataAsync()
    {
        var selectedKey = SelectedRow is { } selected ? KeyOf(selected) : (int?)null;
        var result = await UiOperation.RunAsync(this, LoadRows);
        if (IsClosed)
        {
            return;
        }

        if (!result.IsSuccess)
        {
            Context.Dialogs.ShowError(FindForm(), result.Error!);
            return;
        }

        _rows = result.Value;
        Grid.DataSource = _rows;
        if (!_formatted)
        {
            Ui.FormatColumns(View);
            ConfigureView();
            _formatted = true;
        }

        UpdateColumns();
        Ui.FitColumns(View);
        UpdateCount();

        if (selectedKey is { } key)
        {
            Select(key);
        }

        OnRowsLoaded();
        UpdateActionStates();
        UpdateDetail();
    }

    /// <summary>Seçili kaydın ayrıntısı; ayrıntı paneli açan modüller geçersiz kılar. Yalnızca satırdaki değerleri biçimlendirir.</summary>
    protected virtual RecordDetail? Describe(TRow row) => null;

    /// <summary>Listenin sağına seçili kaydın ayrıntı panelini ekler. Panel genişliği ekran genişliğine göre ayarlanır.</summary>
    protected void EnableDetails(string emptyText = DetailEmptyText)
    {
        Detail = new DetailPanel(emptyText) { Dock = DockStyle.Right, Width = 340 };
        var gap = new Panel { Dock = DockStyle.Right, Width = 12, BackColor = Color.Transparent };
        Controls.Add(Detail);
        Controls.Add(gap);

        // Dolduran denetim (tablo veya bölünmüş görünüm) en önde kalır; panel ve boşluk ondan önce yerleşir.
        Controls.SetChildIndex(Detail, 1);
        Controls.SetChildIndex(gap, 1);
        Resize += (_, _) => SizeDetail();
    }

    /// <summary>
    /// Listenin üstüne durum süzgeçleri ekler; ilk seçenek bütün kayıtları gösterir. Süzgeç yalnızca görünümü daraltır, veriyi değiştirmez.
    /// Ekranda komut düğmesi yoksa süzgeçler araç çubuğunun boş kalan satırına yerleşir; listeye daha çok yer kalır. Bu nedenle komutlar
    /// eklendikten sonra çağrılır.
    /// </summary>
    protected void AddFilters(params (string Text, Func<TRow, bool> Match)[] filters)
    {
        var ownRow = _toolbar.Controls.Count > 0;
        var panel = !ownRow ? _toolbar : new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            WrapContents = true,
            Padding = new Padding(0, 0, 0, 8),
            BackColor = Color.Transparent
        };
        var label = new LabelControl { Text = "Göster:", Padding = new Padding(0, 9, 6, 0) };
        label.Appearance.ForeColor = Theme.TextMuted;
        panel.Controls.Add(label);
        foreach (var (text, match) in new (string, Func<TRow, bool>?)[] { (AllFilterText, null) }.Concat(filters.Select(f => (f.Text, (Func<TRow, bool>?)f.Match))))
        {
            // Genişlik metne göre otomatik; modül yüklenirken DPI ölçeği bir kez uygulanır (çift ölçekleme olmaz). Düz düğme kullanılır:
            // seçili durumun rengi skin'e bırakılmaz, her durumda kurumsal yeşil gösterilir.
            var button = new SimpleButton
            {
                Text = text,
                AutoSize = true,
                Height = Ui.ButtonHeight,
                MinimumSize = new Size(0, Ui.ButtonHeight),
                Padding = new Padding(8, 0, 8, 0),
                Margin = new Padding(0, 0, 6, 4),
                AllowFocus = true
            };
            var index = _filters.Count;
            button.Click += (_, _) => SelectFilter(index);
            _filters.Add((button, match));
            panel.Controls.Add(button);
        }

        if (ownRow)
        {
            Controls.Add(panel);
            Controls.SetChildIndex(panel, Controls.GetChildIndex(_bar));
            panel.Layout += (_, _) => FitBar(panel, panel);
        }

        SelectFilter(0);
    }

    private void SelectFilter(int index)
    {
        _activeFilter = index;
        for (var position = 0; position < _filters.Count; position++)
        {
            StyleFilter(_filters[position].Button, position == index);
        }

        _filter = _filters[index].Match;
        View.RefreshData();
        UpdateCount();
        UpdateActionStates();
        UpdateDetail();
    }

    /// <summary>
    /// Akış panelindeki düğmeler alt satıra geçtiğinde kapsayan çubuğun yüksekliğini içeriğe uydurur (<paramref name="container"/> akış
    /// panelinin kendisi veya onu dolduran çubuk olabilir).
    /// </summary>
    private static void FitBar(Control container, FlowLayoutPanel flow)
    {
        if (flow.Width <= 0 || flow.Controls.Count == 0)
        {
            return;
        }

        // Layout olayı yerleşimden önce çalışır; konumlar yerine verilen genişlikteki tercih edilen (satır kaydırılmış) boyut kullanılır.
        var preferred = flow.GetPreferredSize(new Size(flow.Width, 0)).Height;
        var height = container == flow ? preferred : preferred + container.Padding.Vertical;
        if (Math.Abs(container.Height - height) > 1)
        {
            container.Height = height;
        }
    }

    /// <summary>Başlığı verilen süzgeci seçer (genel bakıştan yönlendirme ve testler için). Bulunamazsa false.</summary>
    public bool ApplyFilter(string text)
    {
        var filter = _filters.FirstOrDefault(candidate => candidate.Button.Text == text);
        if (filter.Button is null)
        {
            return false;
        }

        SelectFilter(_filters.IndexOf(filter));
        return true;
    }

    /// <summary>Seçili süzgeç kurumsal yeşil zeminle ve kalın yazıyla gösterilir; anlam yalnızca renge bağlı kalmaz.</summary>
    private static void StyleFilter(SimpleButton button, bool selected)
    {
        foreach (var appearance in new[] { button.Appearance, button.AppearanceHovered, button.AppearancePressed })
        {
            appearance.BackColor = selected ? Theme.Brand : appearance == button.AppearanceHovered ? Theme.BrandLight : Theme.Card;
            appearance.ForeColor = selected ? Color.White : Theme.Text;
            appearance.Font = selected ? Theme.Semibold(9.5f) : Theme.Regular(9.5f);
            appearance.Options.UseBackColor = true;
            appearance.Options.UseForeColor = true;
            appearance.Options.UseFont = true;
        }

        button.AccessibleDescription = selected ? "Seçili süzgeç" : null;
    }

    private void FilterRow(object? sender, RowFilterEventArgs e)
    {
        if (_filter is null || e.ListSourceRow < 0 || e.ListSourceRow >= _rows.Count)
        {
            return;
        }

        e.Visible = _filter(_rows[e.ListSourceRow]);
        e.Handled = true;
    }

    private void UpdateDetail() => Detail?.Display(SelectedRow is { } row ? Describe(row) : null);

    private void SizeDetail()
    {
        if (Detail is null || Width <= 0)
        {
            return;
        }

        var scale = DeviceDpi / 96f;
        Detail.Width = (int)Math.Clamp(Width * 0.34f, 280 * scale, 460 * scale);
    }

    /// <summary>Tablo ilk kez dolduğunda ek görünüm ayarları için.</summary>
    protected virtual void ConfigureView()
    {
    }

    /// <summary>Her yüklemede, genişlikler hesaplanmadan önce çağrılır; yalnızca değeri olduğunda gösterilen sütunlar içindir.</summary>
    protected virtual void UpdateColumns()
    {
    }

    protected virtual void OnRowsLoaded()
    {
    }

    /// <summary>Satır gerektirmeyen birincil komut düğmesi ekler (ör. yeni kayıt, eşleştirme).</summary>
    protected SimpleButton AddCommand(string text, Func<Task> action, string? icon = null)
    {
        var button = Ui.Button(text, icon: icon ?? Icons.Plus, primary: true);
        button.Click += async (_, _) => await action();
        _toolbar.Controls.Add(button);
        return button;
    }

    /// <summary>Seçili satır üzerinde çalışan, koşula göre etkinleşen bir işlem düğmesi ekler.</summary>
    protected SimpleButton AddRowAction(string text, Func<TRow, Task> action, Func<TRow, bool> isEnabled, string? icon = null)
    {
        var button = Ui.Button(text, icon: icon);
        button.Enabled = false;
        button.Click += async (_, _) =>
        {
            if (SelectedRow is { } row)
            {
                await action(row);
            }
        };
        _toolbar.Controls.Add(button);
        _rowActions.Add((button, isEnabled));
        return button;
    }

    /// <summary>
    /// Görünen kayıt sayısı. Bir süzgeç kayıtları gizliyorsa toplam ve süzgecin adı da yazılır; böylece süzgeç yüzünden görünmeyen bir kayıt
    /// "kaydedilmemiş" sanılmaz.
    /// </summary>
    private void UpdateCount() => CountLabel.Text = _filter is not null && View.RowCount < _rows.Count
        ? $"{View.RowCount} / {_rows.Count} kayıt · süzgeç: {ActiveFilter}"
        : $"{View.RowCount} kayıt";

    /// <summary>
    /// Yeni kayıt oluşturulduktan sonra listeyi yeniden okur, süzgeci "Tümü"ye alır ve yeni kaydı seçer; yeni kayıt bir süzgeç yüzünden
    /// gizlenmez. Yeni kayıt, yenilemeden önce listede olmayan anahtarla tanınır.
    /// </summary>
    protected async Task RefreshAndRevealNewAsync()
    {
        var before = _rows.Select(KeyOf).ToHashSet();
        if (_filters.Count > 0)
        {
            SelectFilter(0);
        }

        await RefreshDataAsync();
        if (IsClosed)
        {
            return;
        }

        if (_rows.FirstOrDefault(row => !before.Contains(KeyOf(row))) is { } created)
        {
            Select(KeyOf(created));
            UpdateDetail();
        }
    }

    protected void UpdateActionStates()
    {
        var row = SelectedRow;
        foreach (var (button, isEnabled) in _rowActions)
        {
            button.Enabled = row is not null && isEnabled(row);
        }
    }

    /// <summary>
    /// Bir iş işlemini arka planda çalıştırır; hata Business mesajıyla gösterilir, başarı durum satırına yazılır. Sonuç ne olursa olsun liste
    /// yeniden okunur (çakışma veya süre aşımı durumu değiştirmiş olabilir).
    /// </summary>
    protected async Task<bool> ExecuteAsync(Func<OperationResult> operation, string successMessage)
    {
        var result = await UiOperation.RunAsync(this, operation);
        if (IsClosed)
        {
            return result.IsSuccess;
        }

        if (result.IsSuccess)
        {
            Ui.ShowSuccess(StatusLabel, successMessage);
        }
        else
        {
            Ui.ShowError(StatusLabel, ErrorTexts.Title(result.Error!.Code) + ": " + result.Error.Message);
            Context.Dialogs.ShowError(FindForm(), result.Error);
        }

        await RefreshDataAsync();
        return result.IsSuccess;
    }
}
