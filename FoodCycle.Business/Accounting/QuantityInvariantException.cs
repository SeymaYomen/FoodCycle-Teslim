namespace FoodCycle.Business.Accounting;

/// <summary>
/// Stok veya kapasite değişmezi (BR-06, BR-08) ya da tahsis durumu sınıflandırması bozulduğunda fırlatılır (DD-41).
/// Bir programlama veya veri bütünlüğü hatasıdır; ilgili işlem commit edilmez ve kullanıcıya teknik ayrıntı gösterilmez.
/// </summary>
public sealed class QuantityInvariantException : InvalidOperationException
{
    public QuantityInvariantException(string message)
        : base(message)
    {
    }
}
