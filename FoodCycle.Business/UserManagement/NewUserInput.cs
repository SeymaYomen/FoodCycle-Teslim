using FoodCycle.Entities.Users;

namespace FoodCycle.Business.UserManagement;

/// <summary>
/// Yönetici tarafından oluşturulacak hesabın bilgileri (DD-49). Kurum bilgisi (<see cref="OrganizationName"/>, <see cref="Address"/>,
/// <see cref="LocationX"/>, <see cref="LocationY"/>) yalnızca <see cref="UserRole.Donor"/> ve <see cref="UserRole.Recipient"/> için zorunludur;
/// <see cref="UserRole.Volunteer"/> ve <see cref="UserRole.Admin"/> için boş bırakılmalıdır. Ayrı bir kurum varlığı yoktur; kurum bilgisi
/// kullanıcı hesabının parçasıdır (<see cref="OrganizationUser"/>).
/// </summary>
/// <param name="Password">Başlangıç parolası; kırpılmaz, <c>PasswordPolicy</c>'ye uymalıdır. Yalnızca özeti saklanır.</param>
/// <param name="LocationX">Kurumun X koordinatı (birimsiz düzlem; DD-06).</param>
/// <param name="LocationY">Kurumun Y koordinatı.</param>
public sealed record NewUserInput(
    UserRole Role,
    string? Name,
    string? Email,
    string? Password,
    string? OrganizationName = null,
    string? Address = null,
    double? LocationX = null,
    double? LocationY = null)
{
    /// <summary>Parolanın kayıt çıktılarına (ör. hata ayıklama) sızmaması için metinsel gösterim parolayı içermez.</summary>
    public override string ToString() => $"NewUserInput {{ Role = {Role}, Email = {Email} }}";
}
