using FoodCycle.Entities.Food;

namespace FoodCycle.Business.DonationManagement;

/// <summary>
/// Bağış oluştururken bir kalem için kullanıcı girdisi (FR-05). Değerler doğrulanmamış girdidir: seçilmemiş kategori, birim ve
/// saklama koşulu <c>null</c> ile temsil edilir ve doğrulama hatası üretir (FR-06). Tarihler UTC olmalıdır; dönüştürme yapılmaz.
/// </summary>
public sealed record DonationItemInput(
    FoodCategory? Category,
    string? ProductName,
    decimal TotalQuantity,
    Unit? Unit,
    DateTime? ExpiryAt,
    DateTime? DeliveryDeadline,
    StorageCondition? StorageCondition,
    bool IsShelfStable,
    string? PackagingInfo);
