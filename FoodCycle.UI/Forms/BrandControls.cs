using System.Drawing.Drawing2D;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>
/// Pencerelerin üstündeki yeşil başlık bandı: marka simgesi, başlık ve kısa açıklama. Ana pencerede sağ tarafta oturum bilgisi de çizilir.
/// Yalnızca görünümdür; metinleri çağıran verir.
/// </summary>
internal sealed class BrandBanner : Panel
{
    private string _title;
    private string? _subtitle;
    private string? _rightTitle;
    private string? _rightSubtitle;

    public BrandBanner(string title, string? subtitle, int height = 72)
    {
        _title = title;
        _subtitle = subtitle;
        Dock = DockStyle.Top;
        Height = height;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.BrandDark;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? Subtitle
    {
        get => _subtitle;
        set
        {
            _subtitle = value;
            Invalidate();
        }
    }

    /// <summary>Sağ tarafta gösterilen birinci satır (ör. oturum açan kişi).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? RightTitle
    {
        get => _rightTitle;
        set
        {
            _rightTitle = value;
            Invalidate();
        }
    }

    /// <summary>Sağ taraftaki ikinci satır (ör. rol ve veri tabanı türü).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? RightSubtitle
    {
        get => _rightSubtitle;
        set
        {
            _rightSubtitle = value;
            Invalidate();
        }
    }

    /// <summary>Sağdaki metnin, sağ kenara yerleştirilen denetimlerden (ör. çıkış düğmesi) ne kadar solda biteceği.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int RightReserve { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var bounds = ClientRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        using (var brush = new LinearGradientBrush(bounds, Theme.Brand, Theme.BrandDark, LinearGradientMode.Horizontal))
        {
            g.FillRectangle(brush, bounds);
        }

        var scale = DeviceDpi / 96f;
        var logoSize = bounds.Height * 0.56f;
        var left = 18 * scale;
        var logo = new RectangleF(left, (bounds.Height - logoSize) / 2, logoSize, logoSize);
        Theme.DrawLogo(g, logo, Color.White, Theme.Brand);

        var textLeft = (int)(logo.Right + 14 * scale);
        var titleFont = Theme.Semibold(bounds.Height >= 70 * scale ? 15f : 13f);
        var subtitleFont = Theme.Regular(9f);
        var titleSize = TextRenderer.MeasureText(g, _title, titleFont);
        var subtitleHeight = string.IsNullOrEmpty(_subtitle) ? 0 : TextRenderer.MeasureText(g, "Ag", subtitleFont).Height;
        var top = (bounds.Height - titleSize.Height - subtitleHeight) / 2;
        var rightEdge = bounds.Width - RightReserve - (int)(16 * scale);
        var rightWidth = 0;
        if (!string.IsNullOrEmpty(_rightTitle))
        {
            rightWidth = Math.Max(
                TextRenderer.MeasureText(g, _rightTitle, Theme.Semibold(10f)).Width,
                TextRenderer.MeasureText(g, _rightSubtitle ?? "", subtitleFont).Width);
            rightWidth = Math.Min(rightWidth, bounds.Width / 3);
        }

        var textWidth = Math.Max(10, rightEdge - rightWidth - (int)(20 * scale) - textLeft);
        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, _title, titleFont, new Rectangle(textLeft, top, textWidth, titleSize.Height), Color.White, flags);
        if (!string.IsNullOrEmpty(_subtitle))
        {
            TextRenderer.DrawText(
                g, _subtitle, subtitleFont, new Rectangle(textLeft, top + titleSize.Height, textWidth, subtitleHeight), Theme.OnBrandMuted, flags);
        }

        if (rightWidth > 0)
        {
            var rightFlags = TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            var nameHeight = TextRenderer.MeasureText(g, "Ag", Theme.Semibold(10f)).Height;
            var rightTop = (bounds.Height - nameHeight - subtitleHeight) / 2;
            TextRenderer.DrawText(
                g, _rightTitle, Theme.Semibold(10f), new Rectangle(rightEdge - rightWidth, rightTop, rightWidth, nameHeight), Color.White, rightFlags);
            TextRenderer.DrawText(
                g,
                _rightSubtitle,
                subtitleFont,
                new Rectangle(rightEdge - rightWidth, rightTop + nameHeight, rightWidth, subtitleHeight),
                Theme.OnBrandMuted,
                rightFlags);
        }
    }
}

/// <summary>Bilgi kutusunun türü (renk ve simge).</summary>
internal enum CalloutKind
{
    Info,
    Warning
}

/// <summary>
/// Açıklama ve uyarı kutusu: açık zemin, solda renkli şerit ve simge, satır kaydırmalı metin. Yüksekliği metne göre kendiliğinden ayarlanır.
/// </summary>
internal sealed class Callout : Panel
{
    private readonly CalloutKind _kind;
    private bool _measuring;

    public Callout(string text, CalloutKind kind = CalloutKind.Info)
    {
        _kind = kind;
        base.Text = text;
        Dock = DockStyle.Top;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.Transparent;
        Height = 48;
    }

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text
    {
        get => base.Text;
        set
        {
            base.Text = value;
            UpdateHeight();
            Invalidate();
        }
    }

    /// <summary>Metnin geçerli genişlikte sığması için gereken yükseklik.</summary>
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int NeededHeight { get; private set; }

    /// <summary>Gereken yükseklik yeniden hesaplandığında (ör. yerleşim kabının satır yüksekliğini güncellemesi için).</summary>
    public event EventHandler? NeededHeightChanged;

    private float DpiFactor => DeviceDpi / 96f;

    private Font TextFont => Theme.Regular(9f);

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateHeight();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var (fore, back) = Colors();
        var box = Box();
        using (var path = Theme.Rounded(box, 6 * DpiFactor))
        using (var brush = new SolidBrush(back))
        {
            g.FillPath(brush, path);
        }

        using (var bar = new SolidBrush(fore))
        {
            g.FillRectangle(bar, box.X, box.Y + 4 * DpiFactor, 3 * DpiFactor, box.Height - 8 * DpiFactor);
        }

        var iconSize = (int)(18 * DpiFactor);
        var icon = Icons.Get(_kind == CalloutKind.Warning ? Icons.Warning : Icons.Leaf, fore);
        using (var image = Icons.Render(icon, DpiFactor * 0.75))
        {
            if (image is not null)
            {
                g.DrawImage(image, new Rectangle((int)(box.X + 12 * DpiFactor), (int)(box.Y + 9 * DpiFactor), iconSize, iconSize));
            }
        }

        TextRenderer.DrawText(g, Text, TextFont, TextBounds(), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left);
    }

    private (Color Fore, Color Back) Colors() => _kind == CalloutKind.Warning
        ? (Theme.Warning, Theme.WarningLight)
        : (Theme.Brand, Theme.BrandLight);

    private RectangleF Box() => new(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1 - 8 * DpiFactor));

    private Rectangle TextBounds()
    {
        var left = (int)(40 * DpiFactor);
        return new Rectangle(left, (int)(9 * DpiFactor), Math.Max(10, Width - left - (int)(12 * DpiFactor)), Math.Max(1, Height - (int)(26 * DpiFactor)));
    }

    private void UpdateHeight()
    {
        if (_measuring || Width <= 0)
        {
            return;
        }

        _measuring = true;
        try
        {
            var textWidth = Math.Max(10, Width - (int)(52 * DpiFactor));
            var size = TextRenderer.MeasureText(
                Text, TextFont, new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left);
            var height = Math.Max((int)(36 * DpiFactor), size.Height + (int)(18 * DpiFactor)) + (int)(8 * DpiFactor);
            NeededHeight = height;
            if (Height != height)
            {
                Height = height;
            }

            NeededHeightChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _measuring = false;
        }
    }
}
