using System.Drawing.Drawing2D;

namespace FoodCycle.UI.Common;

/// <summary>Grafikteki bir çubuk: etiket, sayı ve ton. Değerler Business raporundan gelir; burada hesaplanmaz.</summary>
internal sealed record ChartBar(string Label, int Value, StatusTone Tone);

/// <summary>
/// Başlıklı, yatay çubuk grafik kartı. Yalnızca kayıt sayısı gösterir ve değerin yanına "kayıt" yazar; miktar birimleri karışmasın diye birim taşıyan değerler bu grafiğe
/// konmaz. Her çubuğun yanında sayı yazılıdır, böylece anlam yalnızca renge veya uzunluğa bağlı kalmaz. DevExpress grafik paketi
/// (<c>DevExpress.Win.Charts</c>) projede bulunmadığından ve paket eklemek izne bağlı olduğundan çizim tema renkleriyle yapılır.
/// </summary>
internal sealed class BarChart : Control
{
    private const int RowHeight = 34;
    private const int HeaderHeight = 44;
    private IReadOnlyList<ChartBar> _bars = [];

    /// <summary>Çubuğun yanındaki metin; kayıt sayısı gıda miktarıyla (ör. "Adet") karışmasın diye birimi yazılır.</summary>
    internal static string ValueText(int value) => value.ToString("#,##0", System.Globalization.CultureInfo.CurrentCulture) + " kayıt";

    public BarChart(string title, string emptyText)
    {
        Title = title;
        EmptyText = emptyText;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.Card;
        AccessibleRole = AccessibleRole.Chart;
        AccessibleName = title;
    }

    public string Title { get; }

    public string EmptyText { get; }

    public IReadOnlyList<ChartBar> Bars => _bars;

    public void SetBars(IReadOnlyList<ChartBar> bars)
    {
        _bars = bars;
        AccessibleDescription = string.Join(", ", bars.Select(bar => $"{bar.Label}: {ValueText(bar.Value)}"));
        Height = PreferredHeight;
        Invalidate();
    }

    /// <summary>Çubuk sayısına göre gereken yükseklik (DPI ölçeğiyle).</summary>
    public int PreferredHeight => (int)((HeaderHeight + Math.Max(1, _bars.Count) * RowHeight + 16) * DeviceDpi / 96f);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var scale = DeviceDpi / 96f;
        using (var border = new Pen(Theme.Border))
        {
            g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }

        var left = (int)(16 * scale);
        TextRenderer.DrawText(g, Title, Theme.Semibold(10.5f), new Point(left, (int)(14 * scale)), Theme.Text, TextFormatFlags.NoPrefix);
        var top = (int)(HeaderHeight * scale);
        if (_bars.Count == 0 || _bars.All(bar => bar.Value == 0))
        {
            TextRenderer.DrawText(g, EmptyText, Theme.Regular(9.5f), new Point(left, top), Theme.TextMuted, TextFormatFlags.NoPrefix);
            return;
        }

        var labelFont = Theme.Regular(9.5f);
        var valueFont = Theme.Semibold(9.5f);
        var labelWidth = _bars.Max(bar => TextRenderer.MeasureText(bar.Label, labelFont).Width) + (int)(12 * scale);
        var valueWidth = _bars.Max(bar => TextRenderer.MeasureText(ValueText(bar.Value), valueFont).Width)
            + (int)(10 * scale);
        var trackLeft = left + labelWidth;
        var trackWidth = Math.Max(20, Width - trackLeft - valueWidth - left);
        var max = Math.Max(1, _bars.Max(bar => bar.Value));
        var rowHeight = (int)(RowHeight * scale);
        var barHeight = 16 * scale;
        foreach (var bar in _bars)
        {
            TextRenderer.DrawText(g, bar.Label, labelFont, new Rectangle(left, top, labelWidth, rowHeight), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            var y = top + (rowHeight - barHeight) / 2f;
            using (var track = new SolidBrush(Theme.Surface))
            using (var path = Theme.Rounded(new RectangleF(trackLeft, y, trackWidth, barHeight), barHeight / 2f))
            {
                g.FillPath(track, path);
            }

            if (bar.Value > 0)
            {
                var (fore, _) = Theme.ToneColors(bar.Tone);
                var width = Math.Max(barHeight, trackWidth * bar.Value / (float)max);
                using var fill = new SolidBrush(fore);
                using var path = Theme.Rounded(new RectangleF(trackLeft, y, width, barHeight), barHeight / 2f);
                g.FillPath(fill, path);
            }

            TextRenderer.DrawText(g, ValueText(bar.Value), valueFont,
                new Rectangle(trackLeft + trackWidth + (int)(8 * scale), top, valueWidth, rowHeight), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            top += rowHeight;
        }
    }
}
