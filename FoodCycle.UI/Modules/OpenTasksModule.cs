using FoodCycle.Business.Common;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Modules;

/// <summary>UC-10: gönüllü, kabul edilmiş ve henüz gönüllüsü olmayan teslimat görevlerini görür ve üstlenir.</summary>
internal sealed class OpenTasksModule : GridModule<AllocationRow>
{
    public const string ClaimText = "Görevi üstlen";

    public OpenTasksModule(UiContext context)
        : base(
            context,
            "Açık görevler",
            "Kabul edilmiş ve gönüllüsü olmayan teslimatlar. Görevi üstlendiğinizde tahsis size atanır; teslim almayı \"Görevlerim\" ekranından "
            + "kaydedin. Mesafe X/Y koordinat farkıdır, kilometre değildir.",
            "Şu anda üstlenilebilecek açık görev yok.")
    {
        AddRowAction(ClaimText, ClaimAsync, _ => true, Icons.Hand);
        EnableDetails("Ayrıntıları görmek için bir görev seçin. Adresler görevi üstlendikten sonra \"Görevlerim\" ekranında görünür.");
    }

    protected override RecordDetail? Describe(AllocationRow row) => AllocationsModule.DescribeAllocation(row, includeTimeline: false) with
    {
        NextStep = row.IsOverdueUnprocessed
            ? DeliveryTimeline.NextStep(row)
            : "Görevi üstlenirseniz tahsis size atanır. Gıdayı bağışçıdan aldığınız anda \"Görevlerim\" ekranından \"Teslim aldım\" kaydını yapın."
    };

    protected override int KeyOf(AllocationRow row) => row.Id;

    protected override OperationResult<IReadOnlyList<AllocationRow>> LoadRows()
    {
        var result = Context.Services.AllocationQueries.ListOpenDeliveryTasks(Context.ActorId);
        return result.IsSuccess
            ? OperationResult<IReadOnlyList<AllocationRow>>.Success(result.Value.Select(AllocationRow.From).ToList())
            : OperationResult<IReadOnlyList<AllocationRow>>.Failure(result.Error!);
    }

    protected override void ConfigureView()
    {
        // Açık görevde adres verilmez (DD-49); durum bütün satırlarda aynıdır, teslimat zamanları henüz yoktur.
        Ui.ShowColumns(
            View,
            nameof(AllocationRow.Id), nameof(AllocationRow.ProductName), nameof(AllocationRow.Quantity), nameof(AllocationRow.Unit),
            nameof(AllocationRow.DonorOrganization), nameof(AllocationRow.RecipientOrganization), nameof(AllocationRow.Priority),
            nameof(AllocationRow.Distance), nameof(AllocationRow.EffectiveDeadline));
    }

    protected override void UpdateColumns() =>
        Ui.ToggleColumn(View, nameof(AllocationRow.OverdueWarning), Rows.Any(row => row.OverdueWarning.Length > 0), visibleIndex: 1);

    internal Task ClaimAsync(AllocationRow row) =>
        ExecuteAsync(
            () => Context.Services.Deliveries.ClaimTask(Context.ActorId, row.Id),
            $"Tahsis {row.Id} size atandı. Teslim almayı \"Görevlerim\" ekranından kaydedin.");
}
