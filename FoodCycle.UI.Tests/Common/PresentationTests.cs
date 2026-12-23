using FoodCycle.Business.Common;
using FoodCycle.Business.Accounting;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.Validation;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Tests.Common;

/// <summary>Türkçe gösterim adları, hata metinleri ve zaman dönüşümü.</summary>
[Trait("Katman", "UI")]
public sealed class PresentationTests
{
    [Fact]
    public void DisplayNames_HerEnumDegeriIcinAyriTurkceAdVerir()
    {
        AssertDistinctNames<FoodCategory>(DisplayNames.Of);
        AssertDistinctNames<Unit>(DisplayNames.Of, enumNamesAreTurkish: true);
        AssertDistinctNames<StorageCondition>(DisplayNames.Of);
        AssertDistinctNames<Priority>(DisplayNames.Of);
        AssertDistinctNames<NeedRequestStatus>(DisplayNames.Of);
        AssertDistinctNames<AllocationStatus>(DisplayNames.Of);
        AssertDistinctNames<UserRole>(DisplayNames.Of);
        AssertDistinctNames<DonationDisplayStatus>(DisplayNames.Of);
    }

    [Fact]
    public void ErrorTexts_HerHataKoduIcinOzelBaslikVardir()
    {
        var titles = Enum.GetValues<BusinessErrorCode>().Select(ErrorTexts.Title).ToList();

        Assert.DoesNotContain("İşlem yapılamadı", titles);
    }

    [Fact]
    public void ErrorTexts_AlanHatalariniVeYonlendirmeyiEkler()
    {
        var error = new BusinessError(
            BusinessErrorCode.Validation,
            "Bilgiler geçersiz.",
            [new ValidationError("Quantity", "Miktar sıfırdan büyük olmalıdır."), new ValidationError("Unit", "Bilgiler geçersiz.")]);

        var text = ErrorTexts.Message(error);

        Assert.StartsWith("Bilgiler geçersiz.", text, StringComparison.Ordinal);
        Assert.Contains("• Miktar sıfırdan büyük olmalıdır.", text, StringComparison.Ordinal);
        Assert.Equal(1, text.Split("Bilgiler geçersiz.").Length - 1);
        Assert.Contains("tekrar deneyin", ErrorTexts.Message(new BusinessError(BusinessErrorCode.StoreBusy, "Meşgul.")), StringComparison.Ordinal);
    }

    /// <summary>NFR-05: Business mesajı zaten yönlendirme içeriyorsa ekran aynı öneriyi ikinci kez eklemez; içermiyorsa ekler.</summary>
    [Fact]
    public void ErrorTexts_BusinessYonlendirmesiVarsaTekrarlamaz_YoksaEkler_NFR05()
    {
        const string storeBusy = "Veri tabanı şu anda meşgul. Lütfen biraz sonra yeniden deneyin.";
        var busy = ErrorTexts.Message(new BusinessError(BusinessErrorCode.StoreBusy, storeBusy));
        var conflict = ErrorTexts.Message(new BusinessError(
            BusinessErrorCode.Conflict, "Tahsis başka bir işlemle değişti; işlem artık geçerli değil. Lütfen yenileyip yeniden deneyin."));
        var expired = ErrorTexts.Message(new BusinessError(BusinessErrorCode.Expired, "Tahsisin süresi dolmuştur; işlem yapılamaz."));

        Assert.Equal(storeBusy, busy);
        Assert.Equal(1, conflict.Split("deneyin").Length - 1);
        Assert.Contains("Listeyi yenileyin.", expired, StringComparison.Ordinal);
    }

    /// <summary>
    /// NFR-05, BR-18: beklenmeyen hata kullanıcıya sabit Türkçe metinle gösterilir; istisna türü, mesajı ve yığın izi yalnızca yerel teşhis
    /// kaydına yazılır.
    /// </summary>
    [Fact]
    public void BeklenmeyenHata_KullaniciyaSabitMetin_TeknikAyrintiYalnizcaTeshisKaydinda_NFR05()
    {
        var directory = Path.Combine(Path.GetTempPath(), "foodcycle-log-" + Guid.NewGuid().ToString("N"));
        var original = DiagnosticLog.Directory;
        DiagnosticLog.Directory = directory;
        try
        {
            Exception exception;
            try
            {
                throw new InvalidOperationException("SQLite Error 5: 'database is locked' at Data Source=C:\\gizli\\foodcycle.db");
            }
            catch (InvalidOperationException thrown)
            {
                exception = thrown;
            }

            DiagnosticLog.Write(exception);

            var log = File.ReadAllText(Assert.Single(Directory.GetFiles(directory, "hata-*.log")));
            Assert.Contains("InvalidOperationException", log, StringComparison.Ordinal);
            Assert.Contains("database is locked", log, StringComparison.Ordinal);
            foreach (var technical in new[] { "Exception", "SQLite", "Data Source", "database is locked", " at ", ".db", "\\" })
            {
                Assert.DoesNotContain(technical, ErrorTexts.UnexpectedMessage, StringComparison.Ordinal);
                Assert.DoesNotContain(technical, ErrorTexts.UnexpectedTitle, StringComparison.Ordinal);
            }
        }
        finally
        {
            DiagnosticLog.Directory = original;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void TimeDisplay_YerelVeUtcArasindaKayipsizDoner()
    {
        var utc = new DateTime(2026, 12, 16, 9, 30, 0, DateTimeKind.Utc);

        var local = TimeDisplay.ToLocal(utc);

        Assert.Equal(DateTimeKind.Local, local.Kind);
        Assert.Equal(utc, TimeDisplay.ToUtc(local));
        Assert.Equal(DateTimeKind.Utc, TimeDisplay.ToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified)).Kind);
        Assert.Null(TimeDisplay.ToLocal((DateTime?)null));
    }

    private static void AssertDistinctNames<T>(Func<T, string> name, bool enumNamesAreTurkish = false)
        where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        var names = values.Select(name).ToList();
        Assert.All(names, text => Assert.False(string.IsNullOrWhiteSpace(text)));
        Assert.Equal(values.Length, names.Distinct(StringComparer.Ordinal).Count());
        if (!enumNamesAreTurkish)
        {
            // Varsayılan dal (İngilizce enum adı) kullanılmamalıdır; Unit değerleri (Adet, Kg, Paket) zaten Türkçedir.
            Assert.DoesNotContain(values.Select(v => v.ToString()), names.Contains);
        }
    }
}
