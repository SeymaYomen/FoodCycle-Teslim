using System.Drawing.Drawing2D;
using DevExpress.XtraEditors;
using FoodCycle.Business.Common;
using FoodCycle.Business.Reporting;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;

namespace FoodCycle.UI.Modules;

/// <summary>
/// Rolün başlangıç ekranı: rol kapsamlı özet kartları, tahsis durumlarının dağılımı ve rolün sıradaki adımları. Bütün sayılar Business'ın salt
/// okunur raporundan (<see cref="ReportingService"/>; gönüllüde ayrıca açık görev listesinden) gelir; burada yalnızca sayılır ve gösterilir,
/// miktar veya durum hesaplanmaz. Farklı birimlerdeki miktarlar toplanmaz. Ekran veri tabanına yazmaz. Bir karta tıklamak ilgili ekranı açar.
/// </summary>
internal sealed class OverviewModule : ModuleBase
{
    public const string MenuText = "Genel bakış";

    public const string AttentionTitle = "Dikkat gerektirenler";
    public const string AttentionEmptyText = "Şu anda dikkat gerektiren kayıt yok.";

    private readonly Func<string, Task> _navigate;
    private readonly Func<string, string?, Task> _navigateFiltered;
    private readonly List<KpiTile> _tiles = [];
    private readonly InfoCard _statusCard;
    private readonly InfoCard _stepsCard;
    private readonly AttentionCard? _attention;
    private readonly Panel _cards;

    /// <param name="navigateFiltered">Ekranı açıp verilen süzgeci seçer; verilmezse yalnızca ekran açılır.</param>
    public OverviewModule(UiContext context, Func<string, Task> navigate, Func<string, string?, Task>? navigateFiltered = null)
        : base(context, MenuText)
    {
        _navigate = navigate ?? throw new ArgumentNullException(nameof(navigate));
        _navigateFiltered = navigateFiltered ?? ((target, _) => navigate(target));
        StatusLabel = Ui.Message();
        StatusLabel.Appearance.ForeColor = Theme.TextMuted;

        var welcome = new LabelControl
        {
            Text = $"Hoş geldiniz, {context.User.Name}",
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Padding = new Padding(0, 0, 0, 2)
        };
        welcome.Appearance.Font = Theme.Semibold(14f);
        welcome.Appearance.ForeColor = Theme.Text;
        var intro = new LabelControl
        {
            Text = IntroFor(context),
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Padding = new Padding(0, 0, 0, 12)
        };
        intro.Appearance.ForeColor = Theme.TextMuted;
        intro.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var tiles = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
        tiles.Resize += (_, _) => ArrangeTiles(tiles);
        foreach (var (caption, hint, icon, target) in TileDefinitions(context))
        {
            var tile = new KpiTile(caption, hint, icon, target, AttentionToneOf(context, caption));
            if (target is not null)
            {
                tile.Click += async (_, _) => await _navigate(target);
            }

            _tiles.Add(tile);
            tiles.Controls.Add(tile);
        }

        _statusCard = new InfoCard("Tahsis durumları", "Henüz tahsis yok.") { Dock = DockStyle.Left, Width = 360 };
        _stepsCard = new InfoCard("Sıradaki adımlar", string.Empty) { Dock = DockStyle.Fill };
        _stepsCard.SetLines(StepsFor(context).Select((step, index) => ((index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), step)).ToList(), numbered: true);
        var cards = new Panel { Dock = DockStyle.Top, Height = 300, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
        cards.Controls.Add(_stepsCard);
        cards.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 16, BackColor = Color.Transparent });
        cards.Controls.Add(_statusCard);
        _cards = cards;
        cards.SizeChanged += (_, _) => FitCards();

        var footnote = new LabelControl
        {
            Text = "Sayılar yalnızca yetkinizdeki kayıtları kapsar ve Business raporundan okunur; bu ekran veri tabanını değiştirmez. Miktarlar farklı "
                + "birimlerde olabileceği için toplanmaz; ayrıntı için \"Raporlar\" ekranını kullanın. Bir karta tıklayarak ilgili ekranı açabilirsiniz.",
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Padding = new Padding(0, 12, 0, 0)
        };
        footnote.Appearance.ForeColor = Theme.TextMuted;
        footnote.Appearance.Font = Theme.Regular(8.5f);
        footnote.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        StatusLabel.Dock = DockStyle.Top;
        StatusLabel.Appearance.Font = Theme.Regular(8.5f);
        StatusLabel.Padding = new Padding(0, 0, 0, 10);

        var scroll = new XtraScrollableControl { Dock = DockStyle.Fill };
        scroll.Controls.Add(footnote);
        scroll.Controls.Add(cards);
        scroll.Controls.Add(tiles);
        if (context.Can(Permission.ViewAllRecords))
        {
            // Yönetici: işlem bekleyen ve sorunlu kayıtlar kartların üstünde; her satır ilgili ekranı uygun süzgeçle açar.
            _attention = new AttentionCard(AttentionTitle, AttentionEmptyText, item => _navigateFiltered(item.Target, item.Filter))
            {
                Dock = DockStyle.Top
            };
            scroll.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Color.Transparent });
            scroll.Controls.Add(_attention);
        }

        scroll.Controls.Add(StatusLabel);
        scroll.Controls.Add(intro);
        scroll.Controls.Add(welcome);
        Controls.Add(scroll);
    }

    /// <summary>
    /// Kartları satırlara dengeli böler: 6 kart 4 + 2 yerine 3 + 3, 5 kart 4 + 1 yerine 3 + 2 olur. Her satır genişliği doldurur.
    /// </summary>
    internal static IReadOnlyList<int> RowSizes(int count, int maxColumns)
    {
        if (count <= 0)
        {
            return [];
        }

        var rows = (count + maxColumns - 1) / maxColumns;
        return Enumerable.Range(0, rows).Select(row => count / rows + (row < count % rows ? 1 : 0)).ToList();
    }

    /// <summary>Alt kartların yüksekliğini içeriklerine göre ayarlar; satır kesilmez, boş alan kalmaz.</summary>
    private void FitCards()
    {
        var needed = Math.Max(_statusCard.NeededHeight(), _stepsCard.NeededHeight()) + _cards.Padding.Vertical;
        if (_cards.Height != needed)
        {
            _cards.Height = needed;
        }
    }

    /// <summary>Kullanıcının dikkatini gerektiren kartların tonu; değer sıfırsa kart olağan görünür.</summary>
    private static StatusTone? AttentionToneOf(UiContext context, string caption) => caption switch
    {
        "Teslim başarısız" => StatusTone.Danger,
        "Süresi doldu, işlenmedi" => StatusTone.Pending,

        // Alıcı kurumun kendi yanıtını veya onayını bekleyen kayıtlar.
        "Yanıt bekleyen teklif" or "Onay bekleyen teslimat" when context.Can(Permission.ViewOwnNeedRequests) && !context.Can(Permission.ViewAllRecords) =>
            StatusTone.Pending,
        _ => null
    };

    /// <summary>Kartları kullanılabilir genişliğe göre en çok 4 sütunlu, dengeli satırlara dizer.</summary>
    private void ArrangeTiles(Panel panel)
    {
        if (_tiles.Count == 0 || panel.Width <= 0)
        {
            return;
        }

        var scale = DeviceDpi / 96f;
        var gap = (int)(14 * scale);
        var columns = Math.Clamp((panel.Width + gap) / (int)(200 * scale + gap), 2, 4);
        var height = (int)(104 * scale);
        var index = 0;
        var top = 0;
        foreach (var size in RowSizes(_tiles.Count, columns))
        {
            var width = (panel.Width - gap * (size - 1)) / size;
            for (var column = 0; column < size; column++, index++)
            {
                var tile = _tiles[index];
                if (tile.Parent != panel)
                {
                    panel.Controls.Add(tile);
                }

                tile.Bounds = new Rectangle(column * (width + gap), top, width, height);
            }

            top += height + gap;
        }

        var total = top;
        if (panel.Height != total)
        {
            panel.Height = total;
        }
    }

    internal LabelControl StatusLabel { get; }

    /// <summary>Kartların başlıkları ve değerleri (testler için).</summary>
    internal IReadOnlyList<(string Caption, int? Value)> Tiles => _tiles.Select(tile => (tile.Caption, tile.Value)).ToList();

    /// <summary>Yöneticinin "Dikkat gerektirenler" listesi (testler için); yönetici dışındaki rollerde boş.</summary>
    internal IReadOnlyList<AttentionItem> AttentionItems => _attention?.Items ?? [];

    /// <summary>Durum kartındaki satırlar: durum adı ve sayısı (testler için).</summary>
    internal IReadOnlyList<(string Badge, string Text)> StatusLines => _statusCard.Lines;

    public override async Task RefreshDataAsync()
    {
        var result = await UiOperation.RunAsync(this, LoadData);
        if (IsClosed)
        {
            return;
        }

        if (!result.IsSuccess)
        {
            Ui.ShowError(StatusLabel, ErrorTexts.Message(result.Error!));
            Context.Dialogs.ShowError(FindForm(), result.Error!);
            return;
        }

        var (report, openTasks, problemCount) = result.Value;
        _attention?.SetItems(AttentionFor(report, problemCount ?? 0));
        var values = ValuesFor(report, openTasks);
        foreach (var tile in _tiles)
        {
            tile.Value = values.TryGetValue(tile.Caption, out var value) ? value : null;
        }

        _statusCard.SetLines(
            report.AllocationsByStatus
                .Where(row => row.Count > 0)
                .Select(row => (DisplayNames.Of(row.Status), $"{row.Count} tahsis"))
                .ToList(),
            numbered: false);
        FitCards();
        StatusLabel.Appearance.ForeColor = Theme.TextMuted;
        StatusLabel.Text = $"Son güncelleme: {TimeDisplay.ToLocal(report.GeneratedAtUtc).ToString(TimeDisplay.DateTimeFormat)}";
    }

    private OperationResult<(ActivityReport Report, int? OpenTasks, int? ProblemCount)> LoadData()
    {
        var report = Context.Services.Reports.GetReport(Context.ActorId, ReportPeriod.All);
        if (!report.IsSuccess)
        {
            return OperationResult<(ActivityReport, int?, int?)>.Failure(report.Error!);
        }

        int? openTasks = null;
        if (Context.Can(Permission.ClaimDeliveryTask))
        {
            var tasks = Context.Services.AllocationQueries.ListOpenDeliveryTasks(Context.ActorId);
            if (!tasks.IsSuccess)
            {
                return OperationResult<(ActivityReport, int?, int?)>.Failure(tasks.Error!);
            }

            openTasks = tasks.Value.Count;
        }

        int? problems = null;
        if (_attention is not null)
        {
            // Sorun kaydı Business görünümünde işaretlidir; burada yalnızca hâlâ teslimatta olanlar sayılır.
            var allocations = Context.Services.AllocationQueries.ListAllocations(Context.ActorId);
            if (!allocations.IsSuccess)
            {
                return OperationResult<(ActivityReport, int?, int?)>.Failure(allocations.Error!);
            }

            problems = allocations.Value.Count(allocation => allocation.HasProblemReport
                && allocation.Status is AllocationStatus.PickedUp or AllocationStatus.AwaitingConfirmation);
        }

        return OperationResult<(ActivityReport, int?, int?)>.Success((report.Value, openTasks, problems));
    }

    /// <summary>Yöneticinin dikkat listesi; yalnızca sayısı sıfırdan büyük olan maddeler gösterilir. Sayılar Business raporundan okunur.</summary>
    internal static IReadOnlyList<AttentionItem> AttentionFor(ActivityReport report, int problemCount)
    {
        const string allocations = "Tahsisler ve teslimatlar";
        var items = new List<AttentionItem>
        {
            new(report.OverdueUnprocessedCount, "tahsisin rezervasyon süresi doldu, henüz işlenmedi", StatusTone.Pending, allocations,
                AllocationsModule.ProblemFilterText),
            new(problemCount, "teslimat için sorun kaydı var", StatusTone.Danger, allocations, AllocationsModule.ProblemFilterText),
            new(CountOf(report, AllocationStatus.Proposed), "teklif alıcı kurumun yanıtını bekliyor", StatusTone.Pending, allocations,
                AllocationsModule.PendingFilterText),
            new(CountOf(report, AllocationStatus.Accepted), "kabul edilmiş tahsis gönüllü bekliyor", StatusTone.Info, allocations,
                AllocationsModule.ActiveFilterText),
            new(report.AwaitingConfirmationCount, "teslimat alıcı kurumun onayını bekliyor", StatusTone.Progress, allocations,
                AllocationsModule.ActiveFilterText),
            new(report.Needs.Count(need => need.Status == NeedRequestStatus.Open && need.OpenCapacity > 0),
                "açık talepte karşılanmamış kapasite var; eşleştirme çalıştırılabilir", StatusTone.Success, "Eşleştirme", null)
        };
        return items.Where(item => item.Count > 0).ToList();
    }

    private static int CountOf(ActivityReport report, AllocationStatus status) =>
        report.AllocationsByStatus.Where(row => row.Status == status).Sum(row => row.Count);

    private static Dictionary<string, int> ValuesFor(ActivityReport report, int? openTasks)
    {
        var values = new Dictionary<string, int>
        {
            ["Bağış"] = report.DonationCount,
            ["Bağışlarım"] = report.DonationCount,
            ["Kullanılabilir ürün"] = report.Products.Count(product => product.Available > 0),
            ["Açık ihtiyaç talebi"] = report.Needs.Count(need => need.Status == NeedRequestStatus.Open),
            ["Açık talebim"] = report.Needs.Count(need => need.Status == NeedRequestStatus.Open),
            ["Yanıt bekleyen teklif"] = CountOf(report, AllocationStatus.Proposed),
            ["Onay bekleyen teslimat"] = report.AwaitingConfirmationCount,
            ["Onaylı teslimat"] = report.ConfirmedDeliveries.Count,
            ["Teslim başarısız"] = report.DeliveryFailedCount,
            ["Süresi doldu, işlenmedi"] = report.OverdueUnprocessedCount,
            ["Aktif kullanıcı"] = report.UserCounts.Sum(row => row.Active),
            ["Yoldaki gıda"] = CountOf(report, AllocationStatus.PickedUp)
        };
        if (report.VolunteerTaskCount is { } tasks)
        {
            values["Görevlerim"] = tasks;
        }

        if (openTasks is { } open)
        {
            values["Açık görev"] = open;
        }

        return values;
    }

    private static IEnumerable<(string Caption, string Hint, string Icon, string? Target)> TileDefinitions(UiContext context)
    {
        if (context.Can(Permission.ViewAllRecords))
        {
            yield return ("Bağış", "Kayıtlı bağış sayısı", Icons.Donation, "Bağışlar");
            yield return ("Açık ihtiyaç talebi", "Karşılanmayı bekleyen talepler", Icons.Need, "İhtiyaç talepleri");
            yield return ("Yanıt bekleyen teklif", "Alıcı kurumun kararını bekliyor", Icons.Matching, "Tahsisler ve teslimatlar");
            yield return ("Onay bekleyen teslimat", "Bırakıldı, kurum onayı bekleniyor", Icons.Truck, "Tahsisler ve teslimatlar");
            yield return ("Onaylı teslimat", "Kurumca onaylanan teslimatlar", Icons.Check, "Raporlar");
            yield return ("Teslim başarısız", "Başarısız olarak kapatılanlar", Icons.Close, "Tahsisler ve teslimatlar");
            yield return ("Süresi doldu, işlenmedi", "Rezervasyon süresi geçmiş tahsisler", Icons.Warning, "Tahsisler ve teslimatlar");
            yield return ("Aktif kullanıcı", "Giriş yapabilen hesaplar", Icons.Users, "Kullanıcılar");
        }
        else if (context.Can(Permission.ViewOwnDonations))
        {
            yield return ("Bağışlarım", "Kaydettiğiniz bağışlar", Icons.Donation, "Bağışlarım");
            yield return ("Kullanılabilir ürün", "Dağıtılabilir miktarı olan ürünler", Icons.Box, "Bağışlarım");
            yield return ("Yanıt bekleyen teklif", "Kurum kararını bekleyen tahsisler", Icons.Matching, "Tahsislerim");
            yield return ("Onay bekleyen teslimat", "Bırakıldı, kurum onayı bekleniyor", Icons.Truck, "Tahsislerim");
            yield return ("Onaylı teslimat", "Kurumca onaylanan teslimatlar", Icons.Check, "Raporlar");
            yield return ("Teslim başarısız", "Başarısız olarak kapatılanlar", Icons.Close, "Tahsislerim");
        }
        else if (context.Can(Permission.ViewOwnNeedRequests))
        {
            yield return ("Açık talebim", "Karşılanmayı bekleyen talepleriniz", Icons.Need, "Taleplerim");
            yield return ("Yanıt bekleyen teklif", "Kabul veya ret bekliyor", Icons.Matching, "Teklifler ve teslimatlar");
            yield return ("Onay bekleyen teslimat", "Size bırakıldı, onayınızı bekliyor", Icons.Truck, "Teklifler ve teslimatlar");
            yield return ("Onaylı teslimat", "Onayladığınız teslimatlar", Icons.Check, "Raporlar");
            yield return ("Teslim başarısız", "Başarısız olarak kapatılanlar", Icons.Close, "Teklifler ve teslimatlar");
        }
        else
        {
            if (context.Can(Permission.ClaimDeliveryTask))
            {
                yield return ("Açık görev", "Üstlenilebilecek teslimatlar", Icons.Hand, "Açık görevler");
            }

            yield return ("Görevlerim", "Size atanan teslimatlar", Icons.Tasks, "Görevlerim");
            yield return ("Yoldaki gıda", "Teslim aldınız, bırakılacak", Icons.Box, "Görevlerim");
            yield return ("Onay bekleyen teslimat", "Bıraktınız, kurum onayı bekleniyor", Icons.Truck, "Görevlerim");
            yield return ("Onaylı teslimat", "Kurumca onaylanan teslimatlarınız", Icons.Check, "Raporlar");
        }
    }

    private static string IntroFor(UiContext context) =>
        context.Can(Permission.ViewAllRecords)
            ? "Sistemin genel durumu: bağışlar, talepler, eşleştirme önerileri ve teslimatlar."
            : context.Can(Permission.ViewOwnDonations)
                ? "Bağışlarınızın ve tahsislerinin durumu."
                : context.Can(Permission.ViewOwnNeedRequests)
                    ? "Kurumunuzun talepleri, gelen teklifler ve teslimatlar."
                    : "Teslimat görevleriniz ve üstlenilebilecek açık görevler.";

    private static IReadOnlyList<string> StepsFor(UiContext context) =>
        context.Can(Permission.ViewAllRecords)
            ?
            [
                "\"Kullanıcılar\" ekranından bağışçı, alıcı kurum ve gönüllü hesaplarını oluşturun.",
                "Bağış ve talepler geldikçe \"Eşleştirme\" ekranından eşleştirmeyi çalıştırın.",
                "\"Tahsisler ve teslimatlar\" ekranında teslimatları izleyin; takılan teslimatlar için sorun kaydı açın.",
                "\"Raporlar\" ve \"İşlem geçmişi\" ile sonuçları ve kayıtları denetleyin."
            ]
            : context.Can(Permission.ViewOwnDonations)
                ?
                [
                    "\"Bağışlarım\" ekranında \"Yeni bağış\" ile ürünleri kalem kalem kaydedin.",
                    "Yönetici eşleştirme yaptığında tahsisler \"Tahsislerim\" ekranında görünür.",
                    "Gönüllü gıdayı teslim aldığında durum \"Teslim alındı\" olur.",
                    "Kurum onayından sonra teslimat \"Raporlar\" ekranına yansır."
                ]
                : context.Can(Permission.ViewOwnNeedRequests)
                    ?
                    [
                        "\"Taleplerim\" ekranında \"Yeni talep\" ile ihtiyacınızı bildirin.",
                        "Gelen teklifleri rezervasyon süresi içinde kabul edin veya reddedin.",
                        "Gıda kurumunuza bırakıldığında \"Teslimi onayla\" ile onaylayın.",
                        "Onaylı teslim talebinizden düşülür; talep tamamen karşılanınca kapanır."
                    ]
                    :
                    [
                        "\"Açık görevler\" ekranından bir teslimat görevini üstlenin.",
                        "Gıdayı bağışçıdan fiziksel olarak aldığınız anda \"Teslim aldım\" kaydını yapın.",
                        "Gıdayı kuruma bıraktığınızda \"Teslim ettim\" kaydını yapın.",
                        "Kurum onayladığında görev tamamlanır."
                    ];

    /// <summary>Özet kartı: simge, büyük sayı, başlık ve kısa açıklama. Tıklanabilir.</summary>
    private sealed class KpiTile : Control
    {
        private readonly string _hint;
        private readonly string _icon;
        private readonly StatusTone? _attentionTone;
        private int? _value;
        private bool _hover;

        public KpiTile(string caption, string hint, string icon, string? target, StatusTone? attentionTone)
        {
            _attentionTone = attentionTone;
            Caption = caption;
            _hint = hint;
            _icon = icon;
            Size = new Size(220, 104);
            Margin = new Padding(0, 0, 14, 14);
            DoubleBuffered = true;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = target is null ? Cursors.Default : Cursors.Hand;
            AccessibleName = caption;
        }

        public string Caption { get; }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int? Value
        {
            get => _value;
            set
            {
                _value = value;
                AccessibleDescription = value?.ToString(System.Globalization.CultureInfo.CurrentCulture);
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var scale = DeviceDpi / 96f;
            var box = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            var warning = _attentionTone is not null && _value > 0;
            var (accent, accentLight) = warning ? Theme.ToneColors(_attentionTone!.Value) : (Theme.Brand, Theme.BrandLight);
            using (var path = Theme.Rounded(box, 8 * scale))
            {
                using var fill = new SolidBrush(warning ? accentLight : Theme.Card);
                g.FillPath(fill, path);
                using var border = new Pen(_hover || warning ? accent : Theme.Border, _hover || warning ? 1.6f : 1f);
                g.DrawPath(border, path);
            }

            var circle = new RectangleF(14 * scale, 14 * scale, 34 * scale, 34 * scale);
            using (var brush = new SolidBrush(warning ? Theme.Card : accentLight))
            {
                g.FillEllipse(brush, circle);
            }

            using (var image = Icons.Render(Icons.Get(_icon, accent), scale * 0.8))
            {
                if (image is not null)
                {
                    g.DrawImage(image, circle.X + (circle.Width - image.Width) / 2f, circle.Y + (circle.Height - image.Height) / 2f);
                }
            }

            var valueText = _value?.ToString("#,##0", System.Globalization.CultureInfo.CurrentCulture) ?? "—";
            TextRenderer.DrawText(
                g, valueText, Theme.Semibold(20f), new Rectangle((int)(58 * scale), (int)(8 * scale), Width - (int)(66 * scale), (int)(40 * scale)),
                warning ? accent : Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(
                g, Caption, Theme.Semibold(9.5f), new Rectangle((int)(14 * scale), (int)(54 * scale), Width - (int)(24 * scale), (int)(22 * scale)),
                Theme.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(
                g, _hint, Theme.Regular(8.5f), new Rectangle((int)(14 * scale), (int)(76 * scale), Width - (int)(24 * scale), (int)(22 * scale)),
                Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Başlıklı beyaz kart; satırlar rozet (durum veya sıra numarası) ve metin olarak çizilir.</summary>
    private sealed class InfoCard : Control
    {
        private readonly string _title;
        private readonly string _emptyText;
        private IReadOnlyList<(string Badge, string Text)> _lines = [];
        private bool _numbered;

        public InfoCard(string title, string emptyText)
        {
            _title = title;
            _emptyText = emptyText;
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public IReadOnlyList<(string Badge, string Text)> Lines => _lines;

        public void SetLines(IReadOnlyList<(string Badge, string Text)> lines, bool numbered)
        {
            _lines = lines;
            _numbered = numbered;
            Invalidate();
        }

        /// <summary>Başlık ve bütün satırlar için geçerli genişlikte gereken yükseklik.</summary>
        public int NeededHeight()
        {
            var scale = DeviceDpi / 96f;
            return (int)(48 * scale) + (_lines.Count == 0 ? (int)(30 * scale) : LineHeights().Sum()) + (int)(12 * scale);
        }

        private int BadgeWidth()
        {
            var scale = DeviceDpi / 96f;
            return _numbered
                ? (int)(24 * scale)
                : _lines.Max(line => TextRenderer.MeasureText(line.Badge, Theme.Semibold(8.5f)).Width) + (int)(16 * scale);
        }

        /// <summary>Uzun adım metinleri kesilmez; satır, metnin kart genişliğinde kapladığı yüksekliğe uyar.</summary>
        private List<int> LineHeights()
        {
            var scale = DeviceDpi / 96f;
            var font = Theme.Regular(9.5f);
            var textWidth = Math.Max(40, Width - BadgeWidth() - (int)(44 * scale));
            var minimum = (int)(Math.Max(30, TextRenderer.MeasureText("Ag", font).Height / scale + 12) * scale);
            return _lines.Select(line => Math.Max(
                minimum,
                TextRenderer.MeasureText(line.Text, font, new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height
                    + (int)(10 * scale))).ToList();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var scale = DeviceDpi / 96f;
            var box = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Theme.Rounded(box, 8 * scale))
            {
                using var fill = new SolidBrush(Theme.Card);
                g.FillPath(fill, path);
                using var border = new Pen(Theme.Border);
                g.DrawPath(border, path);
            }

            var left = (int)(16 * scale);
            TextRenderer.DrawText(g, _title, Theme.Semibold(10.5f), new Point(left, (int)(14 * scale)), Theme.Text, TextFormatFlags.NoPrefix);
            var y = (int)(48 * scale);
            if (_lines.Count == 0)
            {
                TextRenderer.DrawText(g, _emptyText, Theme.Regular(9.5f), new Point(left, y), Theme.TextMuted, TextFormatFlags.NoPrefix);
                return;
            }

            var badgeFont = Theme.Semibold(8.5f);
            var textFont = Theme.Regular(9.5f);
            var badgeWidth = BadgeWidth();
            foreach (var ((badge, text), lineHeight) in _lines.Zip(LineHeights()))
            {
                var (fore, back) = _numbered ? (Color.White, Theme.Brand) : Theme.ToneColors(StatusTones.OfDisplayName(badge));
                var badgeHeight = (int)(22 * scale);
                var badgeRect = new RectangleF(left, y + (lineHeight - badgeHeight) / 2f, badgeWidth, badgeHeight);
                using (var path = Theme.Rounded(badgeRect, badgeHeight / 2f))
                using (var brush = new SolidBrush(back))
                {
                    g.FillPath(brush, path);
                }

                TextRenderer.DrawText(
                    g, badge, badgeFont, Rectangle.Round(badgeRect), fore,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                var textLeft = left + badgeWidth + (int)(12 * scale);
                TextRenderer.DrawText(
                    g, text, textFont, new Rectangle(textLeft, y, Width - textLeft - left, lineHeight), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                y += lineHeight;
            }
        }
    }

    /// <summary>Dikkat listesinin bir maddesi: sayı, açıklama, ton ve açılacak ekran ile süzgeç.</summary>
    internal sealed record AttentionItem(int Count, string Text, StatusTone Tone, string Target, string? Filter);

    /// <summary>
    /// Başlıklı beyaz kart; her madde tıklanabilir ve klavyeyle (Sekme, Enter) seçilebilir bir satırdır. Satır, ton rengindeki işaretin yanında
    /// sayıyı ve açıklamayı yazar; anlam yalnızca renkle verilmez.
    /// </summary>
    private sealed class AttentionCard : Panel
    {
        private readonly string _title;
        private readonly string _emptyText;
        private readonly Func<AttentionItem, Task> _open;
        private readonly LabelControl _header;
        private IReadOnlyList<AttentionItem> _items = [];

        public AttentionCard(string title, string emptyText, Func<AttentionItem, Task> open)
        {
            _emptyText = emptyText;
            _open = open;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Card;
            Padding = new Padding(18, 12, 14, 12);
            _title = title;
            _header = new LabelControl { Text = title, Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(0, 0, 0, 6) };
            _header.Appearance.Font = Theme.Semibold(12f);
            SetItems([]);
        }

        public IReadOnlyList<AttentionItem> Items => _items;

        public void SetItems(IReadOnlyList<AttentionItem> items)
        {
            _items = items;
            BackColor = items.Count > 0 ? Theme.WarningLight : Theme.Card;
            _header.Text = items.Count > 0 ? $"{_title} · {items.Count} konu" : _title;
            _header.Appearance.ForeColor = items.Count > 0 ? Theme.Warning : Theme.Text;
            SuspendLayout();
            foreach (var old in Controls.Cast<Control>().Where(control => control != _header).ToList())
            {
                Controls.Remove(old);
                old.Dispose();
            }

            var scale = DeviceDpi / 96f;
            var rows = new List<Control>();
            if (items.Count == 0)
            {
                var empty = new LabelControl { Text = _emptyText, Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(0, 4, 0, 4) };
                empty.Appearance.ForeColor = Theme.TextMuted;
                rows.Add(empty);
            }
            else
            {
                rows.AddRange(items.Select(item => new AttentionRow(item, _open) { Dock = DockStyle.Top, Height = (int)(38 * scale) }));
            }

            for (var index = rows.Count - 1; index >= 0; index--)
            {
                Controls.Add(rows[index]);
            }

            Controls.Add(_header);
            ResumeLayout(true);
            Height = Padding.Vertical + _header.Height + rows.Sum(row => row.Height) + (int)(4 * scale);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var border = new Pen(_items.Count > 0 ? Theme.Warning : Theme.Border);
            e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>Dikkat listesinin tıklanabilir satırı.</summary>
    private sealed class AttentionRow : Control
    {
        private readonly AttentionItem _item;
        private readonly Func<AttentionItem, Task> _open;
        private bool _hover;

        public AttentionRow(AttentionItem item, Func<AttentionItem, Task> open)
        {
            _item = item;
            _open = open;
            DoubleBuffered = true;
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Theme.WarningLight;
            AccessibleRole = AccessibleRole.Link;
            AccessibleName = $"{item.Count} {item.Text}";
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override async void OnClick(EventArgs e)
        {
            base.OnClick(e);
            await _open(_item);
        }

        protected override bool IsInputKey(Keys keyData) => keyData == Keys.Enter || base.IsInputKey(keyData);

        protected override async void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                e.Handled = true;
                await _open(_item);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var scale = DeviceDpi / 96f;
            var (fore, back) = Theme.ToneColors(_item.Tone);
            using (var fill = new SolidBrush(_hover || Focused ? Theme.BrandLight : Theme.Card))
            using (var path = Theme.Rounded(new RectangleF(0.5f, 1.5f, Width - 1.5f, Height - 4f), 6 * scale))
            {
                g.FillPath(fill, path);
                if (Focused)
                {
                    using var focus = new Pen(Theme.Brand, 1.5f * scale);
                    g.DrawPath(focus, path);
                }
            }

            var countText = _item.Count.ToString("#,##0", System.Globalization.CultureInfo.CurrentCulture);
            var countFont = Theme.Semibold(11f);
            var badgeWidth = Math.Max(36 * scale, TextRenderer.MeasureText(countText, countFont).Width + 14 * scale);
            var badge = new RectangleF(8 * scale, (Height - 26 * scale) / 2f, badgeWidth, 26 * scale);
            using (var path = Theme.Rounded(badge, 13 * scale))
            using (var brush = new SolidBrush(back))
            {
                g.FillPath(brush, path);
            }

            TextRenderer.DrawText(g, countText, countFont, Rectangle.Round(badge), fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            var target = _item.Filter is null ? _item.Target : $"{_item.Target} › {_item.Filter}";
            var targetWidth = TextRenderer.MeasureText(target, Theme.Regular(8.5f)).Width + (int)(12 * scale);
            var textLeft = (int)(badge.Right + 12 * scale);
            TextRenderer.DrawText(g, _item.Text, Theme.Semibold(9.5f), new Rectangle(textLeft, 0, Width - textLeft - targetWidth, Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, target, Theme.Regular(8.5f), new Rectangle(Width - targetWidth, 0, targetWidth - (int)(6 * scale), Height),
                _hover || Focused ? Theme.BrandDark : Theme.TextMuted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
