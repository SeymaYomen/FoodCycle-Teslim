using FoodCycle.Entities.Users;

namespace FoodCycle.Business.Common;

/// <summary>Görüntüleme işlemlerinde aktörün hangi kayıtları görebileceği.</summary>
internal enum RecordScope
{
    /// <summary>Yalnızca kendi kayıtları (ör. <see cref="Permission.ViewOwnDonations"/>).</summary>
    Own,

    /// <summary>Bütün kayıtlar (<see cref="Permission.ViewAllRecords"/>).</summary>
    All
}

/// <summary>
/// Servislerin ortak aktör denetimi (FR-02, FR-03, BR-15, DD-41 madde 5, DD-43). Aktör her işlemde depodan yeniden
/// yüklenir; yetki kanıtı olarak yalnızca bu yüklenen kullanıcı kullanılır, girişte hesaplanan izin kümesi kullanılmaz.
/// Bu sınıf yalnızca denetler: depo okumaz, hiçbir şey yazmaz.
/// </summary>
internal static class ActorAuthorization
{
    private const string UnknownActorMessage = "Bu işlem için yetkiniz yok.";
    private const string InactiveActorMessage = "Hesabınız pasif durumda. Bu işlemi yapamazsınız.";

    /// <summary>
    /// Aktör yoksa (<c>PermissionDenied</c>), pasifse (<c>InactiveUser</c>) veya <paramref name="permission"/> izni yoksa
    /// (<c>PermissionDenied</c>) hata döndürür; uygunsa <c>null</c>.
    /// </summary>
    public static BusinessError? Check(User? actor, Permission permission, string deniedMessage) =>
        CheckActive(actor) ?? (actor!.CanPerform(permission)
            ? null
            : new BusinessError(BusinessErrorCode.PermissionDenied, deniedMessage));

    /// <summary>
    /// Görüntüleme kapsamını belirler: aktör aktifse ve <see cref="Permission.ViewAllRecords"/> izni varsa bütün kayıtlar,
    /// yoksa <paramref name="ownPermission"/> izni varsa yalnızca kendi kayıtları; ikisi de yoksa hata.
    /// </summary>
    public static (BusinessError? Error, RecordScope Scope) ResolveReadScope(
        User? actor,
        Permission ownPermission,
        string deniedMessage)
    {
        if (CheckActive(actor) is { } inactive)
        {
            return (inactive, RecordScope.Own);
        }

        if (actor!.CanPerform(Permission.ViewAllRecords))
        {
            return (null, RecordScope.All);
        }

        return actor.CanPerform(ownPermission)
            ? (null, RecordScope.Own)
            : (new BusinessError(BusinessErrorCode.PermissionDenied, deniedMessage), RecordScope.Own);
    }

    /// <summary>Aktör yoksa (<c>PermissionDenied</c>) veya pasifse (<c>InactiveUser</c>) hata; uygunsa <c>null</c>. İzin denetlemez.</summary>
    public static BusinessError? CheckActive(User? actor)
    {
        if (actor is null)
        {
            return new BusinessError(BusinessErrorCode.PermissionDenied, UnknownActorMessage);
        }

        return actor.IsActive
            ? null
            : new BusinessError(BusinessErrorCode.InactiveUser, InactiveActorMessage);
    }
}
