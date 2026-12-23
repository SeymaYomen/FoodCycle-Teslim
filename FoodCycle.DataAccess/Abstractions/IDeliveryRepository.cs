using FoodCycle.Entities.Allocations;

namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Teslimat erişimi (DD-41). Silme yoktur. Aynı tahsis için ikinci teslimat ve aynı görevin iki gönüllüye atanması,
/// yazma kilidi ve Faz 4'teki benzersizlik kısıtıyla (DD-37) korunur; bu arayüzde koşullu güncelleme gerekmez.
/// </summary>
public interface IDeliveryRepository
{
    /// <summary>Yeni teslimatı kaydeder (<c>Id</c> 0 olmalı) ve kalıcı kimlikli <b>yeni</b> bir örnek döndürür; verilen örnek değişmez.</summary>
    Delivery Add(Delivery delivery);

    Delivery? GetByAllocationId(int allocationId);

    /// <summary>Gönüllüsü henüz atanmamış teslimatları döndürür (açık görev adayları; tahsis durumunu Business süzer).</summary>
    IReadOnlyList<Delivery> GetUnassigned();

    IReadOnlyList<Delivery> GetByVolunteer(int volunteerId);

    IReadOnlyList<Delivery> GetAll();

    /// <summary>Teslimatın gönüllü ve zaman alanlarını kalıcılaştırır.</summary>
    void Update(Delivery delivery);
}
