namespace FoodCycle.Entities.Users;

/// <summary>
/// Sistemdeki bütün kullanıcıların soyut temel sınıfı. Kimlik, ad, hesap bilgileri, aktiflik
/// ve rol tabanlı yetki sözleşmesini taşır (baseline §5, DD-09, DD-11).
/// </summary>
/// <remarks>
/// <see cref="CanPerform"/> yalnızca rol tabanlı izin ve hesabın aktifliğini denetler. Kayıt sahipliği
/// ve oturum doğrulaması Business katmanının sorumluluğundadır (BR-15).
/// </remarks>
public abstract class User
{
    /// <param name="id">0: henüz kalıcı olarak kaydedilmemiş; pozitif: kalıcı kimlik.</param>
    /// <param name="passwordHash">Parolanın özeti; düz metin parola değildir. Özetleme ve doğrulama bu sınıfın işi değildir.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> negatifse.</exception>
    /// <exception cref="ArgumentException">Ad, e-posta veya parola özeti boşsa ya da e-posta biçimi geçersizse.</exception>
    protected User(int id, string name, string email, string passwordHash, bool isActive = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        string normalizedEmail = email.Trim();
        if (!IsWellFormedEmail(normalizedEmail))
        {
            throw new ArgumentException("E-posta adresi geçerli bir biçimde olmalıdır.", nameof(email));
        }

        Id = id;
        Name = name.Trim();
        Email = normalizedEmail;
        PasswordHash = passwordHash;
        IsActive = isActive;
    }

    /// <summary>0: henüz kalıcı olarak kaydedilmemiş; pozitif: kalıcı kimlik. Oluşturulduktan sonra değiştirilemez.</summary>
    public int Id { get; }

    public string Name { get; }

    public string Email { get; }

    /// <summary>Parola özeti. Düz metin parola saklanmaz (BR-17).</summary>
    public string PasswordHash { get; }

    /// <summary>Rol, somut alt sınıfın türünden gelir ve dışarıdan değiştirilemez.</summary>
    public abstract UserRole Role { get; }

    /// <summary>
    /// Hesabın aktiflik durumu (DD-11). Pasif kullanıcı hiçbir izne sahip değildir. Durum yalnızca
    /// <see cref="Activate"/> ve <see cref="Deactivate"/> ile değiştirilir.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>Hesabı etkinleştirir; zaten aktifse bir şey değişmez.</summary>
    /// <remarks>
    /// Bu metot bir yetkilendirme mekanizması değildir: yalnızca durumu değiştirir. Bir hesabı
    /// etkinleştirme yetkisinin (<see cref="Permission.ManageUsers"/>, rol, sahiplik) denetimi
    /// ve işlem kaydı Business katmanında yapılacaktır (BR-15, DD-11).
    /// </remarks>
    public void Activate() => IsActive = true;

    /// <summary>Hesabı pasifleştirir; zaten pasifse bir şey değişmez. Pasif hesap hiçbir izne sahip olmaz.</summary>
    /// <remarks>
    /// Bu metot bir yetkilendirme mekanizması değildir: yalnızca durumu değiştirir. Bir hesabı
    /// pasifleştirme yetkisinin (<see cref="Permission.ManageUsers"/>, rol, sahiplik) denetimi
    /// ve işlem kaydı Business katmanında yapılacaktır (BR-15, DD-11).
    /// </remarks>
    public void Deactivate() => IsActive = false;

    /// <summary>Alt sınıfın rolüne verilen izinler (DD-09).</summary>
    protected abstract IReadOnlySet<Permission> GrantedPermissions { get; }

    /// <summary>Kullanıcı aktifse ve izin rolüne verilmişse true döner.</summary>
    public bool CanPerform(Permission permission) => IsActive && GrantedPermissions.Contains(permission);

    // Basit yapısal denetim: boşluk yok, tek '@', boş olmayan yerel kısım, noktalı alan adı.
    // Tam RFC doğrulaması değildir.
    private static bool IsWellFormedEmail(string email)
    {
        if (email.Any(char.IsWhiteSpace))
        {
            return false;
        }

        int at = email.IndexOf('@');
        if (at <= 0 || at != email.LastIndexOf('@'))
        {
            return false;
        }

        string domain = email[(at + 1)..];
        int dot = domain.LastIndexOf('.');
        return dot > 0 && dot < domain.Length - 1;
    }
}
