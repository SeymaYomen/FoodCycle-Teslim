using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;

namespace FoodCycle.Business.NeedManagement;

/// <summary>
/// İhtiyaç talebi oluştururken kullanıcı girdisi (FR-09). Değerler doğrulanmamış girdidir: seçilmemiş kategori, birim, öncelik ve
/// saklama koşulu <c>null</c> ile temsil edilir ve doğrulama hatası üretir. <paramref name="RequiredBy"/> UTC olmalıdır; dönüştürme
/// yapılmaz.
/// </summary>
public sealed record NeedRequestInput(
    FoodCategory? Category,
    string? ProductName,
    decimal RequestedQuantity,
    Unit? Unit,
    Priority? Priority,
    DateTime? RequiredBy,
    StorageCondition? AcceptedStorageCondition);
