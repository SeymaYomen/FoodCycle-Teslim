namespace FoodCycle.Business.Reservations;

/// <summary>Etkin son tarihi belirleyen kaynak (DD-24, DD-40). Eşitlikte öncelik sırası: <c>ReservedUntil</c>, teslim son tarihi, son kullanma.</summary>
public enum ExpirationTrigger
{
    /// <summary>Tahsisin kendi rezervasyon süresi (<c>ReservedUntil</c>).</summary>
    ReservedUntil,

    /// <summary>Kalemin son teslim zamanı (<c>DeliveryDeadline</c>).</summary>
    ItemDeliveryDeadline,

    /// <summary>Kalemin son kullanma zamanı (<c>ExpiryAt</c>).</summary>
    ItemExpiryAt
}

/// <summary>
/// Bir tahsisin süre durumu (DD-40). Saf bir hesap sonucudur; tahsisin durumunu değiştirmez ve olay yazmaz (F3-5).
/// </summary>
/// <param name="DeadlineElapsed">Etkin son tarih geçti mi (<c>nowUtc &gt;= son tarih</c>); tahsis durumundan bağımsızdır.</param>
/// <param name="IsExpirable">Süre dolmuş <b>ve</b> tahsisin durumu otomatik süre aşımına tabi (<c>Proposed</c>, <c>Accepted</c>, <c>Assigned</c>).</param>
/// <param name="EffectiveDeadlineUtc">En erken geçerli son tarih (UTC).</param>
/// <param name="Trigger">Etkin son tarihi belirleyen kaynak.</param>
public readonly record struct ExpirationAssessment(
    bool DeadlineElapsed,
    bool IsExpirable,
    DateTime EffectiveDeadlineUtc,
    ExpirationTrigger Trigger);
