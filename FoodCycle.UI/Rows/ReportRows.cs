using System.ComponentModel;
using FoodCycle.Business.Reporting;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Rows;

/// <summary>Rapor tablolarının satırları (F3-9). Business rapor kayıtlarını yalnızca Türkçe adlarla biçimlendirir; miktar hesaplamaz.</summary>
public sealed class ProductReportRow
{
    [DisplayName("Kategori")] public string Category { get; init; } = "";
    [DisplayName("Ürün")] public string ProductName { get; init; } = "";
    [DisplayName("Birim")] public string Unit { get; init; } = "";
    [DisplayName("Kalem sayısı")] public int ItemCount { get; init; }
    [DisplayName("Bağışlanan")] public decimal Donated { get; init; }
    [DisplayName("Aktif rezervasyon")] public decimal ActiveReserved { get; init; }
    [DisplayName("Onaylı teslim")] public decimal Delivered { get; init; }
    [DisplayName("Teslim başarısız")] public decimal DeliveryFailed { get; init; }
    [DisplayName("Kullanılabilir")] public decimal Available { get; init; }

    public static ProductReportRow From(ProductTotalsRow row) => new()
    {
        Category = DisplayNames.Of(row.Category),
        ProductName = row.ProductName,
        Unit = DisplayNames.Of(row.Unit),
        ItemCount = row.ItemCount,
        Donated = row.Donated,
        ActiveReserved = row.ActiveReserved,
        Delivered = row.Delivered,
        DeliveryFailed = row.DeliveryFailed,
        Available = row.Available
    };
}

public sealed class NeedReportRowView
{
    [DisplayName("Talep no")] public int NeedRequestId { get; init; }
    [DisplayName("Alıcı kurum")] public string Recipient { get; init; } = "";
    [DisplayName("Ürün")] public string ProductName { get; init; } = "";
    [DisplayName("Birim")] public string Unit { get; init; } = "";
    [DisplayName("Öncelik")] public string Priority { get; init; } = "";
    [DisplayName("Talep zamanı")] public DateTime CreatedAt { get; init; }
    [DisplayName("Durum")] public string Status { get; init; } = "";
    [DisplayName("İstenen")] public decimal Requested { get; init; }
    [DisplayName("Onaylı teslim")] public decimal Delivered { get; init; }
    [DisplayName("Teslim başarısız")] public decimal DeliveryFailed { get; init; }
    [DisplayName("Aktif rezervasyon")] public decimal ActiveReserved { get; init; }
    [DisplayName("Karşılanmamış")] public decimal Unmet { get; init; }
    [DisplayName("Açık kapasite")] public decimal OpenCapacity { get; init; }

    public static NeedReportRowView From(NeedReportRow row) => new()
    {
        NeedRequestId = row.NeedRequestId,
        Recipient = row.RecipientOrganizationName,
        ProductName = row.ProductName,
        Unit = DisplayNames.Of(row.Unit),
        Priority = DisplayNames.Of(row.Priority),
        CreatedAt = TimeDisplay.ToLocal(row.CreatedAt),
        Status = DisplayNames.Of(row.Status),
        Requested = row.Requested,
        Delivered = row.Delivered,
        DeliveryFailed = row.DeliveryFailed,
        ActiveReserved = row.ActiveReserved,
        Unmet = row.Unmet,
        OpenCapacity = row.OpenCapacity
    };
}

public sealed class DeliveryReportRow
{
    [DisplayName("Tahsis no")] public int AllocationId { get; init; }
    [DisplayName("Alıcı kurum")] public string Recipient { get; init; } = "";
    [DisplayName("Ürün")] public string ProductName { get; init; } = "";
    [DisplayName("Miktar")] public decimal Quantity { get; init; }
    [DisplayName("Birim")] public string Unit { get; init; } = "";
    [DisplayName("Gönüllü no")] public int? VolunteerId { get; init; }
    [DisplayName("Gönüllü")] public string VolunteerName { get; init; } = "";
    [DisplayName("Onay zamanı")] public DateTime? ConfirmedAt { get; init; }

    public static DeliveryReportRow From(ConfirmedDeliveryRow row) => new()
    {
        AllocationId = row.AllocationId,
        Recipient = row.RecipientOrganizationName,
        ProductName = row.ProductName,
        Quantity = row.Quantity,
        Unit = DisplayNames.Of(row.Unit),
        VolunteerId = row.VolunteerId,
        VolunteerName = row.VolunteerName ?? "",
        ConfirmedAt = TimeDisplay.ToLocal(row.ConfirmedAt)
    };
}

public sealed class StatusCountRow
{
    [DisplayName("Tahsis durumu")] public string Status { get; init; } = "";
    [DisplayName("Sayı")] public int Count { get; init; }

    public static StatusCountRow From(AllocationStatusCount row) => new() { Status = DisplayNames.Of(row.Status), Count = row.Count };
}

public sealed class UserCountReportRow
{
    [DisplayName("Rol")] public string Role { get; init; } = "";
    [DisplayName("Aktif")] public int Active { get; init; }
    [DisplayName("Pasif")] public int Inactive { get; init; }

    public static UserCountReportRow From(UserCountRow row) => new() { Role = DisplayNames.Of(row.Role), Active = row.Active, Inactive = row.Inactive };
}
