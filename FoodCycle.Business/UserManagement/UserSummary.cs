using FoodCycle.Entities.Users;

namespace FoodCycle.Business.UserManagement;

/// <summary>
/// Kullanıcı yönetimi listesindeki değiştirilemez satır (FR-04, DD-43 P-15). <c>User</c> nesnesini, parolayı veya
/// <c>PasswordHash</c> değerini içermez.
/// </summary>
public sealed record UserSummary(
    int Id,
    string Name,
    string Email,
    UserRole Role,
    bool IsActive);
