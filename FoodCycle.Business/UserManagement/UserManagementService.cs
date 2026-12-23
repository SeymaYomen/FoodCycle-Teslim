using FoodCycle.Business.Auditing;
using FoodCycle.Business.Authentication;
using FoodCycle.Business.Common;
using FoodCycle.Business.Security;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.Validation;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Business.UserManagement;

/// <summary>
/// Kullanıcı oluşturma, etkinleştirme, pasifleştirme ve listeleme (FR-02…FR-04, FR-25, BR-15, BR-17, BR-18, DD-11, DD-41, DD-43, DD-49).
/// </summary>
/// <remarks>
/// <para>
/// Her işlem aktörü kendi iş birimi içinde yeniden yükler; aktör aktif olmalı ve <see cref="Permission.ManageUsers"/>
/// izni bulunmalıdır. Durum değişikliği ile denetim olayı aynı <c>Write</c> iş biriminde yazılır ve tek
/// <c>Commit</c> ile kalıcılaşır; reddedilen işlemler ve listeleme hiçbir şey yazmaz.
/// </para>
/// <para>
/// Pasifleştirme, kullanıcının mevcut tahsislerini veya teslimatlarını iptal etmez ya da değiştirmez (P-13). En az bir
/// aktif Admin kalması, Admin'in kendini pasifleştirememesi ve <c>Write</c> iş birimlerinin sıralı olmasından doğar
/// (P-12); gerçek eşzamanlılık güvencesi veritabanı uygulamasına aittir.
/// </para>
/// </remarks>
public sealed class UserManagementService
{
    private const string PermissionMessage = "Kullanıcı yönetimi için yetkiniz yok.";
    private const string TargetNotFoundMessage = "Kullanıcı bulunamadı.";
    private const string SelfDeactivationMessage = "Kendi hesabınızı pasifleştiremezsiniz.";
    private const string AlreadyActiveMessage = "Kullanıcı zaten aktif.";
    private const string AlreadyInactiveMessage = "Kullanıcı zaten pasif.";
    private const string CreateValidationMessage = "Hesap bilgileri geçersiz. Lütfen işaretli alanları düzeltin.";
    private const string DuplicateEmailMessage = "Bu e-posta adresiyle kayıtlı bir hesap var.";
    private const string OrganizationRequiredMessage = "Bağışçı ve alıcı kurum hesapları için bu alan zorunludur.";
    private const string OrganizationNotAllowedMessage = "Gönüllü ve yönetici hesaplarında kurum bilgisi girilmez.";
    private const int MaxNameLength = 200;
    private const int MaxOrganizationTextLength = 300;

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly TimeProvider _timeProvider;
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>Varsayılan <see cref="PasswordHasher"/> ile kurar.</summary>
    public UserManagementService(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider)
        : this(uowFactory, timeProvider, new PasswordHasher())
    {
    }

    public UserManagementService(IUnitOfWorkFactory uowFactory, TimeProvider timeProvider, IPasswordHasher passwordHasher)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(passwordHasher);

        _unitOfWorkFactory = uowFactory;
        _timeProvider = timeProvider;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// Yeni bir hesap oluşturur ve kalıcı kimliğini döndürür (DD-49). Yalnızca aktif ve <see cref="Permission.ManageUsers"/> izni olan aktör
    /// (Admin) kullanabilir; halka açık kayıt yoktur. Admin dahil her rol oluşturulabilir. Hesap ve <c>User</c>/<c>Create</c> denetim olayı aynı
    /// <c>Write</c> iş biriminde yazılır ve tek <c>Commit</c> ile kalıcılaşır; herhangi bir adım başarısız olursa hiçbir şey yazılmaz.
    /// </summary>
    /// <remarks>
    /// Sıra: okuma iş biriminde ön kontrol (aktör yeniden yüklenir, alan doğrulaması, e-posta benzersizliği; reddedilen istek için özet
    /// üretilmez) → yazma kilidi dışında parola özeti → yazma iş biriminde aynı kontrollerin yeniden yapılması (P-14) → ekleme → denetim
    /// olayı → commit. Parola kırpılmaz; yalnızca özeti saklanır. Başlangıç parolasının kullanıcıya iletilmesi uygulama dışındadır ve
    /// parola değiştirme işlevi yoktur (DD-49 sınırlaması). Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>Validation</c>
    /// (alanlar: <c>role</c>, <c>name</c>, <c>email</c>, <c>password</c>, <c>organizationName</c>, <c>address</c>, <c>location</c>),
    /// <c>StoreBusy</c>.
    /// </remarks>
    public OperationResult<int> CreateUser(int actorId, NewUserInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var email = input.Email?.Trim();

        try
        {
            // 1. Ön kontrol (okuma iş birimi): reddedilecek istek yazma kilidi alınmadan ve parola özeti üretilmeden elenir.
            using (var check = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read))
            {
                if (CheckCreation(check, actorId, input, email) is { } error)
                {
                    return OperationResult<int>.Failure(error);
                }
            }

            // 2. PBKDF2 özeti maliyetlidir; yazma kilidi dışında üretilir (InitialSetupService ile aynı sıra).
            var passwordHash = _passwordHasher.Hash(input.Password!);

            // 3. Yazma iş birimi: yetki ve e-posta benzersizliği kilit altında yeniden denetlenir, çünkü iki aşama arasında değişmiş olabilir.
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Write);
            if (CheckCreation(unitOfWork, actorId, input, email) is { } writeError)
            {
                return OperationResult<int>.Failure(writeError);
            }

            var actor = unitOfWork.Users.GetById(actorId);
            var user = BuildUser(input, email!, passwordHash);
            var created = unitOfWork.Users.Add(user);
            unitOfWork.AuditEvents.Add(AuditEventFactory.ForUserCreation(actor!.Id, created.Id, created.Role, nowUtc));
            unitOfWork.Commit();
            return OperationResult<int>.Success(created.Id);
        }
        catch (StoreBusyException)
        {
            return OperationResult<int>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>
    /// Pasif kullanıcıyı etkinleştirir. Hata kodları: <c>PermissionDenied</c>, <c>InactiveUser</c> (aktör pasif),
    /// <c>NotFound</c>, <c>InvalidState</c> (hedef zaten aktif), <c>StoreBusy</c>.
    /// </summary>
    public OperationResult Activate(int actorId, int targetUserId) =>
        ChangeActivation(actorId, targetUserId, activate: true);

    /// <summary>
    /// Aktif kullanıcıyı pasifleştirir. Hata kodları: <c>PermissionDenied</c> (yetkisiz aktör),
    /// <c>InactiveUser</c> (aktör pasif), <c>NotFound</c>, <c>InvalidState</c> (hedef zaten pasif veya Admin kendi hesabını pasifleştiriyor), <c>StoreBusy</c>.
    /// </summary>
    public OperationResult Deactivate(int actorId, int targetUserId) =>
        ChangeActivation(actorId, targetUserId, activate: false);

    /// <summary>
    /// Bütün kullanıcıları (pasifler dahil) kimlik sırasıyla döndürür. Yalnızca <c>Read</c> iş birimi kullanır. Hata
    /// kodları: <c>PermissionDenied</c>, <c>InactiveUser</c>, <c>StoreBusy</c>.
    /// </summary>
    public OperationResult<IReadOnlyList<UserSummary>> ListUsers(int actorId)
    {
        try
        {
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);

            if (ActorAuthorization.Check(unitOfWork.Users.GetById(actorId), Permission.ManageUsers, PermissionMessage) is { } actorError)
            {
                return OperationResult<IReadOnlyList<UserSummary>>.Failure(actorError);
            }

            IReadOnlyList<UserSummary> summaries = unitOfWork.Users.GetAll()
                .Select(user => new UserSummary(user.Id, user.Name, user.Email, user.Role, user.IsActive))
                .ToList()
                .AsReadOnly();

            return OperationResult<IReadOnlyList<UserSummary>>.Success(summaries);
        }
        catch (StoreBusyException)
        {
            return OperationResult<IReadOnlyList<UserSummary>>.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    private OperationResult ChangeActivation(int actorId, int targetUserId, bool activate)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            // Commit edilmeden çıkılan her yol (red veya istisna) iş birimi atılınca geri alınır.
            using var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Write);

            var actor = unitOfWork.Users.GetById(actorId);
            if (ActorAuthorization.Check(actor, Permission.ManageUsers, PermissionMessage) is { } actorError)
            {
                return OperationResult.Failure(actorError);
            }

            var target = unitOfWork.Users.GetById(targetUserId);
            if (target is null)
            {
                return OperationResult.Failure(BusinessErrorCode.NotFound, TargetNotFoundMessage);
            }

            if (!activate && target.Id == actor!.Id)
            {
                return OperationResult.Failure(BusinessErrorCode.InvalidState, SelfDeactivationMessage);
            }

            if (target.IsActive == activate)
            {
                return OperationResult.Failure(
                    BusinessErrorCode.InvalidState,
                    activate ? AlreadyActiveMessage : AlreadyInactiveMessage);
            }

            if (activate)
            {
                target.Activate();
            }
            else
            {
                target.Deactivate();
            }

            unitOfWork.Users.Update(target);
            unitOfWork.AuditEvents.Add(
                AuditEventFactory.ForUserActivation(actor!.Id, target.Id, target.Role, activate, nowUtc));
            unitOfWork.Commit();

            return OperationResult.Success();
        }
        catch (StoreBusyException)
        {
            return OperationResult.Failure(BusinessErrorCode.StoreBusy, CommonMessages.StoreBusy);
        }
    }

    /// <summary>Hesap oluşturma koşulları: aktörün yetkisi, girdinin doğruluğu ve e-postanın kayıtlı olmaması (P-14). Hata yoksa null.</summary>
    private static BusinessError? CheckCreation(IUnitOfWork unitOfWork, int actorId, NewUserInput input, string? email)
    {
        var actor = unitOfWork.Users.GetById(actorId);
        if (ActorAuthorization.Check(actor, Permission.ManageUsers, PermissionMessage) is { } actorError)
        {
            return actorError;
        }

        var errors = ValidateNewUser(input, email);
        if (errors.Count == 0 && unitOfWork.Users.GetByEmail(email!) is not null)
        {
            errors.Add(new ValidationError("email", DuplicateEmailMessage));
        }

        return errors.Count > 0 ? new BusinessError(BusinessErrorCode.Validation, CreateValidationMessage, errors) : null;
    }

    private static List<ValidationError> ValidateNewUser(NewUserInput input, string? email)
    {
        var errors = new List<ValidationError>();

        if (!Enum.IsDefined(input.Role))
        {
            errors.Add(new ValidationError("role", "Rol seçilmelidir."));
        }

        if (string.IsNullOrWhiteSpace(input.Name))
        {
            errors.Add(new ValidationError("name", "Ad boş olamaz."));
        }
        else if (input.Name.Trim().Length > MaxNameLength)
        {
            errors.Add(new ValidationError("name", $"Ad en çok {MaxNameLength} karakter olabilir."));
        }

        if (string.IsNullOrEmpty(email))
        {
            errors.Add(new ValidationError("email", "E-posta adresi boş olamaz."));
        }
        else if (email.Length > AuthenticationService.MaxEmailLength)
        {
            errors.Add(new ValidationError("email", "E-posta adresi çok uzun."));
        }
        else if (!IsWellFormedEmail(email))
        {
            errors.Add(new ValidationError("email", "E-posta adresi geçerli bir biçimde olmalıdır."));
        }

        if (PasswordPolicy.Validate(input.Password) is { } passwordError)
        {
            errors.Add(passwordError);
        }

        var isOrganization = input.Role is UserRole.Donor or UserRole.Recipient;
        if (isOrganization)
        {
            ValidateOrganizationText(errors, "organizationName", input.OrganizationName);
            ValidateOrganizationText(errors, "address", input.Address);
            if (input.LocationX is not { } x || input.LocationY is not { } y)
            {
                errors.Add(new ValidationError("location", OrganizationRequiredMessage));
            }
            else if (!double.IsFinite(x) || !double.IsFinite(y))
            {
                // Location değer nesnesinin kuralı (sonlu sayı); ek sınır tanımlanmamıştır.
                errors.Add(new ValidationError("location", "Koordinatlar sonlu sayılar olmalıdır."));
            }
        }
        else if (Enum.IsDefined(input.Role)
                 && (!string.IsNullOrWhiteSpace(input.OrganizationName) || !string.IsNullOrWhiteSpace(input.Address)
                     || input.LocationX is not null || input.LocationY is not null))
        {
            errors.Add(new ValidationError("organizationName", OrganizationNotAllowedMessage));
        }

        return errors;
    }

    private static void ValidateOrganizationText(List<ValidationError> errors, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new ValidationError(field, OrganizationRequiredMessage));
        }
        else if (value.Trim().Length > MaxOrganizationTextLength)
        {
            errors.Add(new ValidationError(field, $"Bu alan en çok {MaxOrganizationTextLength} karakter olabilir."));
        }
    }

    // Doğrulanmış girdiden somut rol nesnesi kurulur; kimlik 0'dır, kalıcı kimliği depo atar. Rol nesnesi seçimi kalıtım hiyerarşisine dayanır.
    private static User BuildUser(NewUserInput input, string email, string passwordHash) => input.Role switch
    {
        UserRole.Donor => new Donor(0, input.Name!, email, passwordHash, input.OrganizationName!, input.Address!,
            new Location(input.LocationX!.Value, input.LocationY!.Value)),
        UserRole.Recipient => new Recipient(0, input.Name!, email, passwordHash, input.OrganizationName!, input.Address!,
            new Location(input.LocationX!.Value, input.LocationY!.Value)),
        UserRole.Volunteer => new Volunteer(0, input.Name!, email, passwordHash),
        UserRole.Admin => new Admin(0, input.Name!, email, passwordHash),
        _ => throw new ArgumentOutOfRangeException(nameof(input), "Tanımsız rol.")
    };

    // E-posta biçim kuralı Entities'teki User kurucusundadır; burada yeniden yazılmaz, kurucu sınanır.
    private static bool IsWellFormedEmail(string email)
    {
        try
        {
            _ = new Volunteer(0, "biçim denetimi", email, "biçim-denetimi");
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
