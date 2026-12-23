using FoodCycle.Business.Authentication;
using FoodCycle.Business.Common;
using FoodCycle.Business.Security;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Business.Setup;

/// <summary>Veri tabanının kullanıcı hesabı bakımından kurulum durumu (DD-47).</summary>
public enum InitialSetupStatus
{
    /// <summary>Hiç kullanıcı yok: ilk yönetici kurulumu gereklidir.</summary>
    SetupRequired,

    /// <summary>En az bir aktif yönetici var: normal giriş yapılabilir.</summary>
    Ready,

    /// <summary>
    /// Kullanıcı var ama aktif yönetici yok. Kurulum yeniden açılmaz ve yönetici kendiliğinden oluşturulmaz; uygulama dışında bir kurtarma
    /// prosedürü gerekir.
    /// </summary>
    RecoveryRequired
}

/// <summary>
/// Üretim veri tabanının güvenli ilk kurulumu (Faz 5, DD-47): hiç kullanıcı yokken, kullanıcının girdiği ad, e-posta ve parolayla ilk Admin
/// hesabını oluşturur.
/// </summary>
/// <remarks>
/// <para>
/// <b>Yetki:</b> ilk kurulumda henüz bir aktör yoktur; işlem normal yönetici yetkilendirmesi değildir. Tek koşul kullanıcı tablosunun boş
/// olmasıdır ve bu koşul <see cref="IInitialSetupStore.TryAddFirstUser"/> içinde, eklemeyle aynı yazma transaction'ında denetlenir. Eş zamanlı
/// iki kurulumdan yalnızca biri hesap ekler; kullanıcı varsa kurulum yeniden açılamaz.
/// </para>
/// <para>
/// <b>Denetim kaydı:</b> <c>AuditEvent</c>, kayıtlı bir aktör kimliği gerektirir (FK). Kurulumu yapan kişi henüz kayıtlı olmadığından sahte bir
/// aktör kimliği üretilmez ve denetim kaydı yazılmaz; bu, kurulum işlemine özgü ve belgelenmiş bir sınırdır (DD-47).
/// </para>
/// <para>
/// <b>Parola:</b> kaynak kodda parola yoktur; parola <see cref="IPasswordHasher"/> ile özetlenir ve yalnızca özet saklanır. Parola kırpılmaz
/// (girişle aynı kural) ve <see cref="PasswordPolicy"/>'ye uymalıdır: en az 15 Unicode kod noktası, en çok 128 UTF-16 kod birimi; karmaşıklık
/// kuralı yoktur (DD-49).
/// </para>
/// <para>Yalnızca üretim veri tabanında çalışır; demo hesapları <c>DemoDataSeeder</c> ile ayrı oluşturulur.</para>
/// </remarks>
public sealed class InitialSetupService
{
    /// <summary>İlk yöneticinin kalıcı kimliği. Kullanıcı tablosu boşken eklendiği için başka bir kayıtla çakışmaz.</summary>
    public const int InitialAdminId = 1;

    private const string ValidationMessage = "Kurulum bilgileri geçersiz. Lütfen işaretli alanları düzeltin.";
    private const string AlreadySetUpMessage = "Kurulum zaten tamamlanmış. Yeni hesaplar yönetici tarafından oluşturulur.";
    private const string NotProductionMessage = "İlk kurulum yalnızca üretim veri tabanında yapılabilir.";

    // Kurucunun yalnızca e-posta biçimini sınaması için kullanılan, saklanmayan yer tutucu özet.
    private const string PlaceholderHash = "biçim-denetimi";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly IInitialSetupStore _setupStore;
    private readonly IPasswordHasher _passwordHasher;

    public InitialSetupService(IUnitOfWorkFactory uowFactory, IInitialSetupStore setupStore, IPasswordHasher passwordHasher)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(setupStore);
        ArgumentNullException.ThrowIfNull(passwordHasher);

        _unitOfWorkFactory = uowFactory;
        _setupStore = setupStore;
        _passwordHasher = passwordHasher;
    }

    /// <summary>Kurulum durumunu salt okunur olarak belirler. Hata kodu: <c>StoreBusy</c>.</summary>
    public OperationResult<InitialSetupStatus> GetStatus()
    {
        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);
            var users = unitOfWork.Users.GetAll();

            var status = users.Count == 0
                ? InitialSetupStatus.SetupRequired
                : users.Any(user => user is Admin { IsActive: true })
                    ? InitialSetupStatus.Ready
                    : InitialSetupStatus.RecoveryRequired;

            return OperationResult<InitialSetupStatus>.Success(status);
        }
        catch (StoreBusyException)
        {
            return OperationResult<InitialSetupStatus>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>
    /// Kullanıcı tablosu boşsa ilk Admin hesabını oluşturur ve kimliğini döner. Hata kodları: <c>Validation</c> (alan bazlı: <c>name</c>,
    /// <c>email</c>, <c>password</c>), <c>InvalidState</c> (veri tabanında kullanıcı var veya veri tabanı üretim türünde değil),
    /// <c>StoreBusy</c>. Reddedilen işlem hiçbir şey yazmaz.
    /// </summary>
    public OperationResult<int> CreateInitialAdmin(string? name, string? email, string? password)
    {
        if (!_setupStore.IsProductionDatabase)
        {
            return OperationResult<int>.Failure(BusinessErrorCode.InvalidState, NotProductionMessage);
        }

        var normalizedEmail = email?.Trim();
        var errors = Validate(name, normalizedEmail, password);
        if (errors.Count > 0)
        {
            return OperationResult<int>.Failure(BusinessErrorCode.Validation, ValidationMessage, errors);
        }

        var admin = new Admin(InitialAdminId, name!, normalizedEmail!, _passwordHasher.Hash(password!));

        try
        {
            return _setupStore.TryAddFirstUser(admin)
                ? OperationResult<int>.Success(admin.Id)
                : OperationResult<int>.Failure(BusinessErrorCode.InvalidState, AlreadySetUpMessage);
        }
        catch (StoreBusyException)
        {
            return OperationResult<int>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    private static List<ValidationError> Validate(string? name, string? normalizedEmail, string? password)
    {
        var errors = new List<ValidationError>();

        if (string.IsNullOrWhiteSpace(name))
        {
            errors.Add(new ValidationError("name", "Ad boş olamaz."));
        }

        if (string.IsNullOrEmpty(normalizedEmail))
        {
            errors.Add(new ValidationError("email", "E-posta adresi boş olamaz."));
        }
        else if (normalizedEmail.Length > AuthenticationService.MaxEmailLength)
        {
            // Girişte kabul edilmeyen uzunlukta bir hesap oluşturulmaz.
            errors.Add(new ValidationError("email", "E-posta adresi çok uzun."));
        }
        else if (!IsWellFormedEmail(normalizedEmail))
        {
            errors.Add(new ValidationError("email", "E-posta adresi geçerli bir biçimde olmalıdır."));
        }

        if (PasswordPolicy.Validate(password) is { } passwordError)
        {
            errors.Add(passwordError);
        }

        return errors;
    }

    // E-posta biçim kuralı Entities'te (User kurucusu) tek yerdedir; burada yeniden yazılmaz, kurucu sınanır.
    private static bool IsWellFormedEmail(string email)
    {
        try
        {
            _ = new Admin(InitialAdminId, "biçim denetimi", email, PlaceholderHash);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
