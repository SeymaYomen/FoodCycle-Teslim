namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// İş işlemi sınırını (<see cref="IUnitOfWork"/>) açan fabrika (DD-41). Transaction sınırını Business belirler;
/// transaction'ın nasıl açılıp kilidin nasıl yönetildiği DataAccess uygulamasına aittir.
/// </summary>
public interface IUnitOfWorkFactory
{
    /// <summary>
    /// Yeni bir iş birimi açar. <see cref="UnitOfWorkMode.Write"/> modunda, hiçbir veri okunmadan önce yazma kilidi alınır.
    /// </summary>
    /// <exception cref="StoreBusyException">Yazma kilidi alınamazsa; hiçbir kayıt yazılmamıştır.</exception>
    IUnitOfWork Begin(UnitOfWorkMode mode);
}
