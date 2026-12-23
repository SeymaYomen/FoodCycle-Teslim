using System.Collections.Frozen;

namespace FoodCycle.Entities.Users;

/// <summary>
/// Yönetici. Yalnızca açıkça tanımlanmış izinlere sahiptir; sınırsız yetkili değildir ve kurum adına
/// öneri kabul/ret veya teslim onayı yapamaz (DD-09, DD-15).
/// </summary>
public sealed class Admin : User
{
    private static readonly FrozenSet<Permission> Permissions = new[]
    {
        Permission.ManageUsers,
        Permission.ViewAllRecords,
        Permission.RunMatching,
        Permission.CancelAllocation,
        Permission.CloseFailedDelivery,
        Permission.ViewStatistics
    }.ToFrozenSet();

    public Admin(int id, string name, string email, string passwordHash, bool isActive = true)
        : base(id, name, email, passwordHash, isActive)
    {
    }

    public override UserRole Role => UserRole.Admin;

    protected override IReadOnlySet<Permission> GrantedPermissions => Permissions;
}
