using FoodCycle.Entities.Allocations;

namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Tahsis erişimi (DD-41). Silme yoktur.
/// </summary>
public interface IAllocationRepository
{
    /// <summary>Yeni tahsisi kaydeder (<c>Id</c> 0 olmalı) ve kalıcı kimlikli <b>yeni</b> bir örnek döndürür; verilen örnek değişmez.</summary>
    Allocation Add(Allocation allocation);

    Allocation? GetById(int id);

    IReadOnlyList<Allocation> GetByDonationItem(int donationItemId);

    IReadOnlyList<Allocation> GetByNeedRequest(int needRequestId);

    IReadOnlyList<Allocation> GetByStatuses(IReadOnlyCollection<AllocationStatus> statuses);

    IReadOnlyList<Allocation> GetAll();

    /// <summary>
    /// Durum koşullu güncelleme (DD-24, DD-41): saklanan durum <paramref name="expectedStatus"/> ise tahsisin güncel
    /// durumunu yazar ve <c>true</c> döndürür; saklanan durum farklıysa <b>veya kayıt bulunamıyorsa</b> hiçbir şey yazmadan
    /// <c>false</c> döndürür (SQL'deki "hiçbir satır etkilenmedi" ile aynı sonuç). Business <c>false</c> sonucunu
    /// "işlem artık geçerli değil" hatasına çevirir.
    /// </summary>
    bool TryUpdate(Allocation allocation, AllocationStatus expectedStatus);
}
