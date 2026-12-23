using System.Collections.Frozen;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Entities.Users;

/// <summary>İhtiyaç talebi açan ve gelen önerileri kabul/ret eden yardım kuruluşu.</summary>
public sealed class Recipient : OrganizationUser
{
    private static readonly FrozenSet<Permission> Permissions = new[]
    {
        Permission.CreateNeedRequest,
        Permission.ViewOwnNeedRequests,
        Permission.AcceptProposal,
        Permission.RejectProposal,
        Permission.ConfirmDelivery,
        Permission.ViewStatistics
    }.ToFrozenSet();

    public Recipient(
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

    public override UserRole Role => UserRole.Recipient;

    protected override IReadOnlySet<Permission> GrantedPermissions => Permissions;
}
