using FoodCycle.Entities.Users;

namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Üretim veri tabanının ilk kurulumu (Faz 5, DD-47): kullanıcı tablosu boşken ilk hesabın eklenmesi. <see cref="IUserRepository"/>'ye genel bir
/// <c>Add</c> eklenmemiştir; bu soyutlama yalnızca "hiç kullanıcı yokken tek hesap ekle" işlemini sunar.
/// </summary>
/// <remarks>
/// Uygulama, boşluk denetimini ve eklemeyi tek yazma transaction'ında yapmalıdır (DD-26): eş zamanlı iki kurulumdan yalnızca biri hesap
/// ekleyebilir. Parola özeti çağıran tarafından üretilir.
/// </remarks>
public interface IInitialSetupStore
{
    /// <summary>Veri tabanı üretim türündeyse <c>true</c>. İlk kurulum yalnızca üretim veri tabanında yapılır; demo hesapları ayrıdır.</summary>
    bool IsProductionDatabase { get; }

    /// <summary>
    /// Kullanıcı tablosu boşsa <paramref name="user"/>'ı ekler ve <c>true</c> döner; en az bir kullanıcı varsa hiçbir şey yazmadan <c>false</c>
    /// döner.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="user"/> null ise.</exception>
    /// <exception cref="InvalidOperationException">Veri tabanı üretim türünde değilse.</exception>
    /// <exception cref="StoreBusyException">Yazma kilidi alınamazsa.</exception>
    bool TryAddFirstUser(User user);
}
