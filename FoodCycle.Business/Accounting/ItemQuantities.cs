namespace FoodCycle.Business.Accounting;

/// <summary>
/// Bir bağış kaleminin miktar hesabı (DD-05, DD-39). Değerler ham sonuçlardır: negatif sonuçlar sıfıra yuvarlanmaz.
/// </summary>
/// <param name="Total">Kalemin toplam miktarı.</param>
/// <param name="Active">A: aktif rezervasyonlar.</param>
/// <param name="Delivered">D: kurumca onaylanmış teslimler.</param>
/// <param name="DeliveryFailed">F: teslimatı tamamlanamayanlar (tüketilmiş sayılır).</param>
/// <param name="Unclassified">U: tanımsız durumlu tahsisler (tüketilmiş sayılır; bozuk veri göstergesi).</param>
public readonly record struct ItemQuantities(decimal Total, decimal Active, decimal Delivered, decimal DeliveryFailed, decimal Unclassified)
{
    /// <summary>A + D + F + U.</summary>
    public decimal Consumed => Active + Delivered + DeliveryFailed + Unclassified;

    /// <summary>Kalan = Toplam − A − D − F (− U). <c>U = 0</c> iken DD-39 formülüyle aynıdır.</summary>
    public decimal Remaining => Total - Consumed;

    /// <summary>BR-06 ihlali: A + D + F + U, toplamı aşıyor.</summary>
    public bool IsOverAllocated => Remaining < 0;

    /// <summary>Tanımsız durumlu tahsis var (bozuk veya işlenmemiş veri).</summary>
    public bool HasUnclassified => Unclassified > 0;
}
