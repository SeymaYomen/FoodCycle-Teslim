using System.Drawing.Imaging;
using System.Drawing.Printing;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Reporting;

/// <summary>
/// <see cref="ReportDocument"/>'i A4 yatay PDF olarak yazar (DD-55; DevExpress XtraPrinting, <c>DevExpress.Win</c> ile gelir). Yalnızca çizer:
/// veri okumaz, yetki ve içerik kararı vermez. Arayüz denetimi kullanmadığı için arka planda çalıştırılabilir.
/// </summary>
internal static class ReportPdfExporter
{
    /// <summary>
    /// PDF'i dosyaya yazar. Belge önce bellekte üretilir, sonra aynı klasördeki geçici dosya üzerinden yerine konur; hata olursa var olan
    /// dosya bozulmaz ve yarım dosya kalmaz.
    /// </summary>
    /// <exception cref="IOException">Dosya açık, disk dolu veya klasör yok.</exception>
    /// <exception cref="UnauthorizedAccessException">Konuma yazma izni yok veya dosya salt okunur.</exception>
    public static void Save(ReportDocument document, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var content = new MemoryStream();
        Write(document, content);

        var target = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".{Path.GetRandomFileName()}.tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                content.WriteTo(file);
            }

            File.Move(temporary, target, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    internal static void Write(ReportDocument document, Stream output)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        using var logoContent = Logo();
        using var logo = DXImage.FromStream(logoContent); // Resim dışa aktarma sırasında okunur; belge yazılana kadar açık kalmalıdır.
        using var system = new PrintingSystemBase();
        using var link = new LinkBase(system)
        {
            PaperKind = DXPaperKind.A4,
            Landscape = true,
            Margins = new DXMargins(Layout.SideMargin, Layout.SideMargin, Layout.TopMargin, Layout.BottomMargin)
        };
        link.CreateDetailArea += (_, e) => new Painter(system, e.Graph, logo).Draw(document);
        link.CreateMarginalFooterArea += (_, e) => DrawFooter(e.Graph, document);
        link.CreateDocument();

        var options = new PdfExportOptions();
        options.DocumentOptions.Title = $"FoodCycle – {document.Title}";
        options.DocumentOptions.Author = "FoodCycle";
        options.DocumentOptions.Application = "FoodCycle";
        system.ExportToPdf(output, options);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Asıl hata kullanıcıya bildirilir; silinemeyen geçici dosya onu gölgelememelidir.
        }
    }

    private static MemoryStream Logo()
    {
        using var bitmap = new Bitmap(192, 192);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Theme.BrandDark);
            Theme.DrawLogo(graphics, new RectangleF(4, 4, 184, 184), Color.White, Theme.Brand);
        }

        var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        return stream;
    }

    private static void DrawFooter(BrickGraphics graph, ReportDocument document)
    {
        graph.PageUnit = DXGraphicsUnit.Point;
        graph.Font = Fonts.Small;
        graph.BackColor = Color.Transparent;
        graph.BorderColor = Theme.Border;
        graph.BorderWidth = 1;
        graph.StringFormat = new BrickStringFormat(DXStringAlignment.Near, DXStringAlignment.Center);
        graph.DrawString($"FoodCycle · {document.Title} · {document.GeneratedText}", Theme.TextMuted,
            new RectangleF(0, 10, Layout.Width, 18), BorderSide.Top);
        graph.StringFormat = new BrickStringFormat(DXStringAlignment.Far, DXStringAlignment.Center);
        var pageNumber = graph.DrawPageInfo(PageInfo.NumberOfTotal, "Sayfa {0} / {1}", Theme.TextMuted, new RectangleF(0, 10, 120, 18), BorderSide.None);
        pageNumber.Alignment = BrickAlignment.Far; // Kenar alanında yatay konumu hizalama belirler.
    }

    /// <summary>Sayfa ölçüleri. Kenar boşlukları 1/100 inç, diğer değerler punto (1/72 inç).</summary>
    private static class Layout
    {
        public const int SideMargin = 45;
        public const int TopMargin = 45;
        public const int BottomMargin = 65;
        public const float Width = 841.8f - 2 * SideMargin * 0.72f;

        /// <summary>Kullanılabilir yükseklik; yuvarlama farkının sayfayı taşırmaması için küçük bir pay bırakılır.</summary>
        public const float Height = 595.2f - (TopMargin + BottomMargin) * 0.72f - 4;
        public const float CellPadding = 4;
        public const float TableHeaderHeight = 30;
        public const float MinRowHeight = 19;
        public const float TableTitleHeight = 24;
        public const float TableGap = 16;
        public const float MaxRowHeight = Height - TableTitleHeight - TableHeaderHeight;
        public const int ShortTableRows = 10;
    }

    private static class Fonts
    {
        public static readonly DXFont Brand = new(Theme.SemiboldFamily, 11f);
        public static readonly DXFont Title = new(Theme.SemiboldFamily, 18f);
        public static readonly DXFont Section = new(Theme.SemiboldFamily, 12f);
        public static readonly DXFont Metric = new(Theme.SemiboldFamily, 17f);
        public static readonly DXFont Header = new(Theme.SemiboldFamily, 8f);
        public static readonly DXFont Body = new(Theme.FontFamily, 8.5f);
        public static readonly DXFont Small = new(Theme.FontFamily, 8f);
    }

    /// <summary>Belgeyi yukarıdan aşağıya çizer; satırları bölmeden sayfa geçişine karar verir ve tablo başlığını her sayfada yineler.</summary>
    private sealed class Painter
    {
        private readonly PrintingSystemBase _system;
        private readonly BrickGraphics _graph;
        private readonly DXImage _logo;
        private float _y;
        private float _pageStart;

        public Painter(PrintingSystemBase system, BrickGraphics graph, DXImage logo)
        {
            _system = system;
            _graph = graph;
            _logo = logo;
            _graph.PageUnit = DXGraphicsUnit.Point;
        }

        private float Remaining => _pageStart + Layout.Height - _y;

        public void Draw(ReportDocument document)
        {
            DrawHeading(document);
            DrawMetrics(document.Metrics);
            foreach (var table in document.Tables)
            {
                DrawTable(table);
            }
        }

        private void DrawHeading(ReportDocument document)
        {
            Fill(new RectangleF(0, _y, Layout.Width, 58), Theme.BrandDark);
            _graph.BackColor = Theme.BrandDark;
            _graph.DrawImage(_logo, new RectangleF(14, _y + 12, 34, 34), BorderSide.None, Theme.BrandDark);
            Text("FoodCycle – Gıda Köprüsü", Fonts.Brand, Theme.OnBrandMuted, new RectangleF(60, _y + 7, 500, 17), back: Theme.BrandDark);
            Text(document.Title, Fonts.Title, Color.White, new RectangleF(60, _y + 24, 500, 27), back: Theme.BrandDark);
            _y += 68;
            foreach (var (label, value) in new[]
            {
                ("Kapsam", document.ScopeText), ("Oluşturulma tarihi aralığı", document.PeriodText), ("Raporun alındığı zaman", document.GeneratedText)
            })
            {
                Text(label + ":", Fonts.Header, Theme.BrandDark, new RectangleF(0, _y, 140, 15));
                Text(value, Fonts.Body, Theme.Text, new RectangleF(140, _y, Layout.Width - 140, 15));
                _y += 15;
            }

            _y += 3;
            var noteHeight = Measure(ReportDocument.NoteText, Fonts.Small, Layout.Width);
            Text(ReportDocument.NoteText, Fonts.Small, Theme.TextMuted, new RectangleF(0, _y, Layout.Width, noteHeight), wrap: true);
            _y += noteHeight + 8;
        }

        private void DrawMetrics(IReadOnlyList<ReportMetric> metrics)
        {
            const float Gap = 8;
            var width = (Layout.Width - Gap * (metrics.Count - 1)) / metrics.Count;
            for (var i = 0; i < metrics.Count; i++)
            {
                var (fore, back) = metrics[i].Value > 0 && metrics[i].Tone != StatusTone.Neutral
                    ? Theme.ToneColors(metrics[i].Tone)
                    : (Theme.Text, Theme.Surface);
                var x = i * (width + Gap);
                Fill(new RectangleF(x, _y, width, 50), back, BorderSide.All);
                Text(metrics[i].Value.ToString("#,##0", System.Globalization.CultureInfo.GetCultureInfo("tr-TR")), Fonts.Metric, fore,
                    new RectangleF(x + 8, _y + 4, width - 16, 25), back: back);
                Text(metrics[i].Label, Fonts.Small, Theme.TextMuted, new RectangleF(x + 8, _y + 30, width - 16, 15), back: back);
            }

            _y += 50 + Layout.TableGap;
        }

        private void DrawTable(ReportTable table)
        {
            var widths = Widths(table.Columns);
            var heights = Enumerable.Range(0, table.Rows.Count).Select(row => RowHeight(table, row, widths)).ToArray();

            // Başlık sayfa sonunda tek başına kalmaz ve kısa tablo bölünmez: gereken yükseklik kalmadıysa tablo yeni sayfada başlar.
            var together = heights.Length switch
            {
                0 => Layout.MinRowHeight,
                <= Layout.ShortTableRows => Math.Min(heights.Sum(), Layout.MaxRowHeight),
                _ => heights[0]
            };
            if (Remaining < Layout.TableTitleHeight + Layout.TableHeaderHeight + together)
            {
                BreakPage();
            }

            DrawTableTitle(table.Title);
            if (table.Rows.Count == 0)
            {
                Text(table.EmptyText, Fonts.Body, Theme.TextMuted, new RectangleF(0, _y, Layout.Width, Layout.MinRowHeight));
                _y += Layout.MinRowHeight + Layout.TableGap;
                return;
            }

            DrawTableHeader(table.Columns, widths);
            for (var row = 0; row < table.Rows.Count; row++)
            {
                if (Remaining < heights[row])
                {
                    BreakPage();
                    DrawTableTitle(table.Title + " (devam)");
                    DrawTableHeader(table.Columns, widths);
                }

                DrawRow(table, row, widths, heights[row]);
            }

            _y += Layout.TableGap;
        }

        private void DrawTableTitle(string title)
        {
            Text(title, Fonts.Section, Theme.BrandDark, new RectangleF(0, _y, Layout.Width, 20));
            _y += Layout.TableTitleHeight;
        }

        private void DrawTableHeader(IReadOnlyList<ReportColumn> columns, float[] widths)
        {
            Fill(new RectangleF(0, _y, widths.Sum(), Layout.TableHeaderHeight), Theme.Brand);
            var x = 0f;
            for (var i = 0; i < columns.Count; i++)
            {
                Cell(columns[i].Caption, Fonts.Header, Color.White, Theme.Brand, x, widths[i], Layout.TableHeaderHeight, columns[i].AlignRight);
                x += widths[i];
            }

            _y += Layout.TableHeaderHeight;
        }

        private void DrawRow(ReportTable table, int row, float[] widths, float height)
        {
            var back = row % 2 == 0 ? Theme.Card : Theme.Surface;
            Fill(new RectangleF(0, _y, widths.Sum(), height), back, BorderSide.Bottom);
            var x = 0f;
            for (var i = 0; i < table.Columns.Count; i++)
            {
                Cell(table.Rows[row][i], Fonts.Body, Theme.Text, back, x, widths[i], height, table.Columns[i].AlignRight);
                x += widths[i];
            }

            _y += height;
        }

        private void Cell(string text, DXFont font, Color fore, Color back, float x, float width, float height, bool right)
        {
            var area = new RectangleF(x + Layout.CellPadding, _y + 2, width - 2 * Layout.CellPadding, height - 4);
            Text(text, font, fore, area, right, wrap: true, back);
        }

        private static float RowHeight(ReportTable table, int row, float[] widths)
        {
            var height = Layout.MinRowHeight;
            for (var i = 0; i < widths.Length; i++)
            {
                height = Math.Max(height, Measure(table.Rows[row][i], Fonts.Body, widths[i] - 2 * Layout.CellPadding) + 6);
            }

            // Tek sayfaya sığmayacak kadar uzun metin sayfa yüksekliğinde kesilir ve üç nokta ile gösterilir.
            return Math.Min(height, Layout.MaxRowHeight);
        }

        private static float Measure(string text, DXFont font, float width) =>
            text.Length == 0 ? 0 : BrickGraphics.MeasureString(text, font, (int)width, Format(false, true).Value, DXGraphicsUnit.Point).Height;

        private void BreakPage()
        {
            _system.InsertPageBreak(_y);
            _pageStart = _y;
        }

        private void Fill(RectangleF bounds, Color color, BorderSide sides = BorderSide.None)
        {
            _graph.BorderWidth = 0.6f;
            _graph.DrawRect(bounds, sides, color, Theme.Border);
        }

        private void Text(string text, DXFont font, Color fore, RectangleF bounds, bool right = false, bool wrap = false, Color? back = null)
        {
            _graph.Font = font;
            _graph.BackColor = back ?? Color.White;
            _graph.StringFormat = Format(right, wrap);
            _graph.DrawString(text, fore, bounds, BorderSide.None);
        }

        private static BrickStringFormat Format(bool right, bool wrap) => new(
            wrap ? 0 : DXStringFormatFlags.NoWrap,
            right ? DXStringAlignment.Far : DXStringAlignment.Near,
            DXStringAlignment.Center,
            DXStringTrimming.EllipsisCharacter);

        private static float[] Widths(IReadOnlyList<ReportColumn> columns)
        {
            var total = columns.Sum(column => column.Weight);

            // Az sütunlu tablolar sayfaya yayılmaz; sayılar ait oldukları satırdan uzaklaşmaz.
            var width = Layout.Width * Math.Min(1f, 0.14f * columns.Count + 0.16f);
            return columns.Select(column => width * column.Weight / total).ToArray();
        }
    }
}
