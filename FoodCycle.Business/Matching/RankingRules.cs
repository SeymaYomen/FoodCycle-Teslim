using FoodCycle.Entities.Requests;

namespace FoodCycle.Business.Matching;

/// <summary>Öncelik: yüksek, orta, düşük (FR-12). Eksik öncelik en sona sayılır (geçerli kayıtta oluşmaz).</summary>
public sealed class PriorityRankingRule : IRankingRule
{
    public string Name => "Öncelik";

    public int Compare(MatchCandidate x, MatchCandidate y) => Rank(x).CompareTo(Rank(y));

    private static int Rank(MatchCandidate candidate) => (int)(candidate.Need.Need.Priority ?? Priority.Low);
}

/// <summary>X/Y düzlemsel uzaklık: yakın önce (FR-12). Uzaklığa "km" denmez.</summary>
public sealed class DistanceRankingRule : IRankingRule
{
    public string Name => "Uzaklık";

    public int Compare(MatchCandidate x, MatchCandidate y) => x.Distance.CompareTo(y.Distance);
}

/// <summary>Talep oluşturulma zamanı: önce oluşturulan talep önce (artan; DD-42, P-1).</summary>
public sealed class NeedCreatedAtRankingRule : IRankingRule
{
    public string Name => "Talep zamanı";

    public int Compare(MatchCandidate x, MatchCandidate y) => x.Need.Need.CreatedAt.CompareTo(y.Need.Need.CreatedAt);
}

/// <summary>Talep kalıcı kimliği, artan (eşitlik bozucu; NFR-04).</summary>
public sealed class NeedIdRankingRule : IRankingRule
{
    public string Name => "Talep kimliği";

    public int Compare(MatchCandidate x, MatchCandidate y) => x.Need.Need.Id.CompareTo(y.Need.Need.Id);
}

/// <summary>Kalem kalıcı kimliği, artan (son eşitlik bozucu; NFR-04).</summary>
public sealed class ItemIdRankingRule : IRankingRule
{
    public string Name => "Kalem kimliği";

    public int Compare(MatchCandidate x, MatchCandidate y) => x.Item.Item.Id.CompareTo(y.Item.Item.Id);
}
