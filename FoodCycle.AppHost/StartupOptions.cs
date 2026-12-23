using FoodCycle.DataAccess.Sqlite;

namespace FoodCycle.AppHost;

/// <summary>
/// Komut satırı seçenekleri. Varsayılan: üretim veri tabanı, <c>%LOCALAPPDATA%\FoodCycle\foodcycle.db</c>.
/// <c>--demo</c>: demo veri tabanı (<c>foodcycle-demo.db</c>) ve demo hesapları. <c>--database &lt;tam yol&gt;</c>: veri tabanı dosyasını açıkça
/// belirtir (ör. sunum veya deneme için ayrı dosya). <c>--demo-parola-dosyasi</c>: yalnızca <c>--demo</c> ile birlikte geçerlidir; yeni demo
/// hesaplarının parolalarını demo dosyasının yanındaki, yalnızca geçerli Windows kullanıcısının okuyabildiği metin dosyasına da yazar (DD-53).
/// </summary>
internal sealed record StartupOptions(SqliteDatabaseKind Kind, string DatabasePath, bool WriteDemoPasswordFile = false)
{
    public const string Usage = "Kullanım: FoodCycle.AppHost.exe [--demo [--demo-parola-dosyasi]] [--database <tam dosya yolu>]";

    public static StartupOptions Parse(IReadOnlyList<string> args, Func<SqliteDatabaseKind, string>? defaultPath = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        defaultPath ??= SqliteDatabaseLocation.GetDefaultPath;
        var kind = SqliteDatabaseKind.Production;
        string? path = null;
        var passwordFile = false;
        for (var index = 0; index < args.Count; index++)
        {
            switch (args[index])
            {
                case "--demo":
                    kind = SqliteDatabaseKind.Demo;
                    break;
                case "--demo-parola-dosyasi":
                    passwordFile = true;
                    break;
                case "--database":
                    if (index + 1 >= args.Count || string.IsNullOrWhiteSpace(args[index + 1]))
                    {
                        throw new ArgumentException("--database seçeneğinden sonra veri tabanı dosyasının tam yolu verilmelidir.\n" + Usage);
                    }

                    path = args[++index];
                    if (!Path.IsPathFullyQualified(path))
                    {
                        throw new ArgumentException("Veri tabanı yolu tam (mutlak) bir dosya yolu olmalıdır.\n" + Usage);
                    }

                    break;
                default:
                    throw new ArgumentException($"Tanınmayan seçenek: {args[index]}\n" + Usage);
            }
        }

        if (passwordFile && kind != SqliteDatabaseKind.Demo)
        {
            throw new ArgumentException("--demo-parola-dosyasi yalnızca --demo ile kullanılabilir; üretim veri tabanı için parola dosyası yazılmaz.\n" + Usage);
        }

        return new StartupOptions(kind, path ?? defaultPath(kind), passwordFile);
    }
}
