using FoodCycle.Business.Common;
using FoodCycle.DataAccess.Abstractions;

namespace FoodCycle.Tests.Architecture;

/// <summary>
/// DD-41: Business somut SQLite tiplerine ve <c>DataAccess.Abstractions</c> dışındaki DataAccess tiplerine bağımlı olmaz.
/// Business, Tests ve UI derleme sınıf yolunda SQLite paketi geçişli olarak görünür; bu testler görünürlüğü değil fiili
/// tip kullanımını denetler.
/// </summary>
public class BusinessDependencyTests
{
    private static readonly string BusinessPath = typeof(OperationResult).Assembly.Location;
    private static readonly string TestsPath = typeof(BusinessDependencyTests).Assembly.Location;

    private static readonly string[] ForbiddenAssemblyPrefixes =
        ["Microsoft.Data.Sqlite", "SQLitePCLRaw", "System.Data.SQLite"];

    [Fact]
    public void Business_SqliteDerlemelerineReferansVermez()
    {
        var ihlaller = MetadataInspector.GetAssemblyReferences(BusinessPath)
            .Where(ad => ForbiddenAssemblyPrefixes.Any(onek => ad.StartsWith(onek, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(ihlaller);
    }

    [Fact]
    public void Business_DataAccessTipleriniYalnizcaAbstractionsAdAlanindanKullanir()
    {
        var ihlaller = MetadataInspector.GetTypeReferences(BusinessPath)
            .Where(tip => tip.AssemblyName == "FoodCycle.DataAccess")
            .Where(tip => tip.Namespace != "FoodCycle.DataAccess.Abstractions")
            .Select(tip => $"{tip.Namespace}.{tip.Name}")
            .ToList();

        Assert.Empty(ihlaller);
    }

    [Fact]
    public void Business_SqliteTiplerineTipReferansiVermez()
    {
        var ihlaller = MetadataInspector.GetTypeReferences(BusinessPath)
            .Where(tip => ForbiddenAssemblyPrefixes.Any(onek => tip.AssemblyName.StartsWith(onek, StringComparison.OrdinalIgnoreCase)))
            .Select(tip => $"{tip.Namespace}.{tip.Name}")
            .ToList();

        Assert.Empty(ihlaller);
    }

    // --- Pozitif kontrol: denetleyici gerçekten referans okuyor mu? (Business henüz DataAccess tipi kullanmadığı için
    // yukarıdaki testler boşuna geçebilir; aynı araç Tests derlemesinde bilinen referansları bulmalıdır.) ---

    [Fact]
    public void PozitifKontrol_DerlemeReferanslariniOkur()
    {
        var referanslar = MetadataInspector.GetAssemblyReferences(TestsPath);

        Assert.Contains("FoodCycle.Business", referanslar);
        Assert.Contains("FoodCycle.DataAccess", referanslar);
        Assert.Contains("FoodCycle.Entities", referanslar);
    }

    [Fact]
    public void PozitifKontrol_TipReferanslariniAdAlaniylaOkur()
    {
        var tipler = MetadataInspector.GetTypeReferences(TestsPath);

        Assert.Contains(tipler, tip =>
            tip.AssemblyName == "FoodCycle.Business" && tip.Namespace == "FoodCycle.Business.Common" && tip.Name == nameof(OperationResult));
        Assert.Contains(tipler, tip =>
            tip.AssemblyName == "FoodCycle.DataAccess" && tip.Namespace == "FoodCycle.DataAccess.Abstractions" && tip.Name == nameof(IUnitOfWork));
    }
}
