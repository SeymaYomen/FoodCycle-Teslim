using FoodCycle.Business.Reservations;
using FoodCycle.Entities.Food;

namespace FoodCycle.Business.Matching;

/// <summary>
/// Kalem ve talep kaydı geçerli ve kalıcıdır: kalem <see cref="FoodProduct.ValidateItem"/>, talep <c>NeedRequest.Validate()</c> ile
/// hatasızdır ve ikisinin de kalıcı kimliği vardır. Hatalı veya eksik kayıt elenir, işlemi durdurmaz (DD-44).
/// </summary>
public sealed class ValidRecordsEligibilityRule : IEligibilityRule
{
    public string Name => "Geçerli kayıt";

    public bool IsEligible(MatchCandidate candidate, MatchingContext context) =>
        candidate.Item.Item.Id > 0
        && candidate.Need.Need.Id > 0
        && FoodProduct.ValidateItem(candidate.Item.Item, context.NowUtc).IsValid
        && candidate.Need.Need.Validate().IsValid;
}

/// <summary>Aynı kategori ve normalize edilmiş aynı ürün adı (DD-18, DD-22, BR-04).</summary>
public sealed class ProductEligibilityRule : IEligibilityRule
{
    public string Name => "Kategori ve ürün adı";

    public bool IsEligible(MatchCandidate candidate, MatchingContext context)
    {
        var item = candidate.Item.Item;
        var need = candidate.Need.Need;

        var itemName = ProductNameNormalizer.Normalize(item.ProductName);
        return item.Category is not null
            && item.Category == need.Category
            && itemName.Length > 0
            && string.Equals(itemName, ProductNameNormalizer.Normalize(need.ProductName), StringComparison.Ordinal);
    }
}

/// <summary>Aynı birim (BR-01, BR-04); birimler arasında dönüşüm yapılmaz.</summary>
public sealed class UnitEligibilityRule : IEligibilityRule
{
    public string Name => "Birim";

    public bool IsEligible(MatchCandidate candidate, MatchingContext context) =>
        candidate.Item.Item.Unit is not null && candidate.Item.Item.Unit == candidate.Need.Need.Unit;
}

/// <summary>
/// Zaman uygunluğu (DD-44, P-7): <c>nowUtc &lt; RequiredBy</c> ve <c>nowUtc &lt; kalem son tarihi</c>; kalem son tarihi dolu olan
/// <c>ExpiryAt</c> ve <c>DeliveryDeadline</c> değerlerinin en erkenidir. Yani <c>[nowUtc, min(RequiredBy, kalem son tarihi))</c> aralığı
/// boş olmamalıdır. Eşitlikte son tarih dolmuş sayılır; karşılaştırma <see cref="ReservationPolicy.IsElapsed"/> ile tek yerde yapılır.
/// UTC olmayan veya eksik zaman kaydı hatalıdır ve aday elenir (dönüştürme yok). Yolculuk süresi, rota veya teslim garantisi modelde
/// yoktur ve değerlendirilmez.
/// </summary>
public sealed class TimeWindowEligibilityRule : IEligibilityRule
{
    public string Name => "Zaman uygunluğu";

    public bool IsEligible(MatchCandidate candidate, MatchingContext context)
    {
        var item = candidate.Item.Item;

        if (context.NowUtc.Kind != DateTimeKind.Utc
            || !IsUtcOrEmpty(item.ExpiryAt)
            || !IsUtcOrEmpty(item.DeliveryDeadline)
            || candidate.Need.Need.RequiredBy is not { Kind: DateTimeKind.Utc } requiredBy
            || ReservationPolicy.ItemDeadline(item) is not { } itemDeadline)
        {
            return false;
        }

        return !ReservationPolicy.IsElapsed(requiredBy, context.NowUtc)
            && !ReservationPolicy.IsElapsed(itemDeadline, context.NowUtc);
    }

    private static bool IsUtcOrEmpty(DateTime? value) => value is null || value.Value.Kind == DateTimeKind.Utc;
}

/// <summary>Kalemin saklama koşulu, talepte kabul edilen koşulla birebir aynıdır (DD-21, BR-05); sıralı kapasite yoktur.</summary>
public sealed class StorageConditionEligibilityRule : IEligibilityRule
{
    public string Name => "Saklama koşulu";

    public bool IsEligible(MatchCandidate candidate, MatchingContext context) =>
        candidate.Item.Item.StorageCondition is not null
        && candidate.Item.Item.StorageCondition == candidate.Need.Need.AcceptedStorageCondition;
}

/// <summary>
/// Daha önce <c>Rejected</c> olmuş kalem–talep ikilisi yeniden önerilmez (DD-44, P-4). Engel yalnızca o ikiliyi kapsar; <c>Cancelled</c>
/// ve <c>Expired</c> bu kurala dahil değildir.
/// </summary>
public sealed class RejectedPairEligibilityRule : IEligibilityRule
{
    public string Name => "Reddedilmiş ikili";

    public bool IsEligible(MatchCandidate candidate, MatchingContext context) =>
        !context.RejectedPairs.Contains((candidate.Item.Item.Id, candidate.Need.Need.Id));
}

/// <summary>Bağışçı ve alıcı hesapları aktiftir (FR-11, BR-15, DD-11).</summary>
public sealed class ActiveParticipantsEligibilityRule : IEligibilityRule
{
    public string Name => "Hesap aktifliği";

    public bool IsEligible(MatchCandidate candidate, MatchingContext context) =>
        candidate.Item.DonorIsActive && candidate.Need.RecipientIsActive;
}
