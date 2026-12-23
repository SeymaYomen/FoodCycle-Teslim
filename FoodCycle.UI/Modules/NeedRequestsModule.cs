using FoodCycle.Business.Common;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Modules;

/// <summary>
/// UC-05, UC-06 / FR-09, FR-10: alıcı kurumun talepleri (Admin için bütün talepler) ve hesaplanan miktarlar. Karşılanmamış miktar yalnızca onaylı
/// teslimle azalır; başarısız teslim talebi karşılamaz. Elle talep kapatma yoktur (DD-14): talep, onaylı teslimler istenen miktara ulaşınca kapanır.
/// </summary>
internal sealed class NeedRequestsModule : GridModule<NeedRow>
{
    public const string NewNeedText = "Yeni talep";

    public NeedRequestsModule(UiContext context)
        : base(
            context,
            context.Can(Permission.ViewAllRecords) ? "İhtiyaç talepleri" : "Taleplerim",
            "Karşılanmamış = istenen − onaylı teslim. Açık kapasite = karşılanmamış − rezerve. Başarısız teslim talebi karşılamaz. "
            + "Talep, onaylı teslimler istenen miktara ulaşınca kendiliğinden kapanır; elle kapatma yoktur.",
            context.Can(Permission.CreateNeedRequest) ? "Henüz talep yok. \"Yeni talep\" ile kurumunuzun ihtiyacını bildirin." : "Henüz ihtiyaç talebi yok.")
    {
        if (context.Can(Permission.CreateNeedRequest))
        {
            AddCommand(NewNeedText, CreateNeedAsync);
        }

        AddFilters(
            (DisplayNames.Of(NeedRequestStatus.Open), row => row.NeedStatus == NeedRequestStatus.Open),
            (OpenCapacityFilterText, row => row.NeedStatus == NeedRequestStatus.Open && row.OpenCapacity > 0),
            (DisplayNames.Of(NeedRequestStatus.Closed), row => row.NeedStatus == NeedRequestStatus.Closed));
        EnableDetails("Ayrıntıları görmek için listeden bir talep seçin.");
    }

    public const string OpenCapacityFilterText = "Açık kapasitesi olan";

    protected override RecordDetail? Describe(NeedRow row)
    {
        var fields = new List<DetailField>
        {
            new("Ürün", $"{row.ProductName} ({row.Category})"),
            new("İstenen", $"{row.Requested:#,##0.###} {row.Unit}"),
            new("Öncelik ve gerekli tarih", $"{row.Priority} · {row.RequiredBy.ToString(TimeDisplay.DateTimeFormat)}"),
            new("Kabul edilen saklama", row.Storage),
            new("Onaylı teslim · başarısız teslim", $"{row.Delivered:#,##0.###} · {row.DeliveryFailed:#,##0.###} {row.Unit}"),
            new("Karşılanmamış · rezerve · açık kapasite", $"{row.Unmet:#,##0.###} · {row.Active:#,##0.###} · {row.OpenCapacity:#,##0.###} {row.Unit}"),
            new("Oluşturma", row.CreatedAt.ToString(TimeDisplay.DateTimeFormat))
        };
        if (Context.Can(Permission.ViewAllRecords))
        {
            fields.Insert(0, new("Kurum no", row.RecipientId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (!string.IsNullOrWhiteSpace(row.Allocations))
        {
            fields.Add(new("Tahsisler", row.Allocations));
        }

        var next = row.NeedStatus == NeedRequestStatus.Closed
            ? "İşlem yok. Onaylı teslimler istenen miktara ulaştı; talep kapandı."
            : row.OpenCapacity > 0
                ? "Açık kapasite için eşleştirme çalıştırıldığında uygun bağış kalemlerinden teklif gelebilir."
                : "Karşılanmamış miktarın tamamı için tahsis var; teklif kabulü ve teslimatlar bekleniyor.";
        return new RecordDetail($"Talep {row.Id}", row.Status, row.Tone, fields,
            Explanation: "Karşılanmamış = istenen − onaylı teslim. Açık kapasite = karşılanmamış − rezerve. Başarısız teslim talebi karşılamaz.",
            NextStep: next);
    }

    protected override int KeyOf(NeedRow row) => row.Id;

    protected override OperationResult<IReadOnlyList<NeedRow>> LoadRows()
    {
        var result = Context.Services.NeedRequests.ListNeedRequests(Context.ActorId);
        return result.IsSuccess
            ? OperationResult<IReadOnlyList<NeedRow>>.Success(result.Value.OrderByDescending(n => n.Id).Select(NeedRow.From).ToList())
            : OperationResult<IReadOnlyList<NeedRow>>.Failure(result.Error!);
    }

    protected override void ConfigureView()
    {
        string[] columns =
        [
            nameof(NeedRow.Id), nameof(NeedRow.Status), nameof(NeedRow.ProductName), nameof(NeedRow.Requested), nameof(NeedRow.Unit),
            nameof(NeedRow.Unmet), nameof(NeedRow.OpenCapacity), nameof(NeedRow.Priority), nameof(NeedRow.RequiredBy),
            nameof(NeedRow.Active), nameof(NeedRow.Delivered), nameof(NeedRow.Allocations)
        ];
        Ui.ShowColumns(View, Context.Can(Permission.ViewAllRecords) ? [.. columns, nameof(NeedRow.RecipientId)] : columns);
    }

    protected override void UpdateColumns() =>
        Ui.ToggleColumn(View, nameof(NeedRow.DeliveryFailed), Rows.Any(row => row.DeliveryFailed > 0), visibleIndex: 11);

    internal async Task CreateNeedAsync()
    {
        if (Context.Dialogs.ShowNewNeedRequest(FindForm(), Context))
        {
            Ui.ShowSuccess(StatusLabel, "İhtiyaç talebi kaydedildi.");
            await RefreshAndRevealNewAsync();
        }
    }
}
