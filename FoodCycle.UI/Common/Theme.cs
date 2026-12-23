using System.Drawing.Drawing2D;
using DevExpress.XtraEditors;

namespace FoodCycle.UI.Common;

/// <summary>
/// FoodCycle görsel kimliği: yeşil tonlu kurumsal renk paleti, yazı tipleri ve ortak çizim yardımcıları. Yalnızca görünümü belirler; iş kuralı
/// veya veri içermez. DevExpress WXI temasının vurgu rengi marka yeşiline ayarlanır; seçim, odak ve birincil düğmeler bu rengi kullanır.
/// </summary>
internal static class Theme
{
    /// <summary>Marka yeşili (birincil düğme, seçili menü, başlık bandı).</summary>
    public static readonly Color Brand = Color.FromArgb(46, 125, 50);

    /// <summary>Başlık bandının koyu tonu.</summary>
    public static readonly Color BrandDark = Color.FromArgb(27, 94, 32);

    /// <summary>Bilgi kutusu ve kart arka planı için açık yeşil.</summary>
    public static readonly Color BrandLight = Color.FromArgb(234, 244, 233);

    /// <summary>Başlık bandındaki ikincil metin.</summary>
    public static readonly Color OnBrandMuted = Color.FromArgb(205, 231, 207);

    public static readonly Color Surface = Color.FromArgb(248, 250, 247);

    public static readonly Color Card = Color.White;

    public static readonly Color Border = Color.FromArgb(218, 226, 216);

    public static readonly Color Text = Color.FromArgb(31, 41, 34);

    public static readonly Color TextMuted = Color.FromArgb(95, 107, 98);

    public static readonly Color Warning = Color.FromArgb(178, 106, 0);

    public static readonly Color WarningLight = Color.FromArgb(255, 244, 214);

    public static readonly Color Danger = Color.FromArgb(185, 28, 28);

    public static readonly Color DangerLight = Color.FromArgb(253, 232, 232);

    public static readonly Color Info = Color.FromArgb(25, 103, 170);

    public static readonly Color InfoLight = Color.FromArgb(227, 239, 250);

    public static readonly Color Neutral = Color.FromArgb(97, 104, 112);

    public static readonly Color NeutralLight = Color.FromArgb(236, 238, 240);

    public static readonly Color Purple = Color.FromArgb(106, 63, 160);

    public static readonly Color PurpleLight = Color.FromArgb(240, 233, 250);

    public static readonly Color Teal = Color.FromArgb(0, 121, 107);

    public static readonly Color TealLight = Color.FromArgb(224, 242, 239);

    public const string FontFamily = "Segoe UI";

    public const string SemiboldFamily = "Segoe UI Semibold";

    private static readonly Dictionary<(string, float, FontStyle), Font> Fonts = [];

    /// <summary>Tema ayarları; pencere oluşturulmadan önce bir kez çağrılır.</summary>
    public static void Apply()
    {
        WindowsFormsSettings.SetAccentColor(Brand);
        WindowsFormsSettings.SetAccentColor2(BrandDark);
    }

    public static Font Regular(float size) => Get(FontFamily, size, FontStyle.Regular);

    public static Font Semibold(float size) => Get(SemiboldFamily, size, FontStyle.Regular);

    /// <summary>Birincil işlem düğmesi: marka yeşili zemin, beyaz yazı.</summary>
    public static void Primary(SimpleButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.Appearance.BackColor = Brand;
        button.Appearance.ForeColor = Color.White;
        button.Appearance.Font = Semibold(9.75f);
        button.Appearance.Options.UseBackColor = true;
        button.Appearance.Options.UseForeColor = true;
        button.Appearance.Options.UseFont = true;
        button.AppearanceHovered.BackColor = BrandDark;
        button.AppearanceHovered.ForeColor = Color.White;
        button.AppearanceHovered.Options.UseBackColor = true;
        button.AppearanceHovered.Options.UseForeColor = true;
        button.AppearancePressed.BackColor = BrandDark;
        button.AppearancePressed.ForeColor = Color.White;
        button.AppearancePressed.Options.UseBackColor = true;
        button.AppearancePressed.Options.UseForeColor = true;
    }

    /// <summary>Koyu zemin üzerinde (başlık bandı) kullanılan saydam çerçeveli düğme.</summary>
    public static void OnBrand(SimpleButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.Appearance.BackColor = BrandDark;
        button.Appearance.ForeColor = Color.White;
        button.Appearance.BorderColor = OnBrandMuted;
        button.Appearance.Options.UseBackColor = true;
        button.Appearance.Options.UseForeColor = true;
        button.Appearance.Options.UseBorderColor = true;
        button.AppearanceHovered.BackColor = Color.FromArgb(20, 72, 25);
        button.AppearanceHovered.ForeColor = Color.White;
        button.AppearanceHovered.Options.UseBackColor = true;
        button.AppearanceHovered.Options.UseForeColor = true;
    }

    /// <summary>Rozet tonunun renkleri (metin, zemin). Ton durum değerinden türetilir (<see cref="StatusTones"/>); burada yalnızca renk seçilir.</summary>
    public static (Color Fore, Color Back) ToneColors(StatusTone tone) => tone switch
    {
        StatusTone.Pending => (Warning, WarningLight),
        StatusTone.Info => (Info, InfoLight),
        StatusTone.Assigned => (Purple, PurpleLight),
        StatusTone.Progress => (Teal, TealLight),
        StatusTone.Success => (BrandDark, BrandLight),
        StatusTone.Danger => (Danger, DangerLight),
        _ => (Neutral, NeutralLight)
    };

    /// <summary>Köşeleri yuvarlatılmış dikdörtgen yolu.</summary>
    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Max(1f, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Marka simgesi: yeşil daire içinde beyaz yaprak (çizimle; harici görsel dosyası yoktur).</summary>
    public static void DrawLogo(Graphics graphics, RectangleF bounds, Color circle, Color leaf)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(circle))
        {
            graphics.FillEllipse(brush, bounds);
        }

        var cx = bounds.X + bounds.Width / 2;
        var cy = bounds.Y + bounds.Height / 2;
        var r = bounds.Width / 2;
        using var path = new GraphicsPath();
        path.AddBezier(cx - r * 0.45f, cy + r * 0.45f, cx - r * 0.55f, cy - r * 0.35f, cx + r * 0.05f, cy - r * 0.62f, cx + r * 0.5f, cy - r * 0.5f);
        path.AddBezier(cx + r * 0.5f, cy - r * 0.5f, cx + r * 0.62f, cy + r * 0.05f, cx + r * 0.35f, cy + r * 0.55f, cx - r * 0.45f, cy + r * 0.45f);
        path.CloseFigure();
        using (var brush = new SolidBrush(leaf))
        {
            graphics.FillPath(brush, path);
        }

        using var vein = new Pen(circle, Math.Max(1f, r * 0.09f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        graphics.DrawLine(vein, cx - r * 0.38f, cy + r * 0.38f, cx + r * 0.3f, cy - r * 0.3f);
    }

    private static Font Get(string family, float size, FontStyle style)
    {
        lock (Fonts)
        {
            if (!Fonts.TryGetValue((family, size, style), out var font))
            {
                font = new Font(family, size, style);
                Fonts[(family, size, style)] = font;
            }

            return font;
        }
    }
}
