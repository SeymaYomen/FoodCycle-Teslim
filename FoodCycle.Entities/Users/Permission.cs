namespace FoodCycle.Entities.Users;

/// <summary>
/// Rol matrisindeki (baseline §4) işlemlerden ve DD-01/DD-02'de Admin'e verilen işlemlerden
/// türetilmiş izinler. Rol–izin eşlemesi: DESIGN_DECISIONS DD-09.
/// </summary>
public enum Permission
{
    CreateDonation,
    ViewOwnDonations,
    CreateNeedRequest,
    ViewOwnNeedRequests,
    AcceptProposal,
    RejectProposal,
    ConfirmDelivery,
    ClaimDeliveryTask,
    ReportPickedUp,
    ReportDroppedOff,
    ManageUsers,
    ViewAllRecords,
    ViewStatistics,
    RunMatching,
    CancelAllocation,

    /// <summary>
    /// Teslimatı olağan dışı kapatma (<c>PickedUp</c>/<c>AwaitingConfirmation</c> → <c>DeliveryFailed</c>); yalnızca
    /// Admin (DD-39). Kurum adına teslim onayı izni değildir (DD-15).
    /// </summary>
    CloseFailedDelivery
}
