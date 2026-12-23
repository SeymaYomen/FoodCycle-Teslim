using FoodCycle.Business.Common;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Modules;

/// <summary>UC-14 / FR-25: Admin işlem geçmişini görür. Kayıtlar değiştirilemez ve silinemez; ekranda böyle bir işlem yoktur.</summary>
internal sealed class AuditModule : GridModule<AuditRow>
{
    public AuditModule(UiContext context)
        : base(
            context,
            "İşlem geçmişi",
            "Her iş işleminde aynı transaction içinde yazılan denetim kayıtları. Kayıtlar değiştirilemez ve silinemez. "
            + "İlk yönetici kurulumu için kayıt yoktur (kurulumu yapan henüz kayıtlı değildir).",
            "Henüz işlem kaydı yok.")
    {
    }

    protected override int KeyOf(AuditRow row) => row.Id;

    protected override OperationResult<IReadOnlyList<AuditRow>> LoadRows()
    {
        var result = Context.Services.AuditLog.ListEvents(Context.ActorId);
        return result.IsSuccess
            ? OperationResult<IReadOnlyList<AuditRow>>.Success(result.Value.OrderByDescending(e => e.Id).Select(AuditRow.From).ToList())
            : OperationResult<IReadOnlyList<AuditRow>>.Failure(result.Error!);
    }
}
