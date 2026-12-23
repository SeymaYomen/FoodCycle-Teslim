using System.Collections.Frozen;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Entities.Users;

/// <summary>Bağış yapan kurum (market, fırın, restoran).</summary>
public sealed class Donor : OrganizationUser
{
    private static readonly FrozenSet<Permission> Permissions = new[]
    {
        Permission.CreateDonation,
        Permission.ViewOwnDonations,
        Permission.ViewStatistics
    }.ToFrozenSet();

    public Donor(
        int id,
        string name,
        string email,
        string passwordHash,
        string organizationName,
        string address,
        Location location,
        bool isActive = true)
        : base(id, name, email, passwordHash, organizationName, address, location, isActive)
    {
    }

    public override UserRole Role => UserRole.Donor;

    protected override IReadOnlySet<Permission> GrantedPermissions => Permissions;
}
