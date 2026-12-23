using FoodCycle.Entities.Users;

namespace FoodCycle.Business.Authentication;

/// <summary>
/// Başarılı girişten sonra Business'ın döndürdüğü, değiştirilemez kullanıcı özeti (FR-01, DD-43). <c>User</c> nesnesini,
/// parolayı veya <c>PasswordHash</c> değerini içermez; oturum veya anahtar taşımaz.
/// </summary>
/// <param name="UserId">Kalıcı kullanıcı kimliği; sonraki işlemlerde <c>actorId</c> olarak kullanılır.</param>
/// <param name="Permissions">
/// Girişte <c>User.CanPerform</c> ile hesaplanan izin kümesi (değiştirilemez). Yalnızca arayüzde yetkili menüleri
/// göstermeye yardım eder; yetki, her iş işleminde aktör repository'den yeniden yüklenerek yeniden denetlenir (FR-02).
/// </param>
public sealed record AuthenticatedUser(
    int UserId,
    string Name,
    string Email,
    UserRole Role,
    IReadOnlySet<Permission> Permissions);
