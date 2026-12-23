namespace FoodCycle.Business.Common;

/// <summary>
/// Business işlemlerinin kontrollü hata kodları (DD-41). Kullanıcıya gösterilecek metin <see cref="BusinessError.Message"/>
/// içindedir; kod, çağıranın (UI, test) hatayı türüne göre ayırt etmesi içindir.
/// </summary>
public enum BusinessErrorCode
{
    /// <summary>Girdi doğrulaması başarısız (alan bazlı ayrıntı <see cref="BusinessError.FieldErrors"/> içindedir).</summary>
    Validation,

    /// <summary>E-posta veya parola hatalı.</summary>
    InvalidCredentials,

    /// <summary>Kullanıcı pasif (<c>IsActive = false</c>).</summary>
    InactiveUser,

    /// <summary>Rolün ilgili işlem için izni yok.</summary>
    PermissionDenied,

    /// <summary>Kayıt, işlemi yapan kullanıcıya ait değil.</summary>
    NotOwner,

    /// <summary>İstenen kayıt bulunamadı.</summary>
    NotFound,

    /// <summary>Kayıt bu işlem için uygun durumda değil.</summary>
    InvalidState,

    /// <summary>Teklif veya rezervasyon süresi dolmuş.</summary>
    Expired,

    /// <summary>İşlem, eş zamanlı bir değişiklik nedeniyle artık geçerli değil.</summary>
    Conflict,

    /// <summary>Veri deposu meşgul (yazma kilidi alınamadı); işlem yeniden denenebilir.</summary>
    StoreBusy
}
