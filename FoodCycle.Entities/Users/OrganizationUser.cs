using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Entities.Users;

/// <summary>
/// Kurumsal kullanıcıların (<see cref="Donor"/> ve <see cref="Recipient"/>) soyut sınıfı. Kurum adı,
/// adres ve konum bilgisini taşır. Konum yalnızca bu sınıfa aittir (DD-10).
/// </summary>
public abstract class OrganizationUser : User
{
    /// <exception cref="ArgumentException">Kurum adı veya adres boşsa.</exception>
    protected OrganizationUser(
        int id,
        string name,
        string email,
        string passwordHash,
        string organizationName,
        string address,
        Location location,
        bool isActive = true)
        : base(id, name, email, passwordHash, isActive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(organizationName);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);

        OrganizationName = organizationName.Trim();
        Address = address.Trim();
        Location = location;
    }

    public string OrganizationName { get; }

    public string Address { get; }

    public Location Location { get; }
}
