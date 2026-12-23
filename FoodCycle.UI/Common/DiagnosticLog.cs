using System.Globalization;
using System.Text;

namespace FoodCycle.UI.Common;

/// <summary>
/// Beklenmeyen istisnaları kullanıcıya göstermeden yerel bir teşhis dosyasına yazar (<c>%LOCALAPPDATA%\FoodCycle\logs</c>). Kullanıcı girdisi,
/// parola veya parola özeti yazılmaz: yalnızca istisna türü, iletisi ve yığın izi kaydedilir; Business ve DataAccess istisna iletilerine
/// gizli bilgi koymaz. Yazma başarısız olursa uygulama etkilenmez.
/// </summary>
internal static class DiagnosticLog
{
    public static string Directory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "FoodCycle",
        "logs");

    public static void Write(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var path = Path.Combine(Directory, $"hata-{DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");
            var entry = new StringBuilder()
                .Append(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)).Append(" UTC").AppendLine()
                .AppendLine(exception.ToString())
                .AppendLine(new string('-', 60))
                .ToString();
            File.AppendAllText(path, entry, Encoding.UTF8);
        }
        catch (Exception logException) when (logException is IOException or UnauthorizedAccessException)
        {
            // Teşhis kaydı yazılamazsa kullanıcıya gösterilen genel mesaj değişmez.
        }
    }
}
