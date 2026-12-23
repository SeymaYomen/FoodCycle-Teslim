using FoodCycle.Entities.Users;

namespace FoodCycle.DataAccess.Abstractions;

/// <summary>
/// Kullanıcı erişimi (DD-41, DD-49). Halka açık kayıt yoktur (FR-01): <c>Add</c> yalnızca Business'taki yetkili yönetici işleminden
/// (<c>UserManagementService.CreateUser</c>) çağrılır; yetki denetimi Business'tadır. Kullanıcı silme yoktur.
/// </summary>
public interface IUserRepository
{
    /// <summary>Kimliğe göre kullanıcıyı (rolüne uygun somut tipte) döndürür; yoksa <c>null</c>.</summary>
    User? GetById(int id);

    /// <summary>E-postaya göre kullanıcıyı döndürür; yoksa <c>null</c>.</summary>
    /// <remarks>
    /// Karşılaştırma büyük/küçük harfe duyarsız ve çalışma kültüründen bağımsızdır (DD-43 P-14): ör. <c>tr-TR</c>
    /// kültüründe de <c>I</c> ile <c>i</c> eşleşir. Döndürülen nesne e-postayı saklandığı yazımıyla taşır. Kırpma
    /// çağıranın işidir. Her uygulama bu davranışı sağlamalıdır. SQLite'ın <c>NOCASE</c> sıralaması yalnızca ASCII
    /// harflerini eşler; ASCII dışı harfler (ör. <c>Ç</c>/<c>ç</c>) Faz 4'te ayrıca ele alınacaktır.
    /// </remarks>
    User? GetByEmail(string email);

    IReadOnlyList<User> GetAll();

    /// <summary>Kullanıcının değişebilir durumunu (<see cref="User.IsActive"/>) kalıcılaştırır (FR-04).</summary>
    void Update(User user);

    /// <summary>
    /// Yeni bir kullanıcıyı kaydeder (DD-49). Kullanıcının <c>Id</c> değeri 0 olmalıdır. Dönen örnek kalıcı kimlikli <b>yeni</b> bir örnektir;
    /// verilen örnek değişmez. E-posta, mevcut bir hesapla büyük/küçük harfe duyarsız (P-14) çakışıyorsa hiçbir şey yazılmaz ve
    /// <see cref="InvalidOperationException"/> fırlatılır; Business çakışmayı aynı yazma iş biriminde önceden denetler.
    /// </summary>
    /// <exception cref="ArgumentException"><c>Id</c> 0 değilse.</exception>
    /// <exception cref="InvalidOperationException">İş birimi yazma modunda değilse veya e-posta kayıtlıysa.</exception>
    User Add(User user);
}
