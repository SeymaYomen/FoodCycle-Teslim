using FoodCycle.AppHost;
using FoodCycle.Business.Common;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Architecture;
using FoodCycle.UI;

namespace FoodCycle.UI.Tests.Architecture;

/// <summary>
/// DD-47 / DD-48 katman sınırları: UI yalnızca Business ve Entities'e bağlıdır; DataAccess ve SQLite yalnızca bileşim noktasında (AppHost)
/// görünür; DevExpress yalnızca UI'dadır (PROJECT_BASELINE §2.1).
/// </summary>
[Trait("Katman", "Mimari")]
public sealed class UiArchitectureTests
{
    private static readonly string UiPath = typeof(AppServices).Assembly.Location;
    private static readonly string AppHostPath = typeof(StartupOptions).Assembly.Location;

    private static readonly string[] LowerLayers =
    [
        typeof(Permission).Assembly.Location,
        typeof(OperationResult).Assembly.Location,
        typeof(SqliteDataStore).Assembly.Location
    ];

    [Fact]
    public void UI_DataAccessVeSqliteDerlemelerineReferansVermez()
    {
        var references = MetadataInspector.GetAssemblyReferences(UiPath);

        Assert.DoesNotContain(references, name => name.StartsWith("FoodCycle.DataAccess", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, name => name.Contains("Sqlite", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("FoodCycle.Business", references);
        Assert.Contains("FoodCycle.Entities", references);
    }

    [Fact]
    public void UI_DevExpressBilesenleriniKullanir()
    {
        Assert.Contains(MetadataInspector.GetAssemblyReferences(UiPath), name => name.StartsWith("DevExpress.XtraGrid", StringComparison.Ordinal));
    }

    [Fact]
    public void AltKatmanlar_DevExpressVeUIyeBagliDegildir()
    {
        foreach (var path in LowerLayers)
        {
            var references = MetadataInspector.GetAssemblyReferences(path);
            Assert.DoesNotContain(references, name => name.StartsWith("DevExpress", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(references, name => name.StartsWith("FoodCycle.UI", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(references, name => name.StartsWith("FoodCycle.AppHost", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(references, name => name.StartsWith("System.Windows.Forms", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void AppHost_BilesimNoktasiOlarakDortProjeyeBaglanir()
    {
        var references = MetadataInspector.GetAssemblyReferences(AppHostPath);

        Assert.Contains("FoodCycle.UI", references);
        Assert.Contains("FoodCycle.Business", references);
        Assert.Contains("FoodCycle.DataAccess", references);
    }

    /// <summary>
    /// NFR-07: iş kuralları UI'de yazılmaz. Miktar hesabı, süre aşımı, görünüm durumu, eşleştirme, parola ve denetim kuralı sınıfları
    /// UI derlemesinde hiç kullanılmaz; ekran bunların sonuçlarını Business servislerinden alır. (İzin kontrolü yalnızca menü ve düğme
    /// görünürlüğü içindir; asıl yetki Business'ta yeniden denetlenir, bu yüzden <c>User</c>/<c>Permission</c> tipleri burada yasaklanmaz.)
    /// </summary>
    [Fact]
    public void UI_IsKuraliSiniflariniKullanmaz_NFR07()
    {
        string[] ruleTypes =
        [
            "QuantityLedger", "QuantitySnapshot", "ReservationPolicy", "ExpirationAssessment", "DonationStatusCalculator", "MatchingEngine",
            "IEligibilityRule", "IRankingRule", "PasswordPolicy", "PasswordHasher", "AuditEventFactory", "AllocationStatusClassifier",
            "EntityRebuilder", "FoodProduct"
        ];
        var usages = MetadataInspector.GetTypeReferences(UiPath);

        Assert.Contains(usages, usage => usage.Name == "DonationService");
        Assert.DoesNotContain(usages, usage => ruleTypes.Contains(usage.Name));
    }

    [Fact]
    public void UI_TipleriSqlTipiKullanmaz()
    {
        var usages = MetadataInspector.GetTypeReferences(UiPath);

        Assert.DoesNotContain(usages, usage => usage.Namespace.StartsWith("Microsoft.Data", StringComparison.Ordinal));
        Assert.DoesNotContain(usages, usage => usage.Namespace.StartsWith("System.Data.Common", StringComparison.Ordinal));
        Assert.DoesNotContain(usages, usage => usage.Namespace.StartsWith("FoodCycle.DataAccess", StringComparison.Ordinal));
    }
}
