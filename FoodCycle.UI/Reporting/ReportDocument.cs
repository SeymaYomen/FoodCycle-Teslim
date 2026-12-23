using System.Globalization;
using FoodCycle.Business.Reporting;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Reporting;

/// <summary>Rapor özetindeki bir sayı (kayıt sayısı; birimli miktar değildir).</summary>
internal sealed record ReportMetric(string Label, int Value, StatusTone Tone = StatusTone.Neutral);

/// <summary>Tablo sütunu: başlık, tablo içindeki göreli genişlik ve sayı sütunları için sağa hizalama.</summary>
internal sealed record ReportColumn(string Caption, float Weight, bool AlignRight = false);

/// <summary>Belgedeki bir tablo; hücreler gösterilecek metindir.</summary>
internal sealed record ReportTable(
    string Title,
    string EmptyText,
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>
/// Dışa aktarılacak raporun içeriği (DD-55). Yalnızca Business'ın ürettiği <see cref="ActivityReport"/> değerlerini metne çevirir: miktar
/// hesaplamaz, yetki kararı vermez ve çizim bilgisi içermez (çizim: <see cref="ReportPdfExporter"/>). Kapsamı ve kişisel veri sınırını rapor
/// belirler; rapor modelinde adres, e-posta ve parola yoktur. Kapsam dışındaki tablolar boş olarak değil, hiç eklenmez.
/// </summary>
internal sealed record ReportDocument(
    string Title,
    string ScopeText,
    string PeriodText,
    string GeneratedText,
    IReadOnlyList<ReportMetric> Metrics,
    IReadOnlyList<ReportTable> Tables)
{
    public const string NoteText =
        "Miktarlar raporun alındığı andaki durumu gösterir. Tarih aralığı oluşturulma zamanına uygulanır. Farklı birimlerdeki miktarlar toplanmaz; "
        + "onay bekleyen teslimat teslim edilmiş sayılmaz.";

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static ReportDocument From(ActivityReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var tables = new List<ReportTable>();
        if (report.Scope is ReportScope.All or ReportScope.OwnDonations)
        {
            tables.Add(ProductTable(report));
        }

        if (report.Scope is ReportScope.All or ReportScope.OwnNeedRequests)
        {
            tables.Add(NeedTable(report));
        }

        tables.Add(DeliveryTable(report));
        tables.Add(StatusTable(report));
        if (report.Scope == ReportScope.All)
        {
            tables.Add(UserTable(report));
        }

        return new ReportDocument(
            "Faaliyet Raporu",
            ScopeName(report.Scope),
            PeriodName(report.Period),
            DateText(TimeDisplay.ToLocal(report.GeneratedAtUtc)),
            MetricsOf(report),
            tables);
    }

    /// <summary>Özet sayıları; ekrandaki özet satırı ile dışa aktarılan belge aynı listeyi kullanır.</summary>
    public static IReadOnlyList<ReportMetric> MetricsOf(ActivityReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var metrics = new List<ReportMetric>();
        if (report.Scope is ReportScope.All or ReportScope.OwnDonations)
        {
            metrics.Add(new("Bağış sayısı", report.DonationCount));
        }

        if (report.VolunteerTaskCount is { } tasks)
        {
            metrics.Add(new("Görev sayısı", tasks));
        }

        metrics.Add(new("Onaylı teslimat", report.ConfirmedDeliveries.Count, StatusTone.Success));
        metrics.Add(new("Onay bekleyen", report.AwaitingConfirmationCount, StatusTone.Progress));
        metrics.Add(new("Teslim başarısız", report.DeliveryFailedCount, StatusTone.Danger));
        metrics.Add(new("Süresi doldu, işlenmedi", report.OverdueUnprocessedCount, StatusTone.Pending));
        return metrics;
    }

    private static ReportTable ProductTable(ActivityReport report) => new(
        "Ürünler",
        "Bu kapsamda bağışlanan ürün yok.",
        [
            new("Kategori", 1.5f), new("Ürün", 2f), new("Birim", 0.9f), new("Kalem sayısı", 0.9f, true), new("Bağışlanan", 1.1f, true),
            new("Aktif rezervasyon", 1.2f, true), new("Onaylı teslim", 1.1f, true), new("Teslim başarısız", 1.1f, true),
            new("Kullanılabilir", 1.2f, true)
        ],
        Rows(report.Products.Select(ProductReportRow.From), row =>
        [
            row.Category, row.ProductName, row.Unit, Number(row.ItemCount), Number(row.Donated), Number(row.ActiveReserved),
            Number(row.Delivered), Number(row.DeliveryFailed), Number(row.Available)
        ]));

    private static ReportTable NeedTable(ActivityReport report) => new(
        "İhtiyaçlar",
        "Bu kapsamda ihtiyaç talebi yok.",
        [
            new("Talep no", 0.7f, true), new("Alıcı kurum", 1.8f), new("Ürün", 1.5f), new("Birim", 0.9f), new("Öncelik", 0.9f),
            new("Talep zamanı", 1.2f), new("Durum", 0.9f), new("İstenen", 0.95f, true), new("Onaylı teslim", 0.95f, true),
            new("Teslim başarısız", 1f, true), new("Aktif rezervasyon", 1.2f, true), new("Karşılanmamış", 1.2f, true), new("Açık kapasite", 1f, true)
        ],
        Rows(report.Needs.Select(NeedReportRowView.From), row =>
        [
            Number(row.NeedRequestId), row.Recipient, row.ProductName, row.Unit, row.Priority, DateText(row.CreatedAt), row.Status,
            Number(row.Requested), Number(row.Delivered), Number(row.DeliveryFailed), Number(row.ActiveReserved), Number(row.Unmet),
            Number(row.OpenCapacity)
        ]));

    private static ReportTable DeliveryTable(ActivityReport report)
    {
        // Gönüllü adını yalnızca Admin ve gönüllünün kendisi görür; kararı Business verir (diğer rollerde ad boştur). Ad hiç yoksa sütun eklenmez
        // ve gönüllü kimliği de belgeye yazılmaz.
        var withVolunteer = report.ConfirmedDeliveries.Any(delivery => delivery.VolunteerName is not null);
        List<ReportColumn> columns =
        [
            new("Tahsis no", 0.8f, true), new("Alıcı kurum", 2.4f), new("Ürün", 2f), new("Miktar", 1f, true), new("Birim", 0.9f)
        ];
        if (withVolunteer)
        {
            columns.Add(new("Gönüllü", 1.8f));
        }

        columns.Add(new("Onay zamanı", 1.4f));
        return new(
            "Onaylı teslimatlar",
            "Bu kapsamda onaylı teslimat yok.",
            columns,
            Rows(report.ConfirmedDeliveries.Select(DeliveryReportRow.From), row =>
            {
                List<string> cells = [Number(row.AllocationId), row.Recipient, row.ProductName, Number(row.Quantity), row.Unit];
                if (withVolunteer)
                {
                    cells.Add(row.VolunteerName);
                }

                cells.Add(row.ConfirmedAt is { } confirmed ? DateText(confirmed) : "");
                return cells;
            }));
    }

    private static ReportTable StatusTable(ActivityReport report) => new(
        "Tahsis durumları",
        "Bu kapsamda tahsis yok.",
        [new("Tahsis durumu", 3f), new("Kayıt sayısı", 1f, true)],
        Rows(report.AllocationsByStatus.Where(count => count.Count > 0).Select(StatusCountRow.From), row => [row.Status, Number(row.Count)]));

    private static ReportTable UserTable(ActivityReport report) => new(
        "Kullanıcılar",
        "Kullanıcı kaydı yok.",
        [new("Rol", 2f), new("Aktif", 1f, true), new("Pasif", 1f, true)],
        Rows(report.UserCounts.Select(UserCountReportRow.From), row => [row.Role, Number(row.Active), Number(row.Inactive)]));

    private static List<IReadOnlyList<string>> Rows<TRow>(IEnumerable<TRow> rows, Func<TRow, IReadOnlyList<string>> cells) =>
        rows.Select(cells).ToList();

    private static string ScopeName(ReportScope scope) => scope switch
    {
        ReportScope.All => "Yönetici: bütün kayıtlar",
        ReportScope.OwnDonations => "Bağışçı: kendi bağışları",
        ReportScope.OwnNeedRequests => "Alıcı kurum: kendi talepleri",
        ReportScope.OwnDeliveries => "Gönüllü: kendi teslimat görevleri",
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Tanımsız rapor kapsamı.")
    };

    private static string PeriodName(ReportPeriod period) => (period.FromUtc, period.ToUtc) switch
    {
        ({ } from, { } to) => $"{DateText(TimeDisplay.ToLocal(from))} – {DateText(TimeDisplay.ToLocal(to))} (bitiş hariç)",
        ({ } from, null) => $"{DateText(TimeDisplay.ToLocal(from))} ve sonrası",
        (null, { } to) => $"{DateText(TimeDisplay.ToLocal(to))} öncesi",
        _ => "Bütün kayıtlar"
    };

    private static string DateText(DateTime local) => local.ToString(TimeDisplay.DateTimeFormat, Turkish);

    private static string Number(decimal value) => value.ToString(Ui.DecimalFormat, Turkish);
}
