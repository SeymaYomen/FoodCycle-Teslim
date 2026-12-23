using DevExpress.XtraBars.Navigation;
using DevExpress.XtraEditors;
using FoodCycle.Entities.Users;
using FoodCycle.UI.Common;
using FoodCycle.UI.Modules;

namespace FoodCycle.UI.Forms;

/// <summary>
/// Oturum açıldıktan sonraki ana pencere. Soldaki menü kullanıcının izinlerine göre kurulur (UC-02); menüde görünmeyen bir işlem yine de Business'ta
/// reddedilir. Çıkışta oturum bilgisi bırakılır ve giriş penceresine dönülür.
/// </summary>
internal sealed class MainForm : FoodCycleForm
{
    private readonly UiContext _context;
    private readonly AccordionControl _menu;
    private readonly PanelControl _content;
    private readonly LabelControl _title;
    private readonly Dictionary<string, ModuleBase> _modules = [];
    private readonly List<(string Text, Func<ModuleBase> Create)> _entries = [];

    public MainForm(UiContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Text = "FoodCycle — Gıda Köprüsü";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1280, 760);
        MinimumSize = new Size(1024, 640);

        _menu = new AccordionControl
        {
            Dock = DockStyle.Left,
            Width = 264,
            ShowFilterControl = ShowFilterControl.Never,
            AllowItemSelection = true
        };
        _menu.Appearance.Item.Normal.Font = Theme.Regular(10f);
        _menu.Appearance.Item.Normal.Options.UseFont = true;
        _menu.Appearance.Group.Normal.Font = Theme.Semibold(9f);
        _menu.Appearance.Group.Normal.ForeColor = Theme.TextMuted;
        _menu.Appearance.Group.Normal.Options.UseFont = true;
        _menu.Appearance.Group.Normal.Options.UseForeColor = true;

        // Seçili ve üzerine gelinen menü öğesi kurumsal yeşil tonlarında gösterilir (skin'in varsayılan vurgu rengi yerine).
        _menu.Appearance.Item.Pressed.BackColor = Theme.BrandLight;
        _menu.Appearance.Item.Pressed.ForeColor = Theme.BrandDark;
        _menu.Appearance.Item.Pressed.Font = Theme.Semibold(10f);
        _menu.Appearance.Item.Pressed.Options.UseBackColor = true;
        _menu.Appearance.Item.Pressed.Options.UseForeColor = true;
        _menu.Appearance.Item.Pressed.Options.UseFont = true;
        _menu.Appearance.Item.Hovered.BackColor = Theme.Surface;
        _menu.Appearance.Item.Hovered.ForeColor = Theme.Text;
        _menu.Appearance.Item.Hovered.Options.UseBackColor = true;
        _menu.Appearance.Item.Hovered.Options.UseForeColor = true;
        _menu.ElementClick += async (_, e) =>
        {
            if (e.Element.Style == ElementStyle.Item && e.Element.Tag is string text)
            {
                await ShowModuleAsync(text);
            }
        };

        _content = new PanelControl { Dock = DockStyle.Fill, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
        _title = Ui.Heading(string.Empty, 16f);
        _title.Dock = DockStyle.Fill;
        _title.Padding = new Padding(20, 14, 0, 0);
        var pageHeader = new PanelControl { Dock = DockStyle.Top, Height = 52, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
        pageHeader.Controls.Add(_title);

        var roleText = DisplayNames.Of(context.User.Role) + " · " + (context.Services.IsDemoDatabase ? "Demo veri tabanı" : "Üretim veri tabanı");
        Banner = new BrandBanner("FoodCycle", "Gıda Köprüsü · ihtiyaç fazlası gıdanın kurumlara kural tabanlı dağıtımı", 64)
        {
            RightTitle = context.User.Name,
            RightSubtitle = roleText,
            RightReserve = 142
        };
        LogoutButton = Ui.Button("Çıkış yap", 124, Icons.Logout);
        Theme.OnBrand(LogoutButton);
        Ui.SetIcon(LogoutButton, Icons.Logout, Color.White);
        LogoutButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        LogoutButton.Click += (_, _) => Logout();
        Banner.Controls.Add(LogoutButton);
        Banner.Resize += (_, _) => PlaceLogout();

        var status = new PanelControl { Dock = DockStyle.Bottom, Height = 28, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
        StatusText = new LabelControl
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 6, 0, 0),
            AutoEllipsis = true
        };
        DatabasePathLink = new HyperlinkLabelControl
        {
            Dock = DockStyle.Right,
            Padding = new Padding(12, 6, 12, 0),
            Visible = !string.IsNullOrEmpty(context.Services.DatabaseFile),
            ToolTip = context.Services.DatabaseFile
        };
        DatabasePathLink.Appearance.Font = Theme.Regular(8.5f);
        DatabasePathLink.Appearance.LinkColor = Theme.Brand;
        DatabasePathLink.Click += (_, _) => ShowDatabasePath(!_fullDatabasePath);
        ShowDatabasePath(false);
        StatusText.Appearance.ForeColor = Theme.TextMuted;
        StatusText.Appearance.Font = Theme.Regular(8.5f);
        status.Controls.Add(StatusText);
        status.Controls.Add(DatabasePathLink);

        var right = new PanelControl { Dock = DockStyle.Fill, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
        right.Controls.Add(_content);
        right.Controls.Add(pageHeader);
        Controls.Add(right);
        Controls.Add(_menu);
        Controls.Add(status);
        Controls.Add(Banner);

        BuildMenu();
        Shown += async (_, _) =>
        {
            PlaceLogout();
            if (_entries.Count > 0)
            {
                await ShowModuleAsync(_entries[0].Text);
            }
        };
    }

    /// <summary>Üstteki marka bandı (oturum açan kişi ve rol sağda).</summary>
    internal BrandBanner Banner { get; }

    internal SimpleButton LogoutButton { get; }

    internal LabelControl StatusText { get; }

    /// <summary>Durum çubuğunda veri tabanı dosyasının tam yolunu gösterir veya kısaltır.</summary>
    internal HyperlinkLabelControl DatabasePathLink { get; }

    private bool _fullDatabasePath;

    internal void ShowDatabasePath(bool full)
    {
        _fullDatabasePath = full;
        var services = _context.Services;
        StatusText.Text = $"Oturum: {_context.User.Name} ({_context.User.Email}) · Rol: {DisplayNames.Of(_context.User.Role)} · "
            + (full ? services.DatabaseDescription : services.DatabaseShortDescription);
        DatabasePathLink.Text = full ? "Yolu kısalt" : "Tam yolu göster";
    }

    /// <summary>Kullanıcı çıkış yaptıysa <c>true</c>; pencere kapatıldıysa uygulama sonlanır.</summary>
    internal bool LogoutRequested { get; private set; }

    internal IReadOnlyList<string> MenuItems => _entries.Select(entry => entry.Text).ToList();

    internal ModuleBase? ActiveModule { get; private set; }

    /// <summary>Sol menü (testler için: seçili öğe görünümü).</summary>
    internal DevExpress.XtraBars.Navigation.AccordionControl NavigationMenu => _menu;

    internal Task ShowModuleAsync(string text) => ShowModuleAsync(text, null);

    /// <summary>
    /// Ekranı açar; <paramref name="filter"/> verilmişse ve ekranda böyle bir süzgeç varsa onu seçer. Menüden açılışta (süzgeç yok) liste
    /// "Tümü" ile açılır: genel bakıştan seçilmiş eski bir süzgeç kayıtları gizlemeye devam etmez.
    /// </summary>
    internal async Task ShowModuleAsync(string text, string? filter)
    {
        var entry = _entries.First(e => e.Text == text);
        if (!_modules.TryGetValue(text, out var module))
        {
            module = entry.Create();
            module.Dock = DockStyle.Fill;
            _modules[text] = module;
            _content.Controls.Add(module);
        }

        // Yalnızca etkin ekran görünür; gizli ekranlar çizilmez ve klavye odağı almaz.
        foreach (var other in _modules.Values.Where(other => !ReferenceEquals(other, module)))
        {
            other.Visible = false;
        }

        module.Visible = true;
        module.BringToFront();
        ActiveModule = module;
        _title.Text = module.Title;
        var element = _menu.GetElements().FirstOrDefault(e => e.Tag as string == text);
        if (element is not null)
        {
            _menu.SelectedElement = element;
        }

        if (module is IFilterableModule filterable)
        {
            filterable.ApplyFilter(filter ?? GridModule<object>.AllFilterText);
        }

        await module.RefreshDataAsync();
    }

    private void PlaceLogout()
    {
        var margin = (int)(16 * DeviceDpi / 96f);
        LogoutButton.Location = new Point(Banner.Width - LogoutButton.Width - margin, (Banner.Height - LogoutButton.Height) / 2);
        Banner.RightReserve = LogoutButton.Width + margin;
    }

    internal void Logout()
    {
        LogoutRequested = true;
        Close();
    }

    private void BuildMenu()
    {
        var c = _context;
        var overview = (OverviewModule.MenuText, (Func<ModuleBase>)(() => new OverviewModule(c, ShowModuleAsync, ShowModuleAsync)), c.Can(Permission.ViewStatistics), Icons.Overview);
        if (c.Can(Permission.ViewAllRecords))
        {
            Add("YÖNETİM", [
                overview,
                ("Kullanıcılar", () => new UsersModule(c), c.Can(Permission.ManageUsers), Icons.Users),
                ("Eşleştirme", () => new MatchingModule(c), c.Can(Permission.RunMatching), Icons.Matching),
                ("Tahsisler ve teslimatlar", () => new AllocationsModule(c), true, Icons.Truck),
                ("Bağışlar", () => new DonationsModule(c), true, Icons.Donation),
                ("İhtiyaç talepleri", () => new NeedRequestsModule(c), true, Icons.Need),
                ("İşlem geçmişi", () => new AuditModule(c), true, Icons.History),
                ("Raporlar", () => new ReportsModule(c), c.Can(Permission.ViewStatistics), Icons.Chart)
            ]);
        }
        else if (c.Can(Permission.ViewOwnDonations))
        {
            Add("BAĞIŞÇI", [
                overview,
                ("Bağışlarım", () => new DonationsModule(c), true, Icons.Donation),
                ("Tahsislerim", () => new AllocationsModule(c), true, Icons.Truck),
                ("Raporlar", () => new ReportsModule(c), c.Can(Permission.ViewStatistics), Icons.Chart)
            ]);
        }
        else if (c.Can(Permission.ViewOwnNeedRequests))
        {
            Add("ALICI KURUM", [
                overview,
                ("Teklifler ve teslimatlar", () => new AllocationsModule(c), true, Icons.Truck),
                ("Taleplerim", () => new NeedRequestsModule(c), true, Icons.Need),
                ("Raporlar", () => new ReportsModule(c), c.Can(Permission.ViewStatistics), Icons.Chart)
            ]);
        }
        else if (c.Can(Permission.ClaimDeliveryTask) || c.Can(Permission.ReportPickedUp))
        {
            Add("GÖNÜLLÜ", [
                overview,
                ("Açık görevler", () => new OpenTasksModule(c), c.Can(Permission.ClaimDeliveryTask), Icons.Hand),
                ("Görevlerim", () => new AllocationsModule(c), c.Can(Permission.ReportPickedUp), Icons.Tasks),
                ("Raporlar", () => new ReportsModule(c), c.Can(Permission.ViewStatistics), Icons.Chart)
            ]);
        }
    }

    private void Add(string groupText, IEnumerable<(string Text, Func<ModuleBase> Create, bool Allowed, string Icon)> items)
    {
        var group = new AccordionControlElement { Style = ElementStyle.Group, Text = groupText, Expanded = true };
        foreach (var (text, create, allowed, icon) in items.Where(item => item.Allowed))
        {
            _entries.Add((text, create));
            var element = new AccordionControlElement { Style = ElementStyle.Item, Text = text, Tag = text };
            element.ImageOptions.SvgImage = Icons.Get(icon, Theme.Brand);
            element.ImageOptions.SvgImageSize = new Size(20, 20);
            group.Elements.Add(element);
        }

        _menu.Elements.Add(group);
    }
}
