using System.Globalization;
using System.Text;
using DevExpress.Utils.Svg;

namespace FoodCycle.UI.Common;

/// <summary>
/// Menü ve düğmelerde kullanılan basit çizgi simgeleri (24×24 SVG, bu proje için yazıldı; harici görsel paketi gerekmez). Vektörel olduğu için
/// her ekran ölçeğinde keskin görünür. Renk çağıran tarafından verilir.
/// </summary>
internal static class Icons
{
    public const string Overview = "M4 4h7v7H4z M13 4h7v4h-7z M13 10h7v10h-7z M4 13h7v7H4z";
    public const string Users = "M9 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7z M2.5 20c0-3.6 2.9-6 6.5-6s6.5 2.4 6.5 6 M16 4.3a3.5 3.5 0 0 1 0 6.4 M18 14.4c2.1.7 3.5 2.6 3.5 5.6";
    public const string Matching = "M4 7h12 M13 4l3 3-3 3 M20 17H8 M11 14l-3 3 3 3";
    public const string Truck = "M2.5 6h11v10h-11z M13.5 9.5h4l3.5 3.5v3h-7.5 M7 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4z M17 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4z";
    public const string Donation = "M3.5 9h17v4h-17z M5 13v7.5h14V13 M12 9v11.5 M12 9C9.5 9 7 8 7 6.2 7 4.8 8.2 4 9.3 4 11 4 12 6.5 12 9z M12 9c2.5 0 5-1 5-2.8C17 4.8 15.8 4 14.7 4 13 4 12 6.5 12 9z";
    public const string Need = "M8 4.5H6.5A1.5 1.5 0 0 0 5 6v13.5A1.5 1.5 0 0 0 6.5 21h11a1.5 1.5 0 0 0 1.5-1.5V6a1.5 1.5 0 0 0-1.5-1.5H16 M8 3h8v3H8z M8.5 11h7 M8.5 15h7";
    public const string History = "M12 21a9 9 0 1 0-9-9 M3 12V7.5 M3 12h4.5 M12 7.5V12l3 2";
    public const string Chart = "M4 20h16 M7 20v-6 M12 20V8 M17 20v-9";
    public const string Tasks = "M9 6h11 M9 12h11 M9 18h11 M3.5 6l1.5 1.5L7.5 5 M3.5 12l1.5 1.5L7.5 11 M3.5 18l1.5 1.5L7.5 17";
    public const string Plus = "M12 5v14 M5 12h14";
    public const string Refresh = "M20 11a8 8 0 1 0-2.3 5.7 M20 5v6h-6";
    public const string Check = "M5 12.5l4.5 4.5L19 7.5";
    public const string Close = "M6 6l12 12 M18 6L6 18";
    public const string Logout = "M15 4h3.5A1.5 1.5 0 0 1 20 5.5v13a1.5 1.5 0 0 1-1.5 1.5H15 M10 16.5L14.5 12 10 7.5 M14.5 12H4";
    public const string Warning = "M12 4l9 16H3z M12 10v4.5 M12 17.5v.5";
    public const string Play = "M7 4.5v15l12-7.5z";
    public const string Hand = "M12 21c-4 0-6.5-2.5-7.5-6l-1.2-3.8a1.3 1.3 0 0 1 2.4-.9L7 13V5.5a1.3 1.3 0 0 1 2.6 0V11 M9.6 10V4.3a1.3 1.3 0 0 1 2.6 0V10 M12.2 10V5.3a1.3 1.3 0 0 1 2.6 0V11 M14.8 11V7.3a1.3 1.3 0 0 1 2.6 0V14c0 4-2 7-5.4 7";
    public const string Box = "M12 3l8 4.5v9L12 21l-8-4.5v-9z M4 7.5l8 4.5 8-4.5 M12 12v9";
    public const string Copy = "M9 9h11v11H9z M5 15H4V4h11v1";
    public const string Save = "M12 4v11 M7.5 10.5L12 15l4.5-4.5 M4 16.5V20h16v-3.5";
    public const string Leaf = "M5 19C5 10 10 5 19 5c0 9-5 14-14 14z M5 19l8-8";

    /// <summary>
    /// Simge önbelleği arayüz iş parçacığı başınadır. <see cref="SvgImage"/> çizdiği bit eşlemleri kendi içinde tutar ve GDI+ görüntüleri
    /// iş parçacıkları arasında paylaşılamaz ("Object is currently in use elsewhere"). Uygulamada tek arayüz iş parçacığı vardır; ayrı
    /// iş parçacıklarında pencere açan arayüz testleri de böylece aynı görüntüyü aynı anda kullanmaz.
    /// </summary>
    [ThreadStatic]
    private static Dictionary<(string, int), SvgImage>? t_cache;

    private static Dictionary<(string, int), SvgImage> Cache => t_cache ??= [];

    /// <summary>Çizgi simgesini verilen renkte SVG görüntüsü olarak döndürür (önbellekli).</summary>
    public static SvgImage Get(string path, Color color)
    {
        var key = (path, color.ToArgb());
        if (!Cache.TryGetValue(key, out var image))
        {
            var hex = string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}");
            var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\" width=\"24\" height=\"24\">"
                + $"<path d=\"{path}\" fill=\"none\" stroke=\"{hex}\" stroke-width=\"1.8\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/></svg>";
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
            image = SvgImage.FromStream(stream);
            Cache[key] = image;
        }

        return image;
    }

    /// <summary>SVG simgeyi verilen ölçekte bit eşleme olarak çizer (özel çizim yapılan denetimler için).</summary>
    public static Image? Render(SvgImage image, double scale)
    {
        ArgumentNullException.ThrowIfNull(image);
        var bitmap = new SvgBitmap(image);
        return bitmap.Render(null, scale);
    }

    /// <summary>Uygulama simgesi: yeşil daire içinde beyaz yaprak (pencere başlığı ve görev çubuğu).</summary>
    public static SvgImage AppIcon()
    {
        var key = ("app", 0);
        if (!Cache.TryGetValue(key, out var image))
        {
            const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 32 32\" width=\"32\" height=\"32\">"
                + "<circle cx=\"16\" cy=\"16\" r=\"15\" fill=\"#2E7D32\"/>"
                + "<path d=\"M9 23C9 14 14 9 23 9c0 9-5 14-14 14z\" fill=\"#FFFFFF\"/>"
                + "<path d=\"M9.5 22.5l8-8\" fill=\"none\" stroke=\"#2E7D32\" stroke-width=\"1.6\" stroke-linecap=\"round\"/></svg>";
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
            image = SvgImage.FromStream(stream);
            Cache[key] = image;
        }

        return image;
    }
}
