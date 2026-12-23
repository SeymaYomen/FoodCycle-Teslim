using System.Globalization;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using FoodCycle.Business.Demo;
using FoodCycle.Entities.Users;

namespace FoodCycle.AppHost;

/// <summary>
/// Yeni oluşturulan demo hesaplarının giriş bilgilerini demo veri tabanı dosyasının yanındaki metin dosyasına yazar (DD-53). İsteğe bağlıdır
/// (<c>--demo-parola-dosyasi</c>); yalnızca demo veri tabanında çağrılır, üretim veri tabanı için hiçbir zaman parola dosyası yazılmaz.
/// Dosyanın erişim listesi devralınmaz: yalnızca geçerli Windows kullanıcısı okuyup yazabilir. Dosyanın yolu ve içeriği günlüğe yazılmaz;
/// yazma hatası yutulur (uygulama açılmaya devam eder). Veri tabanında parolaların yalnızca özeti saklanmaya devam eder.
/// </summary>
internal static class DemoCredentialsFile
{
    public const string FileName = "demo-hesaplari.txt";

    /// <summary>Dosyanın yolu: veri tabanı dosyasıyla aynı klasör.</summary>
    public static string PathFor(string databasePath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databasePath)) ?? ".", FileName);

    /// <summary>
    /// Giriş bilgilerini yazar ve dosyanın yolunu döndürür. Dosya varsa (ör. eksik demo hesapları sonradan eklendiyse) yeni bölüm sona eklenir,
    /// önceki parolalar silinmez. Yazılamazsa <c>null</c> döner; parolalar yine "Demo hesapları" penceresinde gösterilir.
    /// </summary>
    public static string? Write(string databasePath, IReadOnlyList<DemoCredential> credentials, DateTime localNow)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (credentials.Count == 0)
        {
            return null;
        }

        var path = PathFor(databasePath);
        var text = new StringBuilder();
        if (!File.Exists(path))
        {
            text.AppendLine("FoodCycle demo hesapları (yalnızca bu demo dosyası için; yerel deneme amaçlıdır, paylaşılmaz)");
            text.AppendLine("Veri tabanı: " + Path.GetFullPath(databasePath));
        }

        text.AppendLine();
        text.AppendLine("Oluşturulma: " + localNow.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture));
        var width = credentials.Max(c => c.Email.Length) + 4;
        foreach (var credential in credentials)
        {
            text.AppendLine(credential.Email.PadRight(width) + RoleName(credential.Role).PadRight(14) + credential.Password);
        }

        try
        {
            var file = new FileInfo(path);
            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: !file.Exists).GetBytes(text.ToString());
            using (var stream = file.Exists
                ? file.Open(FileMode.Append, FileAccess.Write, FileShare.None)
                : file.Create(FileMode.CreateNew, FileSystemRights.Write | FileSystemRights.ReadData, FileShare.None, 4096, FileOptions.None, OwnerOnly()))
            {
                stream.Write(bytes);
            }

            file.SetAccessControl(OwnerOnly());
            return path;
        }
        catch (Exception)
        {
            // Kolaylık özelliğidir; hata ayrıntısı (dosya yolu dahil) günlüğe yazılmaz, parolalar yine pencerede gösterilir.
            return null;
        }
    }

    /// <summary>Devralınan izinleri kaldırır; yalnızca geçerli Windows kullanıcısına tam erişim verir.</summary>
    internal static FileSecurity OwnerOnly()
    {
        var user = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("Windows kullanıcısı belirlenemedi.");
        var security = new FileSecurity();
        security.SetOwner(user);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }

    private static string RoleName(UserRole role) => role switch
    {
        UserRole.Admin => "Yönetici",
        UserRole.Donor => "Bağışçı",
        UserRole.Recipient => "Alıcı kurum",
        UserRole.Volunteer => "Gönüllü",
        _ => role.ToString()
    };
}
