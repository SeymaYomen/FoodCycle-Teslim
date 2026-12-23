namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// Üretim ve demo veri tabanı dosyalarının varsayılan konumu. Yol, çalışma zamanında kullanıcının yerel uygulama verisi klasöründen
/// (<c>%LOCALAPPDATA%\FoodCycle</c>) türetilir; kaynak koda kişisel bir yol gömülmez. Üretim ve demo ayrı dosyalardır. Bu sınıf
/// dosya veya klasör oluşturmaz; testler bu konumları kullanmaz (testler geçici klasörde izole veri tabanı açar).
/// </summary>
public static class SqliteDatabaseLocation
{
    public const string ApplicationFolderName = "FoodCycle";
    public const string ProductionFileName = "foodcycle.db";
    public const string DemoFileName = "foodcycle-demo.db";

    /// <exception cref="InvalidOperationException">İşletim sistemi yerel uygulama verisi klasörünü bildirmezse.</exception>
    public static string GetDefaultPath(SqliteDatabaseKind kind)
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrWhiteSpace(root))
        {
            throw new InvalidOperationException("Yerel uygulama verisi klasörü belirlenemedi; veri tabanı yolu açıkça verilmelidir.");
        }

        var fileName = kind switch
        {
            SqliteDatabaseKind.Production => ProductionFileName,
            SqliteDatabaseKind.Demo => DemoFileName,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Tanımsız veri tabanı türü.")
        };

        return Path.Combine(root, ApplicationFolderName, fileName);
    }
}
