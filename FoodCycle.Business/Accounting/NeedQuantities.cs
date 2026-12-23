namespace FoodCycle.Business.Accounting;

/// <summary>
/// Bir ihtiyaç talebinin miktar hesabı (DD-06, DD-39). Değerler ham sonuçlardır: negatif sonuçlar sıfıra yuvarlanmaz.
/// </summary>
/// <param name="Requested">Talep edilen miktar.</param>
/// <param name="Active">A: aktif rezervasyonlar (kapasiteyi tutar).</param>
/// <param name="Delivered">D: kurumca onaylanmış teslimler (talebi karşılar).</param>
/// <param name="DeliveryFailed">F: teslimatı tamamlanamayanlar; talep için karşılanmış sayılmaz ve kapasiteden düşülmez (DD-39).</param>
/// <param name="Unclassified">U: tanımsız durumlu tahsisler; kapasite için tutulmuş sayılır (bozuk veri göstergesi).</param>
public readonly record struct NeedQuantities(decimal Requested, decimal Active, decimal Delivered, decimal DeliveryFailed, decimal Unclassified)
{
    /// <summary>Karşılanmamış = Talep − D.</summary>
    public decimal Unmet => Requested - Delivered;

    /// <summary>Açık kapasite = Karşılanmamış − A (− U). <c>U = 0</c> iken DD-39 formülüyle aynıdır; F düşülmez.</summary>
    public decimal OpenCapacity => Unmet - Active - Unclassified;

    /// <summary>Teslim edilen miktar talebi aşıyor.</summary>
    public bool IsOverDelivered => Unmet < 0;

    /// <summary>BR-08 ihlali: rezervasyonlar açık kapasiteyi aşıyor.</summary>
    public bool IsOverReserved => OpenCapacity < 0;

    /// <summary>Tanımsız durumlu tahsis var (bozuk veya işlenmemiş veri).</summary>
    public bool HasUnclassified => Unclassified > 0;
}
