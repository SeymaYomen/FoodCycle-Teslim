namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Bir iş işleminin tek transaction sınırı ve repository'lerin erişim noktası (DD-41).
/// </summary>
/// <remarks>
/// <para>
/// Bir iş işlemi bir iş birimidir: tüm yazımlar yapıldıktan sonra tek <see cref="Commit"/> çağrılır.
/// <see cref="Commit"/> çağrılmadan <see cref="IDisposable.Dispose"/> edilen iş birimi yazımların tümünü geri alır.
/// </para>
/// <para>
/// Sözleşme: <see cref="UnitOfWorkMode.Read"/> modunda yazma ve <see cref="Commit"/> <see cref="InvalidOperationException"/>
/// üretir; ikinci <see cref="Commit"/> da öyle. <see cref="Commit"/> veya <see cref="IDisposable.Dispose"/> sonrasında
/// repository kullanımı <see cref="ObjectDisposedException"/> veya <see cref="InvalidOperationException"/> üretir.
/// Commit edilmemiş değişiklikler başka iş birimlerine görünmez.
/// </para>
/// </remarks>
public interface IUnitOfWork : IDisposable
{
    /// <summary>Bu iş biriminin açıldığı mod.</summary>
    UnitOfWorkMode Mode { get; }

    IUserRepository Users { get; }

    IDonationRepository Donations { get; }

    INeedRequestRepository NeedRequests { get; }

    IAllocationRepository Allocations { get; }

    IDeliveryRepository Deliveries { get; }

    IAuditEventRepository AuditEvents { get; }

    /// <summary>
    /// Yapılan tüm yazımları kalıcılaştırır. Yalnızca <see cref="UnitOfWorkMode.Write"/> modunda ve bir kez çağrılabilir.
    /// <c>Commit</c> hata verirse iş birimi atılmış sayılır: hiçbir değişiklik kalıcı olmaz, yazma kilidi bırakılır ve
    /// yeniden <c>Commit</c> edilemez.
    /// </summary>
    /// <exception cref="InvalidOperationException">Okuma modunda, ikinci kez veya atılmış iş biriminde çağrılırsa.</exception>
    void Commit();
}
