namespace FoodCycle.Business.Auditing;

/// <summary>
/// <c>AuditEvent.Action</c> için sabit eylem adları (DD-38, DD-41 madde 8). Liste kapalıdır: yeni eylem eklemek bir tasarım
/// kararı gerektirir. Servisler bu sabitleri kullanır; düz metin yazmaz.
/// </summary>
public static class AuditActions
{
    public const string Create = "Create";
    public const string Propose = "Propose";
    public const string Accept = "Accept";
    public const string Reject = "Reject";
    public const string Assign = "Assign";
    public const string PickUp = "PickUp";
    public const string DropOff = "DropOff";
    public const string Confirm = "Confirm";
    public const string Cancel = "Cancel";
    public const string Expire = "Expire";
    public const string CloseFailedDelivery = "CloseFailedDelivery";
    public const string ReportDeliveryProblem = "ReportDeliveryProblem";
    public const string CloseNeedRequest = "CloseNeedRequest";
    public const string Activate = "Activate";
    public const string Deactivate = "Deactivate";

    /// <summary>Tanımlı bütün eylemler (DD-41 sırasıyla).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Create, Propose, Accept, Reject, Assign, PickUp, DropOff, Confirm, Cancel, Expire,
        CloseFailedDelivery, ReportDeliveryProblem, CloseNeedRequest, Activate, Deactivate
    ];

    /// <summary>Verilen metin tanımlı bir eylem mi (büyük/küçük harf duyarlı, kırpmasız)?</summary>
    public static bool IsDefined(string? action) =>
        action is not null && All.Contains(action, StringComparer.Ordinal);
}
