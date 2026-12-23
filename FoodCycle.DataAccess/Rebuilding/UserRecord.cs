using FoodCycle.Entities.Users;

namespace FoodCycle.DataAccess.Rebuilding;

/// <summary>
/// Bir kullanıcının depolamadan bağımsız kaydı (DD-41). Kurum alanları yalnızca <see cref="UserRole.Donor"/> ve
/// <see cref="UserRole.Recipient"/> için dolu, diğer roller için <c>null</c> olmalıdır.
/// </summary>
public sealed record UserRecord(
    int Id,
    UserRole Role,
    string Name,
    string Email,
    string PasswordHash,
    bool IsActive,
    string? OrganizationName,
    string? Address,
    double? LocationX,
    double? LocationY);
