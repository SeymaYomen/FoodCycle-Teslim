using System.ComponentModel;
using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Business.UserManagement;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Requests;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Rows;

/// <summary>
/// Tablolarda gösterilen satırlar. Business görünüm kayıtlarını yalnızca biçimlendirir (Türkçe ad, yerel saat); miktar veya durum hesaplamaz.
/// Sütun başlıkları <see cref="DisplayNameAttribute"/>, gizli alanlar <see cref="BrowsableAttribute"/> ile verilir.
/// </summary>
public sealed class UserRow : IStatusRow
{
    [DisplayName("No")] public int Id { get; init; }
    [DisplayName("Ad")] public string Name { get; init; } = "";
    [DisplayName("E-posta")] public string Email { get; init; } = "";
    [DisplayName("Rol")] public string Role { get; init; } = "";
    [DisplayName("Durum")] public string State { get; init; } = "";
    [Browsable(false)] public bool IsActive { get; init; }
    [Browsable(false)] public StatusTone Tone { get; init; }

    public static UserRow From(UserSummary user) => new()
    {
        Tone = StatusTones.OfActive(user.IsActive),
        Id = user.Id,
        Name = user.Name,
        Email = user.Email,
        Role = DisplayNames.Of(user.Role),
        State = user.IsActive ? "Aktif" : "Pasif",
        IsActive = user.IsActive
    };
}

public sealed class DonationRow : IStatusRow
{
    [DisplayName("Bağış no")] public int Id { get; init; }
    [DisplayName("Bağışçı no")] public int DonorId { get; init; }
    [DisplayName("Oluşturma")] public DateTime CreatedAt { get; init; }
    [DisplayName("Durum")] public string Status { get; init; } = "";
    [DisplayName("Kalem sayısı")] public int ItemCount { get; init; }
    [DisplayName("Ürünler")] public string ProductNames { get; init; } = "";
    [Browsable(false)] public IReadOnlyList<DonationItemRow> Items { get; init; } = [];
    [Browsable(false)] public StatusTone Tone { get; init; }
    [Browsable(false)] public DonationDisplayStatus DisplayStatus { get; init; }

    public static DonationRow From(DonationView donation) => new()
    {
        Tone = StatusTones.Of(donation.DisplayStatus),
        DisplayStatus = donation.DisplayStatus,
        Id = donation.Id,
        DonorId = donation.DonorId,
        CreatedAt = TimeDisplay.ToLocal(donation.CreatedAt),
        Status = DisplayNames.Of(donation.DisplayStatus),
        ItemCount = donation.Items.Count,
        ProductNames = string.Join(", ", donation.Items.Select(item => item.ProductName)),
        Items = donation.Items.Select(DonationItemRow.From).ToList()
    };
}

public sealed class DonationItemRow
{
    [DisplayName("Kalem no")] public int Id { get; init; }
    [DisplayName("Kategori")] public string Category { get; init; } = "";
    [DisplayName("Ürün")] public string ProductName { get; init; } = "";
    [DisplayName("Toplam")] public decimal Total { get; init; }
    [DisplayName("Birim")] public string Unit { get; init; } = "";
    [DisplayName("Kullanılabilir")] public decimal Available { get; init; }
    [DisplayName("Rezerve")] public decimal Active { get; init; }
    [DisplayName("Teslim edilen (onaylı)")] public decimal Delivered { get; init; }
    [DisplayName("Teslim başarısız")] public decimal DeliveryFailed { get; init; }
    [DisplayName("Son kullanma")] public DateTime? ExpiryAt { get; init; }
    [DisplayName("Teslim son tarihi")] public DateTime? DeliveryDeadline { get; init; }
    [DisplayName("Saklama (beyan)")] public string Storage { get; init; } = "";
    [DisplayName("Raf ömürlü / kapalı ambalaj (beyan)")] public bool IsShelfStable { get; init; }
    [DisplayName("Ambalaj")] public string? Packaging { get; init; }
    [DisplayName("Tahsisler")] public string Allocations { get; init; } = "";

    public static DonationItemRow From(DonationItemView item) => new()
    {
        Id = item.Id,
        Category = DisplayNames.Of(item.Category),
        ProductName = item.ProductName,
        Total = item.TotalQuantity,
        Unit = DisplayNames.Of(item.Unit),
        Available = item.AvailableQuantity,
        Active = item.Quantities.Active,
        Delivered = item.Quantities.Delivered,
        DeliveryFailed = item.Quantities.DeliveryFailed,
        ExpiryAt = TimeDisplay.ToLocal(item.ExpiryAt),
        DeliveryDeadline = TimeDisplay.ToLocal(item.DeliveryDeadline),
        Storage = DisplayNames.Of(item.StorageCondition),
        IsShelfStable = item.IsShelfStable,
        Packaging = item.PackagingInfo,
        Allocations = AllocationLineText.Of(item.Allocations)
    };
}

public sealed class NeedRow : IStatusRow
{
    [DisplayName("Talep no")] public int Id { get; init; }
    [DisplayName("Kurum no")] public int RecipientId { get; init; }
    [DisplayName("Oluşturma")] public DateTime CreatedAt { get; init; }
    [DisplayName("Kategori")] public string Category { get; init; } = "";
    [DisplayName("Ürün")] public string ProductName { get; init; } = "";
    [DisplayName("İstenen")] public decimal Requested { get; init; }
    [DisplayName("Birim")] public string Unit { get; init; } = "";
    [DisplayName("Öncelik")] public string Priority { get; init; } = "";
    [DisplayName("Gerekli tarih")] public DateTime RequiredBy { get; init; }
    [DisplayName("Kabul edilen saklama")] public string Storage { get; init; } = "";
    [DisplayName("Durum")] public string Status { get; init; } = "";
    [DisplayName("Rezerve")] public decimal Active { get; init; }
    [DisplayName("Teslim edilen (onaylı)")] public decimal Delivered { get; init; }
    [DisplayName("Teslim başarısız")] public decimal DeliveryFailed { get; init; }
    [DisplayName("Karşılanmamış")] public decimal Unmet { get; init; }
    [DisplayName("Açık kapasite")] public decimal OpenCapacity { get; init; }
    [DisplayName("Tahsisler")] public string Allocations { get; init; } = "";
    [Browsable(false)] public StatusTone Tone { get; init; }
    [Browsable(false)] public NeedRequestStatus NeedStatus { get; init; }

    public static NeedRow From(NeedRequestView need) => new()
    {
        Tone = StatusTones.Of(need.Status),
        NeedStatus = need.Status,
        Id = need.Id,
        RecipientId = need.RecipientId,
        CreatedAt = TimeDisplay.ToLocal(need.CreatedAt),
        Category = DisplayNames.Of(need.Category),
        ProductName = need.ProductName,
        Requested = need.RequestedQuantity,
        Unit = DisplayNames.Of(need.Unit),
        Priority = DisplayNames.Of(need.Priority),
        RequiredBy = TimeDisplay.ToLocal(need.RequiredBy),
        Storage = DisplayNames.Of(need.AcceptedStorageCondition),
        Status = DisplayNames.Of(need.Status),
        Active = need.Quantities.Active,
        Delivered = need.Quantities.Delivered,
        DeliveryFailed = need.Quantities.DeliveryFailed,
        Unmet = need.UnmetQuantity,
        OpenCapacity = need.OpenCapacity,
        Allocations = AllocationLineText.Of(need.Allocations)
    };
}

public sealed class AllocationRow : IStatusRow
{
    public const string OverdueText = "Süresi doldu, işlenmedi";
    public const string ProblemText = "Sorun kaydı var";

    [DisplayName("Tahsis no")] public int Id { get; init; }
    [DisplayName("Durum")] public string StatusText { get; init; } = "";
    [DisplayName("Uyarı")] public string OverdueWarning { get; init; } = "";
    [DisplayName("Ürün")] public string ProductName { get; init; } = "";
    [DisplayName("Kategori")] public string Category { get; init; } = "";
    [DisplayName("Miktar")] public decimal Quantity { get; init; }
    [DisplayName("Birim")] public string Unit { get; init; } = "";
    [DisplayName("Bağışçı kurum")] public string DonorOrganization { get; init; } = "";
    [DisplayName("Alıcı kurum")] public string RecipientOrganization { get; init; } = "";
    [DisplayName("Öncelik")] public string Priority { get; init; } = "";
    [DisplayName("Mesafe (X/Y)")] public double Distance { get; init; }
    [DisplayName("Rezervasyon sonu")] public DateTime ReservedUntil { get; init; }
    [DisplayName("Etkin son tarih")] public DateTime EffectiveDeadline { get; init; }
    [DisplayName("Gönüllü no")] public int? VolunteerId { get; init; }
    [DisplayName("Atanma")] public DateTime? AssignedAt { get; init; }
    [DisplayName("Teslim alma")] public DateTime? PickedUpAt { get; init; }
    [DisplayName("Bırakma")] public DateTime? DroppedOffAt { get; init; }
    [DisplayName("Onay")] public DateTime? ConfirmedAt { get; init; }
    [DisplayName("Alış adresi")] public string? PickupAddress { get; init; }
    [DisplayName("Teslim adresi")] public string? DropOffAddress { get; init; }
    [DisplayName("Kalem no")] public int DonationItemId { get; init; }
    [DisplayName("Talep no")] public int NeedRequestId { get; init; }
    [Browsable(false)] public AllocationStatus Status { get; init; }
    [Browsable(false)] public bool IsOverdueUnprocessed { get; init; }
    [Browsable(false)] public bool HasProblemReport { get; init; }
    [Browsable(false)] public DateTime CreatedAt { get; init; }
    [Browsable(false)] public DateTime? AcceptedAt { get; init; }
    [Browsable(false)] public DateTime? EndedAt { get; init; }
    [Browsable(false)] public DateTime NeedCreatedAt { get; init; }
    [Browsable(false)] public StatusTone Tone => StatusTones.Of(Status);

    public static AllocationRow From(AllocationView allocation) => new()
    {
        HasProblemReport = allocation.HasProblemReport,
        CreatedAt = TimeDisplay.ToLocal(allocation.CreatedAt),
        AcceptedAt = TimeDisplay.ToLocal(allocation.AcceptedAt),
        EndedAt = TimeDisplay.ToLocal(allocation.EndedAt),
        NeedCreatedAt = TimeDisplay.ToLocal(allocation.NeedCreatedAt),
        Id = allocation.Id,
        Status = allocation.Status,
        StatusText = DisplayNames.Of(allocation.Status),
        IsOverdueUnprocessed = allocation.IsOverdueUnprocessed,
        OverdueWarning = allocation.IsOverdueUnprocessed ? OverdueText : allocation.HasProblemReport && allocation.Status is AllocationStatus.PickedUp or AllocationStatus.AwaitingConfirmation ? ProblemText : "",
        ProductName = allocation.ProductName,
        Category = DisplayNames.Of(allocation.Category),
        Quantity = allocation.Quantity,
        Unit = DisplayNames.Of(allocation.Unit),
        DonorOrganization = allocation.DonorOrganizationName,
        RecipientOrganization = allocation.RecipientOrganizationName,
        Priority = DisplayNames.Of(allocation.Priority),
        Distance = allocation.Distance,
        ReservedUntil = TimeDisplay.ToLocal(allocation.ReservedUntil),
        EffectiveDeadline = TimeDisplay.ToLocal(allocation.EffectiveDeadline),
        VolunteerId = allocation.VolunteerId,
        AssignedAt = TimeDisplay.ToLocal(allocation.AssignedAt),
        PickedUpAt = TimeDisplay.ToLocal(allocation.PickedUpAt),
        DroppedOffAt = TimeDisplay.ToLocal(allocation.DroppedOffAt),
        ConfirmedAt = TimeDisplay.ToLocal(allocation.ConfirmedAt),
        PickupAddress = allocation.PickupAddress,
        DropOffAddress = allocation.DropOffAddress,
        DonationItemId = allocation.DonationItemId,
        NeedRequestId = allocation.NeedRequestId
    };
}

/// <summary>
/// Bağış kalemi ve talep satırlarındaki "Tahsisler" sütununun metni. Her tahsis kendi durumuyla ve Business'ın verdiği işaretlerle yazılır;
/// süre veya durum burada hesaplanmaz (FR-07, AT-25).
/// </summary>
public static class AllocationLineText
{
    public const string OverdueMark = "süresi doldu, işlenmedi";
    public const string InDeliveryText = "teslimatta, onay bekleniyor";
    public const string ProblemText = "sorun kaydı var";

    public static string Of(IReadOnlyList<AllocationLine> lines) =>
        string.Join("; ", lines.Select(Line));

    private static string Line(AllocationLine line)
    {
        var marks = new List<string>(3);
        if (line.IsOverdueUnprocessed)
        {
            marks.Add(OverdueMark);
        }

        if (line.IsInDelivery)
        {
            marks.Add(InDeliveryText);
        }

        if (line.HasProblemReport)
        {
            marks.Add(ProblemText);
        }

        var text = $"#{line.AllocationId} {DisplayNames.Of(line.Status)} {line.Quantity:0.##}";
        return marks.Count == 0 ? text : $"{text} ({string.Join(", ", marks)})";
    }
}

public sealed class AuditRow
{
    [DisplayName("Kayıt no")] public int Id { get; init; }
    [DisplayName("Zaman")] public DateTime Timestamp { get; init; }
    [DisplayName("Kayıt türü")] public string EntityType { get; init; } = "";
    [DisplayName("İlgili kayıt no")] public int EntityId { get; init; }
    [DisplayName("İşlem")] public string Action { get; init; } = "";
    [DisplayName("Yapan")] public string Actor { get; init; } = "";
    [DisplayName("Açıklama")] public string Description { get; init; } = "";

    public static AuditRow From(AuditEventView audit) => new()
    {
        Id = audit.Id,
        Timestamp = TimeDisplay.ToLocal(audit.Timestamp),
        EntityType = DisplayNames.AuditEntity(audit.EntityType),
        EntityId = audit.EntityId,
        Action = DisplayNames.AuditAction(audit.Action),
        Actor = audit.ActorName is null ? $"#{audit.ActorId}" : $"{audit.ActorName} (#{audit.ActorId})",
        Description = audit.Description
    };
}

public sealed class ProposalRow
{
    [DisplayName("Tahsis no")] public int AllocationId { get; init; }
    [DisplayName("Ürün")] public string ProductName { get; init; } = "";
    [DisplayName("Bağışçı kurum")] public string DonorOrganization { get; init; } = "";
    [DisplayName("Alıcı kurum")] public string RecipientOrganization { get; init; } = "";
    [DisplayName("Kalem no")] public int DonationItemId { get; init; }
    [DisplayName("Talep no")] public int NeedRequestId { get; init; }
    [DisplayName("Önerilen miktar")] public decimal Quantity { get; init; }
    [DisplayName("Birim")] public string Unit { get; init; } = "";
    [DisplayName("Öncelik")] public string Priority { get; init; } = "";
    [DisplayName("Mesafe (X/Y)")] public double Distance { get; init; }
    [DisplayName("Talep zamanı")] public DateTime NeedCreatedAt { get; init; }
    [DisplayName("Rezervasyon sonu")] public DateTime ReservedUntil { get; init; }
    [DisplayName("Sıralama gerekçesi")] public string Reason { get; init; } = "";
    [Browsable(false)] public DateTime? EffectiveDeadline { get; init; }
}
