namespace FoodCycle.DataAccess.Rebuilding;

/// <summary>
/// Bir teslimatın depolamadan bağımsız kaydı (DD-41). Zamanlar yalnızca <c>Delivery</c>'nin kayıt sırasına uygun
/// doludur: atama, teslim alma, bırakma, onay.
/// </summary>
public sealed record DeliveryRecord(
    int Id,
    int AllocationId,
    int? VolunteerId,
    DateTime? AssignedAt,
    DateTime? PickedUpAt,
    DateTime? DropOffAt,
    DateTime? ConfirmedAt);
