using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.DataAccess.Rebuilding;

/// <summary>
/// Kalıcı kayıtlar ile Entities nesneleri arasındaki dönüşümün tek yeri (DD-41). Entities'in <c>Id</c> alanları yalnızca
/// <c>init</c> olduğundan ve durum yalnızca geçiş metotlarıyla değiştiğinden, kayıtlı nesne Entities'in genel API'siyle
/// <b>yeniden oynatılarak</b> kurulur (oluşturucu, durum geçişleri, kayıt metotları); Entities değişmez.
/// </summary>
/// <remarks>
/// <para>
/// Hem sahte depo hem de Faz 4 SQLite depoları bu sınıfı kullanır; Business kullanamaz (mimari test).
/// </para>
/// <para>
/// Kayıt, Entities değişmezleriyle çelişirse (UTC olmayan zaman, tanımsız durum, geçersiz sıra vb.) <see cref="RebuildException"/>
/// fırlatılır; hiçbir değer sessizce dönüştürülmez.
/// </para>
/// </remarks>
public static class EntityRebuilder
{
    // ---------------- Kayıt -> varlık ----------------

    public static User Rebuild(UserRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return Build<User>("Kullanıcı", record.Id, () => record.Role switch
        {
            UserRole.Donor => CreateDonor(record),
            UserRole.Recipient => CreateRecipient(record),
            UserRole.Volunteer => CreateVolunteer(record),
            UserRole.Admin => CreateAdmin(record),
            _ => throw new ArgumentOutOfRangeException(nameof(record), record.Role, "Tanımsız kullanıcı rolü.")
        });
    }

    public static Donation Rebuild(DonationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return Build("Bağış", record.Id, () =>
        {
            var donation = new Donation(record.DonorId, record.CreatedAt) { Id = record.Id };

            foreach (var item in record.Items ?? throw new ArgumentException("Kalem listesi boş (null) olamaz."))
            {
                if (item is null)
                {
                    throw new ArgumentException("Kalem listesi null eleman içeremez.");
                }

                donation.AddItem(RebuildItem(item));
            }

            return donation;
        });
    }

    public static NeedRequest Rebuild(NeedRequestRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return Build("İhtiyaç talebi", record.Id, () =>
        {
            var need = new NeedRequest(record.RecipientId, record.CreatedAt)
            {
                Id = record.Id,
                Category = record.Category,
                ProductName = record.ProductName,
                RequestedQuantity = record.RequestedQuantity,
                Unit = record.Unit,
                Priority = record.Priority,
                RequiredBy = record.RequiredBy,
                AcceptedStorageCondition = record.AcceptedStorageCondition
            };

            switch (record.Status)
            {
                case NeedRequestStatus.Open:
                    break;
                case NeedRequestStatus.Closed:
                    need.Close();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(record), record.Status, "Tanımsız talep durumu.");
            }

            return need;
        });
    }

    public static Allocation Rebuild(AllocationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return Build("Tahsis", record.Id, () =>
        {
            var allocation = new Allocation(
                record.DonationItemId,
                record.NeedRequestId,
                record.Quantity,
                record.CreatedAt,
                record.ReservedUntil)
            { Id = record.Id };

            foreach (var step in PathTo(record.Status))
            {
                step(allocation);
            }

            return allocation;
        });
    }

    public static Delivery Rebuild(DeliveryRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return Build("Teslimat", record.Id, () =>
        {
            if (record.VolunteerId.HasValue != record.AssignedAt.HasValue)
            {
                throw new ArgumentException("Gönüllü ve atama zamanı birlikte dolu veya birlikte boş olmalıdır.");
            }

            var delivery = new Delivery(record.AllocationId) { Id = record.Id };

            if (record.VolunteerId is { } volunteerId)
            {
                delivery.AssignVolunteer(volunteerId, record.AssignedAt!.Value);
            }

            if (record.PickedUpAt is { } pickedUpAt)
            {
                delivery.RecordPickUp(pickedUpAt);
            }

            if (record.DropOffAt is { } dropOffAt)
            {
                delivery.RecordDropOff(dropOffAt);
            }

            if (record.ConfirmedAt is { } confirmedAt)
            {
                delivery.RecordConfirmation(confirmedAt);
            }

            return delivery;
        });
    }

    public static AuditEvent Rebuild(AuditEventRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return Build(
            "Denetim olayı",
            record.Id,
            () => new AuditEvent(
                record.EntityType,
                record.EntityId,
                record.Action,
                record.ActorId,
                record.Timestamp,
                record.Description)
            { Id = record.Id });
    }

    // ---------------- Varlık -> kayıt ----------------

    /// <exception cref="NotSupportedException">Bilinen dört rol dışında bir kullanıcı tipi verilirse.</exception>
    public static UserRecord ToRecord(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return user switch
        {
            OrganizationUser organization => new UserRecord(
                organization.Id, organization.Role, organization.Name, organization.Email, organization.PasswordHash,
                organization.IsActive, organization.OrganizationName, organization.Address,
                organization.Location.X, organization.Location.Y),
            Volunteer or Admin => new UserRecord(
                user.Id, user.Role, user.Name, user.Email, user.PasswordHash, user.IsActive, null, null, null, null),
            _ => throw new NotSupportedException($"Desteklenmeyen kullanıcı tipi: {user.GetType().Name}.")
        };
    }

    public static DonationRecord ToRecord(Donation donation)
    {
        ArgumentNullException.ThrowIfNull(donation);

        return new DonationRecord(
            donation.Id,
            donation.DonorId,
            donation.CreatedAt,
            donation.Items.Select(ToRecord).ToArray());
    }

    public static DonationItemRecord ToRecord(DonationItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return new DonationItemRecord(
            item.Id, item.DonationId, item.Category, item.ProductName, item.TotalQuantity, item.Unit,
            item.ExpiryAt, item.DeliveryDeadline, item.StorageCondition, item.IsShelfStable, item.PackagingInfo);
    }

    public static NeedRequestRecord ToRecord(NeedRequest need)
    {
        ArgumentNullException.ThrowIfNull(need);

        return new NeedRequestRecord(
            need.Id, need.RecipientId, need.CreatedAt, need.Category, need.ProductName, need.RequestedQuantity,
            need.Unit, need.Priority, need.RequiredBy, need.AcceptedStorageCondition, need.Status);
    }

    public static AllocationRecord ToRecord(Allocation allocation)
    {
        ArgumentNullException.ThrowIfNull(allocation);

        return new AllocationRecord(
            allocation.Id, allocation.DonationItemId, allocation.NeedRequestId, allocation.Quantity,
            allocation.CreatedAt, allocation.ReservedUntil, allocation.Status);
    }

    public static DeliveryRecord ToRecord(Delivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        return new DeliveryRecord(
            delivery.Id, delivery.AllocationId, delivery.VolunteerId, delivery.AssignedAt, delivery.PickedUpAt,
            delivery.DropOffAt, delivery.ConfirmedAt);
    }

    public static AuditEventRecord ToRecord(AuditEvent auditEvent)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        return new AuditEventRecord(
            auditEvent.Id, auditEvent.EntityType, auditEvent.EntityId, auditEvent.Action, auditEvent.ActorId,
            auditEvent.Timestamp, auditEvent.Description);
    }

    // ---------------- Ayrıntılar ----------------

    private static T Build<T>(string label, int id, Func<T> build)
    {
        try
        {
            return build();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            throw new RebuildException($"{label} kaydı (Id = {id}) yeniden kurulamadı: {exception.Message}", exception);
        }
    }

    private static DonationItem RebuildItem(DonationItemRecord item) => new()
    {
        Id = item.Id,
        DonationId = item.DonationId,
        Category = item.Category,
        ProductName = item.ProductName,
        TotalQuantity = item.TotalQuantity,
        Unit = item.Unit,
        ExpiryAt = item.ExpiryAt,
        DeliveryDeadline = item.DeliveryDeadline,
        StorageCondition = item.StorageCondition,
        IsShelfStable = item.IsShelfStable,
        PackagingInfo = item.PackagingInfo
    };

    // Durumdan, yalnızca genel geçiş metotlarıyla oluşan yol. Tanımsız durum reddedilir. DeliveryFailed'e
    // PickedUp üzerinden gidilir; AwaitingConfirmation üzerinden gidilse de sonuç durumu aynıdır.
    private static Action<Allocation>[] PathTo(AllocationStatus status) => status switch
    {
        AllocationStatus.Proposed => [],
        AllocationStatus.Accepted => [a => a.Accept()],
        AllocationStatus.Assigned => [a => a.Accept(), a => a.Assign()],
        AllocationStatus.PickedUp => [a => a.Accept(), a => a.Assign(), a => a.MarkPickedUp()],
        AllocationStatus.AwaitingConfirmation =>
            [a => a.Accept(), a => a.Assign(), a => a.MarkPickedUp(), a => a.MarkDroppedOff()],
        AllocationStatus.Delivered =>
            [a => a.Accept(), a => a.Assign(), a => a.MarkPickedUp(), a => a.MarkDroppedOff(), a => a.Confirm()],
        AllocationStatus.Rejected => [a => a.Reject()],
        AllocationStatus.Cancelled => [a => a.Cancel()],
        AllocationStatus.Expired => [a => a.Expire()],
        AllocationStatus.DeliveryFailed => [a => a.Accept(), a => a.Assign(), a => a.MarkPickedUp(), a => a.FailDelivery()],
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Tanımsız tahsis durumu.")
    };

    private static Donor CreateDonor(UserRecord record)
    {
        var (organization, address, location) = RequireOrganization(record);
        return new Donor(record.Id, record.Name, record.Email, record.PasswordHash, organization, address, location, record.IsActive);
    }

    private static Recipient CreateRecipient(UserRecord record)
    {
        var (organization, address, location) = RequireOrganization(record);
        return new Recipient(record.Id, record.Name, record.Email, record.PasswordHash, organization, address, location, record.IsActive);
    }

    private static Volunteer CreateVolunteer(UserRecord record)
    {
        RequireNoOrganization(record);
        return new Volunteer(record.Id, record.Name, record.Email, record.PasswordHash, record.IsActive);
    }

    private static Admin CreateAdmin(UserRecord record)
    {
        RequireNoOrganization(record);
        return new Admin(record.Id, record.Name, record.Email, record.PasswordHash, record.IsActive);
    }

    private static (string Organization, string Address, Location Location) RequireOrganization(UserRecord record)
    {
        if (record.OrganizationName is null || record.Address is null || record.LocationX is null || record.LocationY is null)
        {
            throw new ArgumentException($"{record.Role} rolü için kurum adı, adres ve konum zorunludur.");
        }

        return (record.OrganizationName, record.Address, new Location(record.LocationX.Value, record.LocationY.Value));
    }

    private static void RequireNoOrganization(UserRecord record)
    {
        if (record.OrganizationName is not null || record.Address is not null
            || record.LocationX is not null || record.LocationY is not null)
        {
            throw new ArgumentException($"{record.Role} rolü kurum alanı taşıyamaz.");
        }
    }
}
