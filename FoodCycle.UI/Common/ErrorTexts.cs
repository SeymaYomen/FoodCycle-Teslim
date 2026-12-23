using System.Text;
using FoodCycle.Business.Common;

namespace FoodCycle.UI.Common;

/// <summary>
/// <see cref="BusinessError"/> değerlerini kullanıcıya gösterilecek Türkçe başlık ve metne çevirir. Business mesajları zaten Türkçedir ve teknik
/// ayrıntı içermez (DD-43 P-16); burada yalnızca başlık ve yönlendirme eklenir.
/// </summary>
internal static class ErrorTexts
{
    public const string UnexpectedTitle = "Beklenmeyen hata";

    public const string UnexpectedMessage =
        "Beklenmeyen bir hata oluştu. İşlem tamamlanmamış olabilir; listeyi yenileyip sonucu kontrol edin. "
        + "Teknik ayrıntı yerel teşhis kaydına yazıldı.";

    public static string Title(BusinessErrorCode code) => code switch
    {
        BusinessErrorCode.Validation => "Eksik veya hatalı bilgi",
        BusinessErrorCode.InvalidCredentials => "Giriş başarısız",
        BusinessErrorCode.InactiveUser => "Hesap pasif",
        BusinessErrorCode.PermissionDenied => "Yetkisiz işlem",
        BusinessErrorCode.NotOwner => "Yetkisiz işlem",
        BusinessErrorCode.NotFound => "Kayıt bulunamadı",
        BusinessErrorCode.InvalidState => "İşlem bu durumda yapılamaz",
        BusinessErrorCode.Expired => "Süre doldu",
        BusinessErrorCode.Conflict => "Kayıt değişti",
        BusinessErrorCode.StoreBusy => "Veri tabanı meşgul",
        _ => "İşlem yapılamadı"
    };

    public static string Message(BusinessError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var text = new StringBuilder(error.Message);
        foreach (var field in error.FieldErrors.Where(field => field.Message != error.Message))
        {
            text.AppendLine().Append("• ").Append(field.Message);
        }

        var hint = error.Code switch
        {
            BusinessErrorCode.Conflict => "Kayıt başka bir işlemle değişmiş olabilir. Listeyi yenileyip tekrar deneyin.",
            BusinessErrorCode.StoreBusy => "Veri tabanı başka bir işlem tarafından kullanılıyor. Biraz sonra tekrar deneyin.",
            BusinessErrorCode.Expired => "Rezervasyon süresi dolduğu için tahsis sona erdi. Listeyi yenileyin.",
            _ => null
        };
        // Business mesajı zaten bir yönlendirme içeriyorsa ("… yeniden deneyin", "… yenileyip …") aynı öneri ikinci kez eklenmez.
        var alreadyGuided = error.Message.Contains("deneyin", StringComparison.OrdinalIgnoreCase)
            || error.Message.Contains("yenile", StringComparison.OrdinalIgnoreCase);
        if (hint is not null && !alreadyGuided)
        {
            text.AppendLine().AppendLine().Append(hint);
        }

        return text.ToString();
    }
}
