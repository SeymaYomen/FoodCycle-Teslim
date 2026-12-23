using FoodCycle.Entities.Users;

namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Demo kullanıcılarının veri deposuna eklenmesi (Faz 4, P-17). <see cref="IUserRepository"/> bilerek <c>Add</c> içermez (halka açık
/// kayıt yoktur, FR-01); bu arayüz yalnızca <b>demo veri tabanına</b> açıkça istenen, idempotent kullanıcı eklemesi içindir ve mevcut
/// repository sözleşmelerini değiştirmez. Üretim veri tabanında kullanılamaz.
/// </summary>
public interface IUserSeeder
{
    /// <summary>Veri tabanı demo veri tabanıysa <c>true</c>; üretim veri tabanında eklemeye izin verilmez.</summary>
    bool IsDemoDatabase { get; }

    /// <summary>
    /// E-postası (büyük/küçük harfe duyarsız, P-14) zaten kayıtlı olmayan kullanıcıları tek transaction'da ekler; kayıtlı olanları
    /// atlar, hiçbir kaydı değiştirmez. Kullanıcıların <c>Id</c> değerleri pozitif ve kullanılmamış olmalıdır. Bir hata olursa hiçbir
    /// kullanıcı eklenmez.
    /// </summary>
    /// <returns>Eklenen kullanıcı sayısı; atlananlar <c>users.Count</c> ile bu değerin farkıdır.</returns>
    /// <exception cref="InvalidOperationException">Veri tabanı demo veri tabanı değilse.</exception>
    /// <exception cref="StoreBusyException">Yazma kilidi zamanında alınamazsa.</exception>
    int SeedUsersIfMissing(IReadOnlyList<User> users);
}
