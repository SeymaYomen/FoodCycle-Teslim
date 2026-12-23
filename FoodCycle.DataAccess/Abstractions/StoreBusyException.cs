namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Yazma kilidi (veya veri deposu) zamanında alınamadığında fırlatılır (DD-26, DD-41). Business bu hatayı kullanıcıya
/// anlaşılır, yeniden denenebilir bir mesaja çevirir; hiçbir kayıt yazılmamıştır.
/// </summary>
public sealed class StoreBusyException : Exception
{
    public StoreBusyException(string message)
        : base(message)
    {
    }

    public StoreBusyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
