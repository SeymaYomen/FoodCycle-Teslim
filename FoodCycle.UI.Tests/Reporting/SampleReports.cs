using FoodCycle.Business.Reporting;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;

namespace FoodCycle.UI.Tests.Reporting;

/// <summary>PDF testleri için elle kurulmuş raporlar; satır sayısı ve metinler veri tabanı olmadan belirlenebilir.</summary>
internal static class SampleReports
{
    public const string TurkishText = "Çiğ köfte, şöbiyet, ıspanak, İğde – ĞÜŞİÖÇ ğüşıöç";

    public static readonly DateTime Now = new(2026, 12, 23, 9, 30, 0, DateTimeKind.Utc);

    public static ActivityReport Admin(int rows, string productName = TurkishText, ReportPeriod? period = null) => new(
        ReportScope.All,
        Now,
        period ?? ReportPeriod.All,
        rows,
        Enumerable.Range(1, rows).Select(i => new ProductTotalsRow(
            FoodCategory.PreparedMeals, $"{productName} {i}", Unit.Kg, 2, 1250.5m + i, 100m, 50.125m, 25m, 1075.375m + i)).ToList(),
        Enumerable.Range(1, rows).Select(i => new NeedReportRow(
            i, 3, "Umut Aşevi ve Dayanışma Derneği", FoodCategory.BakeryGoods, $"{productName} {i}", Unit.Adet, Priority.High,
            Now.AddHours(-i), NeedRequestStatus.Open, 20m, 5m, 1m, 2m, 15m, 13m)).ToList(),
        [new(AllocationStatus.Delivered, rows), new(AllocationStatus.AwaitingConfirmation, 1), new(AllocationStatus.Rejected, 0)],
        Enumerable.Range(1, rows).Select(i => new ConfirmedDeliveryRow(
            i, 3, "Umut Aşevi ve Dayanışma Derneği", FoodCategory.BakeryGoods, $"{productName} {i}", 5m, Unit.Adet, 4, "Gönüllü Işıl", Now.AddMinutes(-i))).ToList(),
        1,
        2,
        3,
        null,
        [new(UserRole.Donor, 2, 0), new(UserRole.Recipient, 2, 1), new(UserRole.Volunteer, 1, 0), new(UserRole.Admin, 1, 0)]);

    public static ActivityReport Empty(ReportScope scope) => new(
        scope, Now, ReportPeriod.All, 0, [], [], [], [], 0, 0, 0, scope == ReportScope.OwnDeliveries ? 0 : null, []);
}
