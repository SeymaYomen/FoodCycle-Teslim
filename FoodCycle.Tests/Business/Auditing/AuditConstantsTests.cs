using System.Reflection;
using FoodCycle.Business.Auditing;

namespace FoodCycle.Tests.Business.Auditing;

/// <summary>DD-38, DD-41 madde 8: kapalı, sabit eylem ve varlık türü adları.</summary>
public class AuditConstantsTests
{
    // Testin bağımsız beklentisi: DD-41'deki liste, sabitlerden türetilmez.
    private static readonly string[] BeklenenEylemler =
    [
        "Create", "Propose", "Accept", "Reject", "Assign", "PickUp", "DropOff", "Confirm", "Cancel", "Expire",
        "CloseFailedDelivery", "ReportDeliveryProblem", "CloseNeedRequest", "Activate", "Deactivate"
    ];

    private static readonly string[] BeklenenTurler = ["User", "Donation", "NeedRequest", "Allocation", "Delivery"];

    private static string[] Sabitler(Type tip) =>
        tip.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToArray();

    private static string[] SabitAdlari(Type tip) =>
        tip.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => f.Name)
            .ToArray();

    // ---------- AuditActions ----------

    [Fact]
    public void AuditActions_15EylemiAynenTanimlar()
    {
        Assert.Equal(15, BeklenenEylemler.Length);
        Assert.Equal(BeklenenEylemler.OrderBy(e => e, StringComparer.Ordinal), Sabitler(typeof(AuditActions)).OrderBy(e => e, StringComparer.Ordinal));
    }

    [Fact]
    public void AuditActions_All_DD41SirasiylaButunEylemleriVerir_TekrarYoktur()
    {
        Assert.Equal(BeklenenEylemler, AuditActions.All);
        Assert.Equal(AuditActions.All.Count, AuditActions.All.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void AuditActions_SabitAdlariDegerleriyleAyni()
    {
        var alanlar = typeof(AuditActions).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral);

        foreach (var alan in alanlar)
        {
            Assert.Equal(alan.Name, (string)alan.GetRawConstantValue()!);
        }

        Assert.Equal(15, SabitAdlari(typeof(AuditActions)).Length);
    }

    [Theory]
    [InlineData("Create")]
    [InlineData("Deactivate")]
    [InlineData("CloseFailedDelivery")]
    public void AuditActions_IsDefined_TanimliEylemiTanir(string eylem)
    {
        Assert.True(AuditActions.IsDefined(eylem));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("create")]
    [InlineData("CREATE")]
    [InlineData("Create ")]
    [InlineData(" Create")]
    [InlineData("Login")]
    [InlineData("Delete")]
    [InlineData("Update")]
    public void AuditActions_IsDefined_TanimsizVeBicimiBozukDegerleriReddeder(string? eylem)
    {
        Assert.False(AuditActions.IsDefined(eylem));
    }

    // ---------- AuditEntityTypes ----------

    [Fact]
    public void AuditEntityTypes_5TuruAynenTanimlar()
    {
        Assert.Equal(BeklenenTurler.OrderBy(e => e, StringComparer.Ordinal), Sabitler(typeof(AuditEntityTypes)).OrderBy(e => e, StringComparer.Ordinal));
        Assert.Equal(BeklenenTurler, AuditEntityTypes.All);
        Assert.Equal(AuditEntityTypes.All.Count, AuditEntityTypes.All.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void AuditEntityTypes_SabitAdlariDegerleriyleAyni()
    {
        var alanlar = typeof(AuditEntityTypes).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral);

        foreach (var alan in alanlar)
        {
            Assert.Equal(alan.Name, (string)alan.GetRawConstantValue()!);
        }
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Donation")]
    [InlineData("NeedRequest")]
    [InlineData("Allocation")]
    [InlineData("Delivery")]
    public void AuditEntityTypes_IsDefined_TanimliTuruTanir(string tur)
    {
        Assert.True(AuditEntityTypes.IsDefined(tur));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("user")]
    [InlineData("USER")]
    [InlineData("User ")]
    [InlineData("Users")]
    [InlineData("DonationItem")]
    [InlineData("AuditEvent")]
    public void AuditEntityTypes_IsDefined_TanimsizVeBicimiBozukDegerleriReddeder(string? tur)
    {
        Assert.False(AuditEntityTypes.IsDefined(tur));
    }
}
