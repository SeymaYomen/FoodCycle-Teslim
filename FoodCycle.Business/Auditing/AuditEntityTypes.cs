namespace FoodCycle.Business.Auditing;

/// <summary>
/// <c>AuditEvent.EntityType</c> için sabit varlık türü adları (DD-38, DD-41 madde 8). Liste kapalıdır; yeni tür eklemek bir
/// tasarım kararı gerektirir.
/// </summary>
public static class AuditEntityTypes
{
    public const string User = "User";
    public const string Donation = "Donation";
    public const string NeedRequest = "NeedRequest";
    public const string Allocation = "Allocation";
    public const string Delivery = "Delivery";

    /// <summary>Tanımlı bütün varlık türleri (DD-41 sırasıyla).</summary>
    public static IReadOnlyList<string> All { get; } = [User, Donation, NeedRequest, Allocation, Delivery];

    /// <summary>Verilen metin tanımlı bir varlık türü mü (büyük/küçük harf duyarlı, kırpmasız)?</summary>
    public static bool IsDefined(string? entityType) =>
        entityType is not null && All.Contains(entityType, StringComparer.Ordinal);
}
