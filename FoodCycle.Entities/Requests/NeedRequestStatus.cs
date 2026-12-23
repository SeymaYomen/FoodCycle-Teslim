namespace FoodCycle.Entities.Requests;

/// <summary>
/// İhtiyaç talebinin durumu (DD-14). Talep açık başlar; kapanma koşulunu ve zamanını Business katmanı belirler.
/// </summary>
public enum NeedRequestStatus
{
    Open,
    Closed
}
