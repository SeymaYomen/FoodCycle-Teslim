using System.Drawing.Drawing2D;
using DevExpress.XtraEditors;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>
/// Liste ekranlarında seçili kaydın ayrıntısı: başlık, durum rozeti, alanlar, varsa süreç çizelgesi ve sıradaki işlem. Kayıt seçili değilse
/// açıklayıcı bir boş durum metni gösterir. İçerik yalnızca <see cref="RecordDetail"/>'den okunur; panel hesap yapmaz.
/// </summary>
internal sealed class DetailPanel : Panel
{
    private readonly string _emptyText;
    private readonly XtraScrollableControl _scroll;

    public DetailPanel(string emptyText)
    {
        _emptyText = emptyText;
        BackColor = Theme.Card;
        _scroll = new XtraScrollableControl { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 14, 12) };
        _scroll.Appearance.BackColor = Theme.Card;
        _scroll.Appearance.Options.UseBackColor = true;
        Controls.Add(_scroll);
        Controls.Add(new Panel { Dock = DockStyle.Left, Width = 1, BackColor = Theme.Border });
        Display(null);
    }

    /// <summary>Gösterilen içerik; kayıt seçili değilse <c>null</c> (testler için).</summary>
    internal RecordDetail? Detail { get; private set; }

    internal string EmptyText => _emptyText;

    internal void Display(RecordDetail? detail)
    {
        Detail = detail;
        _scroll.SuspendLayout();
        foreach (var old in _scroll.Controls.Cast<Control>().ToList())
        {
            _scroll.Controls.Remove(old);
            old.Dispose();
        }

        var parts = new List<Control>();
        if (detail is null)
        {
            parts.Add(Paragraph(_emptyText, Theme.TextMuted, 9.5f, new Padding(0, 8, 0, 0)));
        }
        else
        {
            var title = Paragraph(detail.Title, Theme.Text, 0, new Padding(0, 0, 0, 6));
            title.Appearance.Font = Theme.Semibold(11.5f);
            parts.Add(title);
            parts.Add(new Badge(detail.StatusText, detail.Tone) { Dock = DockStyle.Top, Height = 30 });

            // Önce kullanıcının bilmesi gereken: sıradaki işlem ve süreç; ardından kayıt bilgileri ve genel açıklama.
            if (!string.IsNullOrWhiteSpace(detail.NextStep))
            {
                parts.Add(new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Color.Transparent });
                var header = Paragraph("Sıradaki işlem", Theme.BrandDark, 0, new Padding(10, 8, 10, 2));
                header.Appearance.Font = Theme.Semibold(9f);
                header.Appearance.BackColor = Theme.BrandLight;
                header.Appearance.Options.UseBackColor = true;
                parts.Add(header);
                var body = Paragraph(detail.NextStep, Theme.Text, 9f, new Padding(10, 0, 10, 10));
                body.Appearance.BackColor = Theme.BrandLight;
                body.Appearance.Options.UseBackColor = true;
                parts.Add(body);
            }

            if (detail.Timeline is { Count: > 0 } steps)
            {
                parts.Add(SectionHeader("Süreç"));
                parts.Add(new TimelineView(steps) { Dock = DockStyle.Top });
            }

            if (detail.Fields.Count > 0)
            {
                parts.Add(SectionHeader("Kayıt bilgileri"));
            }

            foreach (var field in detail.Fields)
            {
                parts.Add(Paragraph(field.Label, Theme.TextMuted, 8.25f, new Padding(0, 6, 0, 0)));
                parts.Add(Paragraph(field.Value, Theme.Text, 9.5f, new Padding(0, 1, 0, 0)));
            }

            if (!string.IsNullOrWhiteSpace(detail.Explanation))
            {
                parts.Add(SectionHeader("Açıklama"));
                parts.Add(Paragraph(detail.Explanation, Theme.Text, 9f, Padding.Empty));
            }
        }

        // Dock = Top denetimler ters sırayla eklenir; ilk parça en üstte görünür.
        for (var index = parts.Count - 1; index >= 0; index--)
        {
            _scroll.Controls.Add(parts[index]);
        }

        _scroll.ResumeLayout();
        if (DeviceDpi != 96)
        {
            foreach (var part in parts.OfType<TimelineView>())
            {
                part.UpdateHeight();
            }
        }
    }

    private static LabelControl Paragraph(string text, Color color, float size, Padding padding)
    {
        var label = new LabelControl
        {
            Text = text,
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Padding = padding
        };
        label.Appearance.ForeColor = color;
        if (size > 0)
        {
            label.Appearance.Font = Theme.Regular(size);
        }

        label.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        return label;
    }

    private static LabelControl SectionHeader(string text)
    {
        var label = Paragraph(text, Theme.Text, 0, new Padding(0, 16, 0, 6));
        label.Appearance.Font = Theme.Semibold(10f);
        return label;
    }

    /// <summary>Durum rozeti: renkli zemin üzerinde durum metni.</summary>
    private sealed class Badge : Control
    {
        private readonly StatusTone _tone;

        public Badge(string text, StatusTone tone)
        {
            Text = text;
            _tone = tone;
            DoubleBuffered = true;
            BackColor = Theme.Card;
            Margin = Padding.Empty;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var (fore, back) = Theme.ToneColors(_tone);
            var font = Theme.Semibold(9f);
            var size = TextRenderer.MeasureText(Text, font);
            var height = Math.Min(Height - 4, size.Height + 8);
            var bounds = new RectangleF(0, (Height - height) / 2f, Math.Min(Width - 1, size.Width + 20), height);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Rounded(bounds, height / 2f))
            using (var brush = new SolidBrush(back))
            {
                e.Graphics.FillPath(brush, path);
            }

            TextRenderer.DrawText(e.Graphics, Text, font, Rectangle.Round(bounds), fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>
/// Dikey süreç çizelgesi. Gerçekleşen adım dolu daire ve onay işareti, sıradaki adım halka, kapanış adımı çarpı işaretiyle çizilir; her adımın
/// altında kayıtlı zamanı veya durumu yazar. Renk tek başına bilgi taşımaz. Uzun notlar kesilmez: satır yüksekliği metnin panel genişliğinde
/// kapladığı yüksekliğe uyar; bulunulan adım açık zeminle öne çıkar.
/// </summary>
internal sealed class TimelineView : Control
{
    private const int MinRowHeight = 42;
    private const int LabelHeight = 18;
    private const TextFormatFlags WrapFlags = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
    private bool _measuring;

    public TimelineView(IReadOnlyList<TimelineStep> steps)
    {
        Steps = steps;
        DoubleBuffered = true;
        BackColor = Theme.Card;
        UpdateHeight();
    }

    internal IReadOnlyList<TimelineStep> Steps { get; }

    private float DpiFactor => DeviceDpi / 96f;

    private int TextLeft => (int)(30 * DpiFactor);

    /// <summary>Adımların, not metinleri kesilmeden kapladığı yükseklikler (geçerli genişlikte).</summary>
    internal IReadOnlyList<int> RowHeights() => Steps.Select(step =>
    {
        var detail = Describe(step);
        var height = detail is null
            ? 0
            : TextRenderer.MeasureText(detail, Theme.Regular(8.5f), new Size(Math.Max(40, Width - TextLeft), int.MaxValue), WrapFlags).Height;
        return Math.Max((int)(MinRowHeight * DpiFactor), (int)(LabelHeight * DpiFactor) + height + (int)(8 * DpiFactor));
    }).ToList();

    internal void UpdateHeight()
    {
        if (_measuring)
        {
            return;
        }

        _measuring = true;
        try
        {
            Height = RowHeights().Sum() + 4;
        }
        finally
        {
            _measuring = false;
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateHeight();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var scale = DpiFactor;
        var radius = 8 * scale;
        var cx = 10 * scale;
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var heights = RowHeights();
        var top = 0;
        for (var index = 0; index < Steps.Count; index++)
        {
            var step = Steps[index];
            var row = heights[index];
            var cy = top + radius + 2 * scale;
            if (step.State == TimelineState.Current)
            {
                using var highlight = new SolidBrush(Theme.BrandLight);
                using var path = Theme.Rounded(new RectangleF(TextLeft - 6 * scale, top - 1 * scale, Width - TextLeft + 5 * scale, row - 5 * scale), 5 * scale);
                graphics.FillPath(highlight, path);
            }

            if (index < Steps.Count - 1)
            {
                var nextDone = Steps[index + 1].State is TimelineState.Done or TimelineState.Ended;
                using var line = new Pen(step.State == TimelineState.Done && nextDone ? Theme.Brand : Theme.Border, 2 * scale);
                graphics.DrawLine(line, cx, cy + radius, cx, cy + row - radius);
            }

            DrawMarker(graphics, step, cx, cy, radius, scale);
            var labelColor = step.State is TimelineState.Pending or TimelineState.NotReached ? Theme.TextMuted : Theme.Text;
            var labelFont = step.State is TimelineState.Done or TimelineState.Current or TimelineState.Ended ? Theme.Semibold(9.25f) : Theme.Regular(9.25f);
            TextRenderer.DrawText(graphics, step.Label, labelFont, new Rectangle(TextLeft, top + (int)(1 * scale), Width - TextLeft, (int)(LabelHeight * scale)),
                labelColor, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Describe(step) is { } detail)
            {
                var color = step.State switch
                {
                    TimelineState.Current => Theme.BrandDark,
                    TimelineState.Ended when step.Failed => Theme.Danger,
                    _ => Theme.TextMuted
                };
                var detailTop = top + (int)((LabelHeight + 1) * scale);
                TextRenderer.DrawText(graphics, detail, Theme.Regular(8.5f), new Rectangle(TextLeft, detailTop, Width - TextLeft, row - (detailTop - top)), color,
                    WrapFlags);
            }

            top += row;
        }
    }

    /// <summary>Adımın altındaki ikinci satır: kayıtlı zaman ve/veya not. Zaman kaydı yoksa zaman yazılmaz.</summary>
    internal static string? Describe(TimelineStep step)
    {
        var time = step.Time?.ToString(TimeDisplay.DateTimeFormat);
        return (time, step.Note) switch
        {
            (null, null) => null,
            (null, var note) => note,
            (var at, null) => at,
            (var at, var note) => $"{at} · {note}"
        };
    }

    private static void DrawMarker(Graphics graphics, TimelineStep step, float cx, float cy, float radius, float scale)
    {
        var state = step.State;
        var bounds = new RectangleF(cx - radius, cy - radius, radius * 2, radius * 2);
        switch (state)
        {
            case TimelineState.Done:
                using (var fill = new SolidBrush(Theme.Brand))
                {
                    graphics.FillEllipse(fill, bounds);
                }

                using (var tick = new Pen(Color.White, 1.8f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    graphics.DrawLines(tick, [new PointF(cx - radius * 0.45f, cy), new PointF(cx - radius * 0.1f, cy + radius * 0.35f),
                        new PointF(cx + radius * 0.5f, cy - radius * 0.35f)]);
                }

                break;
            case TimelineState.Current:
                using (var fill = new SolidBrush(Theme.Card))
                {
                    graphics.FillEllipse(fill, bounds);
                }

                using (var ring = new Pen(Theme.Brand, 2.4f * scale))
                {
                    graphics.DrawEllipse(ring, bounds);
                }

                using (var dot = new SolidBrush(Theme.Brand))
                {
                    graphics.FillEllipse(dot, cx - radius * 0.35f, cy - radius * 0.35f, radius * 0.7f, radius * 0.7f);
                }

                break;
            case TimelineState.Ended:
                using (var fill = new SolidBrush(step.Failed ? Theme.Danger : Theme.Neutral))
                {
                    graphics.FillEllipse(fill, bounds);
                }

                using (var cross = new Pen(Color.White, 1.8f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    var d = radius * 0.38f;
                    graphics.DrawLine(cross, cx - d, cy - d, cx + d, cy + d);
                    graphics.DrawLine(cross, cx - d, cy + d, cx + d, cy - d);
                }

                break;
            default:
                using (var fill = new SolidBrush(Theme.Card))
                {
                    graphics.FillEllipse(fill, bounds);
                }

                using (var ring = new Pen(Theme.Border, 2 * scale) { DashStyle = state == TimelineState.NotReached ? DashStyle.Dot : DashStyle.Solid })
                {
                    graphics.DrawEllipse(ring, bounds);
                }

                break;
        }
    }
}
