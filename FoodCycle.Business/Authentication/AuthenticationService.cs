using System.Collections.Frozen;
using FoodCycle.Business.Common;
using FoodCycle.Business.Security;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.Authentication;

/// <summary>
/// E-posta ve parola ile giriş (FR-01, BR-15, BR-17, BR-18, DD-43). Yalnızca <c>Read</c> iş birimi kullanır; hiçbir
/// kullanıcı verisini değiştirmez, denetim olayı yazmaz ve <c>Commit</c> çağırmaz. Oturum, kayıt, parola değiştirme ve
/// sıfırlama, hatalı giriş sayacı ve parola özeti güncelleme bu sınıfın kapsamında değildir.
/// </summary>
/// <remarks>
/// <para>
/// Bilinmeyen e-posta ve yanlış (veya bozuk özetli) parola aynı hatayı ve aynı mesajı üretir. Kullanıcı bulunamazsa, kullanıcının
/// varlığının hata mesajından ve işlem süresinden gereksiz yere anlaşılmaması için biçimi geçerli sabit bir kukla özetle bir
/// kez <see cref="IPasswordHasher.Verify"/> çağrılır. Bu, yalnızca iki yolun maliyetini yaklaştırır; kesin zaman eşitliği
/// sağlandığı iddia edilmez.
/// </para>
/// <para>
/// Pasif hesap bilgisi yalnızca doğru parolayla görülür (P-10). E-posta yalnızca kırpılır; büyük/küçük harf duyarlılığı
/// <c>IUserRepository.GetByEmail</c> sözleşmesine aittir (P-14, F3-3d). Parola kırpılmaz, dönüştürülmez ve normalize edilmez.
/// </para>
/// </remarks>
public sealed class AuthenticationService
{
    /// <summary>E-posta için izin verilen en uzun uzunluk (kırpmadan sonra, UTF-16 kod birimi).</summary>
    public const int MaxEmailLength = 254;

    /// <summary>Kullanıcıya gösterilen kimlik bilgisi hatası; bilinmeyen e-posta ve yanlış parola için aynıdır.</summary>
    public const string InvalidCredentialsMessage = "E-posta veya parola hatalı.";

    /// <summary>Doğru parola sonrası pasif hesap için kullanıcı mesajı.</summary>
    public const string InactiveUserMessage = "Hesabınız pasif durumda. Lütfen yöneticinizle iletişime geçin.";

    private const string ValidationMessage = "Giriş bilgileri geçersiz. Lütfen e-posta ve parolanızı kontrol edin.";
    private const string StoreBusyMessage = "Veri tabanı şu anda meşgul. Lütfen biraz sonra yeniden deneyin.";

    // Üretim parametreleriyle (PBKDF2-HMAC-SHA256, 600.000, 16/32 bayt) önceden üretilmiş, biçimi geçerli kukla özet. Parolası
    // rastgele üretilip atılmıştır; hiçbir gerçek hesaba ait değildir ve hiçbir parola bunu doğrulayamaz.
    private const string DummyPasswordHash =
        "FCPBKDF2$1$SHA256$600000$4vUBC01iUTODt24taYX/ng==$ReV/CstgU7mRm1KOPJtgDdFXy/1vvln+/fPFsuuDU2c=";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly IPasswordHasher _hasher;

    public AuthenticationService(IUnitOfWorkFactory uowFactory, IPasswordHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(hasher);

        _unitOfWorkFactory = uowFactory;
        _hasher = hasher;
    }

    /// <summary>
    /// Kullanıcıyı doğrular. Hata kodları: <c>Validation</c> (boş veya aşırı uzun girdi), <c>InvalidCredentials</c>,
    /// <c>InactiveUser</c> (doğru parola, pasif hesap), <c>StoreBusy</c>. Beklenmeyen teknik istisnalar yutulmaz.
    /// </summary>
    public OperationResult<AuthenticatedUser> Login(string? email, string? password)
    {
        var normalizedEmail = email?.Trim();

        var fieldErrors = new List<ValidationError>();
        if (string.IsNullOrEmpty(normalizedEmail))
        {
            fieldErrors.Add(new ValidationError("email", "E-posta adresi boş olamaz."));
        }
        else if (normalizedEmail.Length > MaxEmailLength)
        {
            fieldErrors.Add(new ValidationError("email", "E-posta adresi çok uzun."));
        }

        if (string.IsNullOrEmpty(password))
        {
            fieldErrors.Add(new ValidationError("password", "Parola boş olamaz."));
        }
        else if (password.Length > PasswordHashFormat.MaxPasswordLength)
        {
            fieldErrors.Add(new ValidationError("password", "Parola çok uzun."));
        }

        if (fieldErrors.Count > 0)
        {
            return OperationResult<AuthenticatedUser>.Failure(BusinessErrorCode.Validation, ValidationMessage, fieldErrors);
        }

        User? user;
        try
        {
            // Okuma iş birimi yalnızca arama için açık kalır; pahalı doğrulama iş biriminin dışında yapılır.
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);
            user = unitOfWork.Users.GetByEmail(normalizedEmail!);
        }
        catch (StoreBusyException)
        {
            return OperationResult<AuthenticatedUser>.Failure(BusinessErrorCode.StoreBusy, StoreBusyMessage);
        }

        if (user is null)
        {
            // Kullanıcının varlığını gizlemeye yardım eden tek, gereksiz olmayan doğrulama; sonucu kullanılmaz.
            _ = _hasher.Verify(password!, DummyPasswordHash);
            return InvalidCredentials();
        }

        if (_hasher.Verify(password!, user.PasswordHash) != PasswordVerificationResult.Success)
        {
            return InvalidCredentials();
        }

        if (!user.IsActive)
        {
            return OperationResult<AuthenticatedUser>.Failure(BusinessErrorCode.InactiveUser, InactiveUserMessage);
        }

        return OperationResult<AuthenticatedUser>.Success(ToAuthenticatedUser(user));
    }

    private static OperationResult<AuthenticatedUser> InvalidCredentials() =>
        OperationResult<AuthenticatedUser>.Failure(BusinessErrorCode.InvalidCredentials, InvalidCredentialsMessage);

    private static AuthenticatedUser ToAuthenticatedUser(User user)
    {
        var permissions = Enum.GetValues<Permission>()
            .Where(user.CanPerform)
            .ToFrozenSet();

        return new AuthenticatedUser(user.Id, user.Name, user.Email, user.Role, permissions);
    }
}
