using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace FoodCycle.UI.Tests.Reporting;

/// <summary>
/// Üretilen PDF'in sayfa metinlerini dosyanın baytlarından okur; testler böylece belge modelini değil, gerçekten yazılan dosyayı denetler. Genel
/// bir PDF okuyucusu değildir: yalnızca DevExpress'in ürettiği biçimi (Flate akışları, Type0 yazı tipleri, ToUnicode tabloları) tanır. Unicode
/// karşılığı olmayan bir karakter bulunursa metni eksik döndürmez, hata verir.
/// </summary>
internal sealed partial class PdfText
{
    private readonly Dictionary<int, string> _objects = [];

    private PdfText(byte[] content)
    {
        var raw = Encoding.Latin1.GetString(content);
        foreach (Match match in ObjectPattern().Matches(raw))
        {
            _objects[int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture)] = match.Groups[2].Value;
        }

        Pages = _objects.OrderBy(entry => entry.Key)
            .Where(entry => entry.Value.Contains("/Type /Pages", StringComparison.Ordinal))
            .SelectMany(entry => References(Regex.Match(entry.Value, @"/Kids\s*\[(.*?)\]", RegexOptions.Singleline).Groups[1].Value))
            .Select(PageText)
            .ToList();
        FontCount = Regex.Count(raw, @"/Subtype\s*/Type0\b");
        EmbeddedFontCount = Regex.Count(raw, @"/FontFile2\s+\d+ 0 R");
    }

    /// <summary>Sayfaların metni; art arda gelen boşluk ve satır sonları tek boşluktur (kaydırılan hücreler aranabilsin diye).</summary>
    public IReadOnlyList<string> Pages { get; }

    public string All => string.Join(' ', Pages);

    public int FontCount { get; }

    public int EmbeddedFontCount { get; }

    public static PdfText Read(string path) => new(File.ReadAllBytes(path));

    [GeneratedRegex(@"(?<!\d)(\d+) 0 obj(.*?)endobj", RegexOptions.Singleline)]
    private static partial Regex ObjectPattern();

    private static IEnumerable<int> References(string text) =>
        Regex.Matches(text, @"(\d+) 0 R").Select(match => int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture));

    private string PageText(int pageId)
    {
        var page = _objects[pageId];
        var resources = _objects[References(Regex.Match(page, @"/Resources\s+\d+ 0 R").Value).Single()];
        var fonts = Regex.Matches(resources, @"/(FNT\d+)\s+(\d+) 0 R").ToDictionary(
            match => match.Groups[1].Value,
            match => CharacterMap(int.Parse(match.Groups[2].ValueSpan, CultureInfo.InvariantCulture)));

        var text = new StringBuilder();
        Dictionary<string, string>? font = null;
        var content = StreamOf(References(Regex.Match(page, @"/Contents\s+\d+ 0 R").Value).Single());
        foreach (Match match in Regex.Matches(content, @"/(FNT\d+)\s+[\d.]+\s+Tf|((?:<[0-9A-Fa-f]*>|\[[^\]]*\]))\s*(?:Tj|TJ|')"))
        {
            if (match.Groups[1].Success)
            {
                font = fonts[match.Groups[1].Value];
                continue;
            }

            var codes = string.Concat(Regex.Matches(match.Groups[2].Value, "<([0-9A-Fa-f]*)>").Select(part => part.Groups[1].Value));
            foreach (var code in codes.Chunk(4))
            {
                text.Append(font![new string(code).ToUpperInvariant()]);
            }

            text.Append(' ');
        }

        return Regex.Replace(text.ToString(), @"\s+", " ").Trim();
    }

    private Dictionary<string, string> CharacterMap(int fontId)
    {
        var map = StreamOf(References(Regex.Match(_objects[fontId], @"/ToUnicode\s+\d+ 0 R").Value).Single());
        return Regex.Matches(map, @"<([0-9A-Fa-f]{4})>\s+<([0-9A-Fa-f]+)>\s*\r?\n")
            .Where(match => match.Groups[1].Value != "0000")
            .ToDictionary(
                match => match.Groups[1].Value.ToUpperInvariant(),
                match => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(match.Groups[2].Value)));
    }

    private string StreamOf(int objectId)
    {
        var body = _objects[objectId];
        var start = body.IndexOf("stream", StringComparison.Ordinal) + "stream".Length;
        start += body[start] == '\r' ? 2 : 1;
        var data = Encoding.Latin1.GetBytes(body[start..body.LastIndexOf("endstream", StringComparison.Ordinal)]);
        using var inflated = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        using var reader = new StreamReader(inflated, Encoding.Latin1);
        return reader.ReadToEnd();
    }
}
