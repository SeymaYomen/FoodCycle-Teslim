namespace FoodCycle.Business.Common;

/// <summary>Birden çok serviste aynı olan kullanıcı mesajları (FR-27, NFR-05). Teknik ayrıntı içermez.</summary>
internal static class CommonMessages
{
    /// <summary><c>StoreBusyException</c> karşılığı (DD-26, DD-43 P-16).</summary>
    public const string StoreBusy = "Veri tabanı şu anda meşgul. Lütfen biraz sonra yeniden deneyin.";
}
