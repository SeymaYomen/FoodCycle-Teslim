using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Tests.Support;

/// <summary>Testlerde kullanılan geçerli örnek Entities nesneleri. Kimlik 0, henüz kaydedilmemiş anlamındadır.</summary>
internal static class TestData
{
    public static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    public static Donor NewDonor(int id = 1, bool isActive = true) =>
        new(id, "Fırın Yetkilisi", $"donor{id}@example.com", "hash-donor", "Güneş Fırını", "Çarşı Mah. 1", new Location(1.5, 2.5), isActive);

    public static Recipient NewRecipient(int id = 2, bool isActive = true) =>
        new(id, "Aşevi Yetkilisi", $"alici{id}@example.com", "hash-alici", "Umut Aşevi", "Merkez Mah. 7", new Location(-3.25, 0.1), isActive);

    public static Volunteer NewVolunteer(int id = 3, bool isActive = true) =>
        new(id, "Gönüllü Ayşe", $"gonullu{id}@example.com", "hash-gonullu", isActive);

    public static Admin NewAdmin(int id = 4, bool isActive = true) =>
        new(id, "Yönetici", $"yonetici{id}@example.com", "hash-admin", isActive);

    public static User NewUser(UserRole role, int id, bool isActive) => role switch
    {
        UserRole.Donor => NewDonor(id, isActive),
        UserRole.Recipient => NewRecipient(id, isActive),
        UserRole.Volunteer => NewVolunteer(id, isActive),
        UserRole.Admin => NewAdmin(id, isActive),
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    /// <summary>Bütün alanları dolu bir bağış kalemi.</summary>
    public static DonationItem NewItem(int id = 0, int donationId = 0) => new()
    {
        Id = id,
        DonationId = donationId,
        Category = FoodCategory.BakeryGoods,
        ProductName = "Ekmek",
        TotalQuantity = 30m,
        Unit = Unit.Adet,
        ExpiryAt = T0.AddDays(2),
        DeliveryDeadline = T0.AddDays(1),
        StorageCondition = StorageCondition.Ambient,
        IsShelfStable = true,
        PackagingInfo = "Kağıt torba"
    };

    /// <summary>Henüz kaydedilmemiş (<c>Id = 0</c>) bir bağış; kalemleri de kaydedilmemiştir.</summary>
    public static Donation NewDonation(int donorId, int itemCount)
    {
        var donation = new Donation(donorId, T0);
        for (var i = 0; i < itemCount; i++)
        {
            donation.AddItem(NewItem());
        }

        return donation;
    }

    /// <summary>Kaydedilmiş bir bağış: bağışın ve kalemlerin kimlikleri dolu, kalemlerin <c>DonationId</c> değeri bağış kimliğidir.</summary>
    public static Donation SavedDonation(int id, int donorId, int itemCount)
    {
        var donation = new Donation(donorId, T0) { Id = id };
        for (var i = 1; i <= itemCount; i++)
        {
            donation.AddItem(NewItem(id * 100 + i, id));
        }

        return donation;
    }

    /// <summary>Bütün isteğe bağlı alanları dolu bir talep.</summary>
    public static NeedRequest NewNeed(int id = 0, bool closed = false, int recipientId = 2, decimal quantity = 20m)
    {
        var need = new NeedRequest(recipientId, T0)
        {
            Id = id,
            Category = FoodCategory.BakeryGoods,
            ProductName = "Ekmek",
            RequestedQuantity = quantity,
            Unit = Unit.Adet,
            Priority = Priority.High,
            RequiredBy = T0.AddDays(3),
            AcceptedStorageCondition = StorageCondition.Ambient
        };

        if (closed)
        {
            need.Close();
        }

        return need;
    }

    /// <summary>Verilen durumdaki tahsis; durum yalnızca genel geçiş metotlarıyla oluşturulur (yeniden kurucudan bağımsız).</summary>
    public static Allocation NewAllocationIn(
        AllocationStatus status,
        int id = 0,
        int donationItemId = 3,
        int needRequestId = 5,
        decimal quantity = 20m,
        DateTime? reservedUntilUtc = null)
    {
        var allocation = new Allocation(donationItemId, needRequestId, quantity, T0, reservedUntilUtc ?? T0.AddHours(24)) { Id = id };

        switch (status)
        {
            case AllocationStatus.Proposed:
                break;
            case AllocationStatus.Accepted:
                allocation.Accept();
                break;
            case AllocationStatus.Assigned:
                allocation.Accept();
                allocation.Assign();
                break;
            case AllocationStatus.PickedUp:
                allocation.Accept();
                allocation.Assign();
                allocation.MarkPickedUp();
                break;
            case AllocationStatus.AwaitingConfirmation:
                allocation.Accept();
                allocation.Assign();
                allocation.MarkPickedUp();
                allocation.MarkDroppedOff();
                break;
            case AllocationStatus.Delivered:
                allocation.Accept();
                allocation.Assign();
                allocation.MarkPickedUp();
                allocation.MarkDroppedOff();
                allocation.Confirm();
                break;
            case AllocationStatus.Rejected:
                allocation.Reject();
                break;
            case AllocationStatus.Cancelled:
                allocation.Cancel();
                break;
            case AllocationStatus.Expired:
                allocation.Expire();
                break;
            case AllocationStatus.DeliveryFailed:
                allocation.Accept();
                allocation.Assign();
                allocation.MarkPickedUp();
                allocation.MarkDroppedOff();
                allocation.FailDelivery();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }

        return allocation;
    }

    /// <summary>İlerleme aşaması: 0 yeni, 1 gönüllü atandı, 2 teslim alındı, 3 bırakıldı, 4 onaylandı.</summary>
    public static Delivery NewDeliveryAtStage(int stage, int id = 0, int allocationId = 9, int volunteerId = 4)
    {
        var delivery = new Delivery(allocationId) { Id = id };

        if (stage >= 1)
        {
            delivery.AssignVolunteer(volunteerId, T0.AddHours(1));
        }

        if (stage >= 2)
        {
            delivery.RecordPickUp(T0.AddHours(2));
        }

        if (stage >= 3)
        {
            delivery.RecordDropOff(T0.AddHours(3));
        }

        if (stage >= 4)
        {
            delivery.RecordConfirmation(T0.AddHours(4));
        }

        return delivery;
    }

    public static AuditEvent NewAuditEvent(int id = 0) =>
        new("Allocation", 12, "Accept", 2, T0, "  Kabul edildi (başta ve sonda boşluk korunur)  ") { Id = id };
}
