using System.Security.Cryptography;
using FoodCycle.Business.Security;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Business.Demo;

/// <summary>Yeni oluşturulan bir demo hesabın giriş bilgisi. Parola yalnızca bu sonuçta bir kez döner; veri tabanında yalnızca özeti tutulur.</summary>
public sealed record DemoCredential(string Email, UserRole Role, string Password);

/// <summary>Demo kullanıcı oluşturma sonucu.</summary>
/// <param name="Added">Bu çağrıda eklenen hesap sayısı.</param>
/// <param name="AlreadyPresent">E-postası zaten kayıtlı olduğu için atlanan hesap sayısı (yeniden çalıştırma çoğaltmaz).</param>
/// <param name="NewCredentials">Yalnızca bu çağrıda eklenen hesapların giriş bilgileri.</param>
public sealed record DemoSeedResult(int Added, int AlreadyPresent, IReadOnlyList<DemoCredential> NewCredentials);

/// <summary>
/// Demo kullanıcılarını oluşturur (P-17, DD-46). Business katmanındadır çünkü parola özetini <see cref="IPasswordHasher"/> üretir; veri tabanına
/// yalnızca <see cref="IUserSeeder"/> soyutlamasıyla yazar (DataAccess Business'a bağımlı olmaz).
/// </summary>
/// <remarks>
/// <para>
/// <b>Parolalar:</b> kaynak koda parola gömülmez. Her yeni hesap için kriptografik olarak rastgele bir parola üretilir, PBKDF2 ile özetlenir ve
/// açık metni yalnızca <see cref="DemoSeedResult.NewCredentials"/> içinde bir kez döner. Daha önce oluşturulmuş hesabın parolası yeniden
/// gösterilemez.
/// </para>
/// <para>
/// <b>Sınırlar:</b> yalnızca demo veri tabanına yazar (<see cref="IUserSeeder.IsDemoDatabase"/>); üretim veri tabanında istisna verir. İşlem
/// idempotenttir: e-postası kayıtlı demo hesabı yeniden oluşturulmaz veya değiştirilmez. Yalnızca kullanıcı hesapları oluşturulur; bağış, talep
/// ve tahsis gibi demo iş verisi oluşturulmaz. Saat okunmaz.
/// </para>
/// </remarks>
public sealed class DemoDataSeeder
{
    private const int PasswordLength = 16;

    // Karışabilecek karakterler (0/O, 1/l/I) çıkarılmıştır.
    private const string PasswordAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    private readonly IUnitOfWorkFactory _unitOfWorkFactory;
    private readonly IUserSeeder _seeder;
    private readonly IPasswordHasher _passwordHasher;

    public DemoDataSeeder(IUnitOfWorkFactory uowFactory, IUserSeeder seeder, IPasswordHasher passwordHasher)
    {
        ArgumentNullException.ThrowIfNull(uowFactory);
        ArgumentNullException.ThrowIfNull(seeder);
        ArgumentNullException.ThrowIfNull(passwordHasher);

        _unitOfWorkFactory = uowFactory;
        _seeder = seeder;
        _passwordHasher = passwordHasher;
    }

    /// <summary>Demo hesap tanımları: AT-01 kabul senaryosunun kurumları (Fırın, Aşevi, Öğrenci Merkezi), bir gönüllü ve bir Admin.</summary>
    public static IReadOnlyList<DemoAccount> Accounts { get; } =
    [
        new(UserRole.Donor, "Fırın Yetkilisi", "firin@foodcycle.example", "Güneş Fırını", "Çarşı Mahallesi", new Location(0, 0)),
        new(UserRole.Recipient, "Aşevi Yetkilisi", "asevi@foodcycle.example", "Umut Aşevi", "Merkez Mahallesi", new Location(3, 4)),
        new(UserRole.Recipient, "Öğrenci Merkezi Yetkilisi", "ogrenci@foodcycle.example", "Öğrenci Merkezi", "Kampüs", new Location(6, 8)),
        new(UserRole.Volunteer, "Gönüllü", "gonullu@foodcycle.example", null, null, null),
        new(UserRole.Admin, "Yönetici", "admin@foodcycle.example", null, null, null)
    ];

    /// <summary>Eksik demo hesaplarını oluşturur; var olanlara dokunmaz.</summary>
    /// <exception cref="InvalidOperationException">Veri tabanı demo veri tabanı değilse.</exception>
    /// <exception cref="StoreBusyException">Yazma kilidi zamanında alınamazsa.</exception>
    public DemoSeedResult SeedDemoUsers()
    {
        if (!_seeder.IsDemoDatabase)
        {
            throw new InvalidOperationException("Demo kullanıcıları yalnızca demo veri tabanına eklenebilir.");
        }

        List<DemoAccount> missing;
        int nextId;
        using (var unitOfWork = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read))
        {
            missing = Accounts.Where(account => unitOfWork.Users.GetByEmail(account.Email) is null).ToList();
            nextId = unitOfWork.Users.GetAll().Select(user => user.Id).DefaultIfEmpty(0).Max() + 1;
        }

        var users = new List<User>(missing.Count);
        var credentials = new List<(DemoCredential Credential, string Hash)>(missing.Count);
        foreach (var account in missing)
        {
            var password = RandomNumberGenerator.GetString(PasswordAlphabet, PasswordLength);
            var hash = _passwordHasher.Hash(password);
            users.Add(account.ToUser(nextId++, hash));
            credentials.Add((new DemoCredential(account.Email, account.Role, password), hash));
        }

        var added = _seeder.SeedUsersIfMissing(users);

        // Eşzamanlı başka bir çalıştırma aynı hesabı eklemiş olabilir: yalnızca gerçekten bu çağrıda yazılan hesapların parolası döner.
        using var check = _unitOfWorkFactory.Begin(UnitOfWorkMode.Read);
        var written = credentials
            .Where(c => check.Users.GetByEmail(c.Credential.Email)?.PasswordHash == c.Hash)
            .Select(c => c.Credential)
            .ToList();

        return new DemoSeedResult(added, Accounts.Count - added, written.AsReadOnly());
    }
}

/// <summary>Bir demo hesabın sabit tanımı (parola içermez).</summary>
public sealed record DemoAccount(
    UserRole Role,
    string Name,
    string Email,
    string? OrganizationName,
    string? Address,
    Location? Location)
{
    internal User ToUser(int id, string passwordHash) => Role switch
    {
        UserRole.Donor => new Donor(id, Name, Email, passwordHash, OrganizationName!, Address!, Location!.Value),
        UserRole.Recipient => new Recipient(id, Name, Email, passwordHash, OrganizationName!, Address!, Location!.Value),
        UserRole.Volunteer => new Volunteer(id, Name, Email, passwordHash),
        UserRole.Admin => new Admin(id, Name, Email, passwordHash),
        _ => throw new InvalidOperationException("Tanımsız demo rolü.")
    };
}
