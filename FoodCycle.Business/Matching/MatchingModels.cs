using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Business.Matching;

/// <summary>Eşleştirmeye giren bir bağış kalemi ve bağışçısının eşleştirme için gereken bilgileri (FR-11).</summary>
/// <param name="Item">Kaydedilmiş bağış kalemi.</param>
/// <param name="DonorId">Bağışçının kimliği.</param>
/// <param name="DonorLocation">Bağışçı kurumun X/Y konumu (DD-10).</param>
/// <param name="DonorIsActive">Bağışçı hesabı aktif mi.</param>
public sealed record MatchingItem(DonationItem Item, int DonorId, Location DonorLocation, bool DonorIsActive);

/// <summary>Eşleştirmeye giren açık bir ihtiyaç talebi ve kurumunun bilgileri (FR-11).</summary>
/// <param name="Need">Kaydedilmiş, açık talep.</param>
/// <param name="RecipientLocation">Alıcı kurumun X/Y konumu (DD-10).</param>
/// <param name="RecipientIsActive">Alıcı hesabı aktif mi.</param>
public sealed record MatchingNeed(NeedRequest Need, Location RecipientLocation, bool RecipientIsActive);

/// <summary>Bir kalem–talep ikilisi: eşleştirme adayı.</summary>
public sealed record MatchCandidate(MatchingItem Item, MatchingNeed Need)
{
    /// <summary>
    /// Bağışçı ile alıcı arasındaki X/Y düzlemsel uzaklık. Ölçeği belirlenmemiş kurgusal koordinat uzaklığıdır; kilometre değildir
    /// (baseline §7).
    /// </summary>
    public double Distance => Item.DonorLocation.DistanceTo(Need.RecipientLocation);
}

/// <summary>Kuralların değerlendirmesinde kullanılan, işlem başına tek bağlam (DD-40).</summary>
/// <param name="NowUtc">İşlemin tek <c>nowUtc</c> değeri (UTC).</param>
/// <param name="RejectedPairs">Daha önce <c>Rejected</c> durumuna geçmiş (kalem kimliği, talep kimliği) ikilileri (DD-44, P-4).</param>
public sealed record MatchingContext(DateTime NowUtc, IReadOnlySet<(int DonationItemId, int NeedRequestId)> RejectedPairs);

/// <summary>
/// Motorun önerdiği, henüz kaydedilmemiş tahsis: kimlik yoktur. Gerekçe alanları (öncelik, uzaklık, talep zamanı) sıralamada
/// kullanılan değerlerin aynısıdır (FR-14).
/// </summary>
public sealed record MatchProposalDraft(
    int DonationItemId,
    int NeedRequestId,
    decimal Quantity,
    Priority Priority,
    double Distance,
    DateTime NeedCreatedAt);
