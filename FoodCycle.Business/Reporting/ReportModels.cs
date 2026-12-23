using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;

namespace FoodCycle.Business.Reporting;

/// <summary>Raporun kapsamı: aktörün rolünden ve izinlerinden çıkarılır, istemci seçemez (FR-26, BR-15).</summary>
public enum ReportScope
{
    /// <summary>Admin (<c>ViewAllRecords</c>): bütün kayıtlar.</summary>
    All,

    /// <summary>Bağışçı: yalnızca kendi bağışları ve bu bağışların tahsisleri.</summary>
    OwnDonations,

    /// <summary>Alıcı kurum: yalnızca kendi talepleri ve bu taleplerin tahsisleri.</summary>
    OwnNeedRequests,

    /// <summary>Gönüllü: yalnızca kendisine atanmış teslimat görevleri.</summary>
    OwnDeliveries
}

/// <summary>
/// Raporun tarih aralığı: <c>[FromUtc, ToUtc)</c>; iki uç da isteğe bağlıdır. Bağışlar bağışın, talepler talebin, tahsisler tahsisin oluşturulma
/// zamanına göre süzülür. Miktarlar raporun üretildiği andaki güncel durumu gösterir; geçmiş bir anın görüntüsü değildir.
/// </summary>
public sealed record ReportPeriod(DateTime? FromUtc = null, DateTime? ToUtc = null)
{
    /// <summary>Sınırsız aralık.</summary>
    public static ReportPeriod All { get; } = new();

    internal bool Contains(DateTime instantUtc) =>
        (FromUtc is not { } from || instantUtc >= from) && (ToUtc is not { } to || instantUtc < to);
}

/// <summary>
/// Ürün bazında stok özeti (DD-39): aynı kategori, normalize edilmiş ürün adı ve birim bir satırdır; farklı birimler toplanmaz.
/// <c>Available = Donated − ActiveReserved − Delivered − DeliveryFailed</c> (<see cref="Accounting.QuantityLedger"/>).
/// </summary>
public sealed record ProductTotalsRow(
    FoodCategory Category,
    string ProductName,
    Unit Unit,
    int ItemCount,
    decimal Donated,
    decimal ActiveReserved,
    decimal Delivered,
    decimal DeliveryFailed,
    decimal Available);

/// <summary>
/// Talep bazında karşılanma (DD-39): <c>Unmet = Requested − Delivered</c>, <c>OpenCapacity = Unmet − ActiveReserved</c>. Teslim edilemeyen
/// miktar (<c>DeliveryFailed</c>) karşılanmış sayılmaz ve ayrı gösterilir.
/// </summary>
public sealed record NeedReportRow(
    int NeedRequestId,
    int RecipientId,
    string RecipientOrganizationName,
    FoodCategory Category,
    string ProductName,
    Unit Unit,
    Priority Priority,
    DateTime CreatedAt,
    NeedRequestStatus Status,
    decimal Requested,
    decimal Delivered,
    decimal DeliveryFailed,
    decimal ActiveReserved,
    decimal Unmet,
    decimal OpenCapacity);

/// <summary>Kurum onaylı teslimat (<c>Delivered</c>). Gönüllü adı yalnızca Admin ve gönüllünün kendisi için doludur; adres ve e-posta yoktur.</summary>
public sealed record ConfirmedDeliveryRow(
    int AllocationId,
    int RecipientId,
    string RecipientOrganizationName,
    FoodCategory Category,
    string ProductName,
    decimal Quantity,
    Unit Unit,
    int? VolunteerId,
    string? VolunteerName,
    DateTime? ConfirmedAt);

/// <summary>Bir durumdaki tahsis sayısı.</summary>
public sealed record AllocationStatusCount(AllocationStatus Status, int Count);

/// <summary>Bir roldeki aktif ve pasif hesap sayısı (yalnızca Admin raporunda; kişisel bilgi içermez).</summary>
public sealed record UserCountRow(UserRole Role, int Active, int Inactive);

/// <summary>
/// Rol kapsamlı, salt okunur rapor (F3-9, FR-26, AT-28, AT-39 (a), DD-50). Kişisel iletişim bilgisi (adres, e-posta) içermez.
/// </summary>
/// <param name="AwaitingConfirmationCount">Kurum onayı bekleyen tahsis sayısı (<c>AwaitingConfirmation</c>); teslim edilmiş sayılmaz.</param>
/// <param name="DeliveryFailedCount">Başarısız teslimat olarak kapatılmış tahsis sayısı (<c>DeliveryFailed</c>).</param>
/// <param name="OverdueUnprocessedCount">Süresi dolmuş ama henüz <c>Expired</c> yapılmamış tahsis sayısı ("süresi doldu, işlenmedi"; AT-25).</param>
/// <param name="VolunteerTaskCount">Gönüllü raporunda gönüllünün kendisine atanmış teslimat sayısı; diğer kapsamlarda <c>null</c>.</param>
/// <param name="UserCounts">Yalnızca Admin raporunda doludur.</param>
public sealed record ActivityReport(
    ReportScope Scope,
    DateTime GeneratedAtUtc,
    ReportPeriod Period,
    int DonationCount,
    IReadOnlyList<ProductTotalsRow> Products,
    IReadOnlyList<NeedReportRow> Needs,
    IReadOnlyList<AllocationStatusCount> AllocationsByStatus,
    IReadOnlyList<ConfirmedDeliveryRow> ConfirmedDeliveries,
    int AwaitingConfirmationCount,
    int DeliveryFailedCount,
    int OverdueUnprocessedCount,
    int? VolunteerTaskCount,
    IReadOnlyList<UserCountRow> UserCounts);
