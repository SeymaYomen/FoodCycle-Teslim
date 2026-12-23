namespace FoodCycle.DataAccess.Rebuilding;

/// <summary>
/// Bir kayıttan Entities nesnesi yeniden kurulamadığında fırlatılır (DD-41): kayıt bozuk veya Entities değişmezleriyle
/// çelişkilidir (ör. UTC olmayan zaman, tanımsız durum, gönüllüsüz teslim alma). Asıl neden <see cref="Exception.InnerException"/>
/// içindedir.
/// </summary>
public sealed class RebuildException : Exception
{
    public RebuildException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
