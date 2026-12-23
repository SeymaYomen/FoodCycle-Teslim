using FoodCycle.Entities.Requests;

namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// İhtiyaç talebi erişimi (DD-41). Kayıt sonrası düzenleme ve silme yoktur (DD-42, P-3); <see cref="Update"/> yalnızca
/// <see cref="NeedRequest.Close"/> ile oluşan durum değişimini kalıcılaştırır.
/// </summary>
public interface INeedRequestRepository
{
    /// <summary>Yeni talebi kaydeder (<c>Id</c> 0 olmalı) ve kalıcı kimlikli <b>yeni</b> bir örnek döndürür; verilen örnek değişmez.</summary>
    NeedRequest Add(NeedRequest need);

    NeedRequest? GetById(int id);

    IReadOnlyList<NeedRequest> GetByRecipient(int recipientId);

    /// <summary>Durumu <see cref="NeedRequestStatus.Open"/> olan talepleri döndürür.</summary>
    IReadOnlyList<NeedRequest> GetOpen();

    IReadOnlyList<NeedRequest> GetAll();

    /// <summary>Talebin durumunu (kapanışı) kalıcılaştırır.</summary>
    void Update(NeedRequest need);
}
