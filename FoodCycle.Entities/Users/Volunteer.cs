using System.Collections.Frozen;

namespace FoodCycle.Entities.Users;

/// <summary>Teslimat görevlerini üstlenen gönüllü. Kurum değildir; konumu yoktur (DD-10).</summary>
public sealed class Volunteer : User
{
    private static readonly FrozenSet<Permission> Permissions = new[]
    {
        Permission.ClaimDeliveryTask,
        Permission.ReportPickedUp,
        Permission.ReportDroppedOff,
        Permission.ViewStatistics
    }.ToFrozenSet();

    public Volunteer(int id, string name, string email, string passwordHash, bool isActive = true)
        : base(id, name, email, passwordHash, isActive)
    {
    }

    public override UserRole Role => UserRole.Volunteer;

    protected override IReadOnlySet<Permission> GrantedPermissions => Permissions;
}
