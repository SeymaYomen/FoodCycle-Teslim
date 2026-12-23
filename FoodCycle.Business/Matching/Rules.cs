namespace FoodCycle.Business.Matching;

/// <summary>
/// Eşleştirme uygunluk kuralı (baseline §7, FR-11): aday bu kuralı sağlamıyorsa elenir. Kurallar tek bir büyük sınıfa gömülmez; yeni
/// kural eklemek bu arayüzün yeni bir uygulamasını eklemektir. Kurallar saf olmalıdır: saat okumaz, depo kullanmaz, adayı değiştirmez.
/// </summary>
public interface IEligibilityRule
{
    /// <summary>Kuralın kısa adı (açıklanabilirlik ve test için).</summary>
    string Name { get; }

    bool IsEligible(MatchCandidate candidate, MatchingContext context);
}

/// <summary>
/// Eşleştirme sıralama ölçütü (FR-12): küçük olan aday önce değerlendirilir. Ölçütler sırayla uygulanır; ilk sıfır olmayan karşılaştırma
/// belirleyicidir. Saf olmalıdır.
/// </summary>
public interface IRankingRule
{
    string Name { get; }

    int Compare(MatchCandidate x, MatchCandidate y);
}
