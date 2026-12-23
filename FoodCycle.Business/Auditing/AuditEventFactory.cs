using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Users;

namespace FoodCycle.Business.Auditing;

/// <summary>
/// <see cref="AuditEvent"/> nesnelerini üretir (DD-38, DD-41, DD-43). Yalnızca nesne oluşturur: depoya yazmaz, saati okumaz
/// (<c>nowUtc</c> parametredir), Entities nesnelerini değiştirmez. Kaydetme ve işlemle aynı Unit of Work'te commit etme
/// çağıran servisin işidir.
/// </summary>
/// <remarks>
/// <see cref="Create"/> serbest bir açıklama kabul eder; bu metnin parola, parola özeti veya kişisel bilgi içermemesi
/// çağıran servisin sorumluluğudur ve fabrika bunu denetleyemez. Hassas veriden yalnızca sabit şablonlu üretim
/// metotlarının (şimdilik <see cref="ForUserActivation"/>) imzası ve metni korunur: bu metotlar ad, e-posta veya
/// parola özeti alamaz.
/// </remarks>
public static class AuditEventFactory
{
    /// <summary>Açıklamanın en fazla uzunluğu (UTF-16 kod birimi, <c>string.Length</c>).</summary>
    public const int MaxDescriptionLength = 500;

    /// <summary>Tanımlı bir varlık türü ve eylem için olay üretir.</summary>
    /// <exception cref="ArgumentException">
    /// Varlık türü veya eylem boş ya da tanımlı değilse; <paramref name="nowUtc"/> UTC değilse; açıklama boşsa veya
    /// <see cref="MaxDescriptionLength"/> karakteri aşıyorsa. Hata mesajları açıklama metnini içermez.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="entityId"/> veya <paramref name="actorId"/> pozitif değilse.</exception>
    public static AuditEvent Create(
        string entityType,
        int entityId,
        string action,
        int actorId,
        DateTime nowUtc,
        string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(entityId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId);

        if (!AuditEntityTypes.IsDefined(entityType))
        {
            throw new ArgumentException("Varlık türü tanımlı değildir.", nameof(entityType));
        }

        if (!AuditActions.IsDefined(action))
        {
            throw new ArgumentException("Eylem tanımlı değildir.", nameof(action));
        }

        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("İşlem zamanı UTC olmalıdır.", nameof(nowUtc));
        }

        if (description.Length > MaxDescriptionLength)
        {
            throw new ArgumentException(
                $"Açıklama en çok {MaxDescriptionLength} karakter olabilir.",
                nameof(description));
        }

        return new AuditEvent(entityType, entityId, action, actorId, nowUtc, description);
    }

    /// <summary>
    /// Kullanıcının etkinleştirilmesi veya pasifleştirilmesi olayı: <c>EntityType = User</c>, <c>EntityId</c> hedef
    /// kullanıcı, <c>ActorId</c> işlemi yapan yönetici. Açıklama sabit şablondan üretilir; hedefin adı, e-postası veya
    /// parola özeti hiçbir koşulda yer almaz (imza bunları almaz).
    /// </summary>
    /// <param name="activated"><c>true</c>: <c>Activate</c> (pasiften aktife); <c>false</c>: <c>Deactivate</c> (aktiften pasife).</param>
    /// <exception cref="ArgumentOutOfRangeException">Kimlikler pozitif değilse veya <paramref name="targetRole"/> tanımsızsa.</exception>
    /// <exception cref="ArgumentException"><paramref name="nowUtc"/> UTC değilse.</exception>
    public static AuditEvent ForUserActivation(
        int actorId,
        int targetUserId,
        UserRole targetRole,
        bool activated,
        DateTime nowUtc)
    {
        if (!Enum.IsDefined(targetRole))
        {
            throw new ArgumentOutOfRangeException(nameof(targetRole), "Kullanıcı rolü tanımlı değildir.");
        }

        var description = activated
            ? $"Hesap etkinleştirildi (rol: {targetRole}). Önceki durum: pasif; yeni durum: aktif."
            : $"Hesap pasifleştirildi (rol: {targetRole}). Önceki durum: aktif; yeni durum: pasif.";

        return Create(
            AuditEntityTypes.User,
            targetUserId,
            activated ? AuditActions.Activate : AuditActions.Deactivate,
            actorId,
            nowUtc,
            description);
    }

    /// <summary>
    /// Yönetici tarafından oluşturulan hesabın denetim olayı (DD-49): <c>User</c> / <c>Create</c>. Açıklama yalnızca rolü içerir; ad, e-posta,
    /// kurum, adres, parola ve parola özeti yazılmaz.
    /// </summary>
    public static AuditEvent ForUserCreation(int actorId, int newUserId, UserRole role, DateTime nowUtc)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), "Kullanıcı rolü tanımlı değildir.");
        }

        return Create(AuditEntityTypes.User, newUserId, AuditActions.Create, actorId, nowUtc, $"Hesap oluşturuldu (rol: {role}).");
    }
}
