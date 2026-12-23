using System.Reflection;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Requests;

namespace FoodCycle.Tests.Architecture;

/// <summary>
/// DD-41 / DD-42 kararlarını (repository ve Unit of Work sözleşmesi) arayüz yüzeyinde kilitler. Davranış sözleşmesi
/// (geri alma, izolasyon, koşullu güncelleme) F3-1b'deki sözleşme testlerindedir.
/// </summary>
public class DataAccessAbstractionsTests
{
    private const string AbstractionsNamespace = "FoodCycle.DataAccess.Abstractions";

    private static readonly Type[] RepositoryTypes =
    [
        typeof(IUserRepository), typeof(IDonationRepository), typeof(INeedRequestRepository),
        typeof(IAllocationRepository), typeof(IDeliveryRepository), typeof(IAuditEventRepository)
    ];

    private static Type[] AbstractionsTypes() => typeof(IUnitOfWork).Assembly.GetTypes()
        .Where(t => t.Namespace == AbstractionsNamespace)
        .ToArray();

    private static IEnumerable<Type> ReferencedTypes(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var found = new List<Type>();

        void Add(Type t)
        {
            if (t.HasElementType)
            {
                Add(t.GetElementType()!);
                return;
            }

            found.Add(t);
            if (t.IsGenericType)
            {
                foreach (var argument in t.GetGenericArguments())
                {
                    Add(argument);
                }
            }
        }

        foreach (var method in type.GetMethods(all))
        {
            Add(method.ReturnType);
            foreach (var parameter in method.GetParameters())
            {
                Add(parameter.ParameterType);
            }
        }

        foreach (var property in type.GetProperties(all))
        {
            Add(property.PropertyType);
        }

        return found;
    }

    public static TheoryData<Type, Type> AddSozlesmeleri() => new()
    {
        { typeof(IDonationRepository), typeof(Donation) },
        { typeof(INeedRequestRepository), typeof(NeedRequest) },
        { typeof(IAllocationRepository), typeof(Allocation) },
        { typeof(IDeliveryRepository), typeof(Delivery) },
        { typeof(IAuditEventRepository), typeof(AuditEvent) }
    };

    // --- Yalnızca soyutlamalar; SQLite yok ---

    [Fact]
    public void Abstractions_YalnizcaArayuzEnumVeStoreBusyExceptionIcerir()
    {
        foreach (var tip in AbstractionsTypes())
        {
            Assert.True(
                tip.IsInterface || tip.IsEnum || tip == typeof(StoreBusyException),
                $"{tip.Name} soyutlama ad alanında beklenmeyen bir tip.");
        }
    }

    [Fact]
    public void Abstractions_UyelerindeSqliteTipiKullanmaz()
    {
        foreach (var tip in AbstractionsTypes())
        {
            foreach (var kullanilan in ReferencedTypes(tip))
            {
                var derleme = kullanilan.Assembly.GetName().Name ?? string.Empty;
                Assert.False(
                    derleme.StartsWith("Microsoft.Data.Sqlite", StringComparison.OrdinalIgnoreCase)
                    || derleme.StartsWith("SQLitePCLRaw", StringComparison.OrdinalIgnoreCase),
                    $"{tip.Name} üyelerinde SQLite tipi ({kullanilan.FullName}) kullanılıyor.");
            }
        }
    }

    // --- Add: kalıcı kimlikli yeni örnek ---

    [Theory]
    [MemberData(nameof(AddSozlesmeleri))]
    public void Add_VerilenTipinYeniOrneginiDondurur(Type repository, Type varlik)
    {
        var add = repository.GetMethod("Add");

        Assert.NotNull(add);
        Assert.Equal(varlik, add.ReturnType);
        Assert.Equal([varlik], add.GetParameters().Select(p => p.ParameterType).ToArray());
    }

    [Fact]
    public void KullaniciDeposu_YalnizcaTekKullaniciEkler_YeniOrnekDondurur()
    {
        // DD-49: Add yalnızca yetkili yönetici işleminden çağrılır; toplu ekleme veya silme yoktur.
        var add = Assert.Single(typeof(IUserRepository).GetMethods(), m => m.Name == "Add");
        Assert.Equal(typeof(User), add.ReturnType);
        Assert.Equal([typeof(User)], add.GetParameters().Select(p => p.ParameterType));
    }

    // --- Düzenleme/silme politikası (DD-42 P-3, DD-38) ---

    [Fact]
    public void HicbirDepoSilmeIslemiSunmaz()
    {
        foreach (var depo in RepositoryTypes)
        {
            Assert.DoesNotContain(depo.GetMethods(), m =>
                m.Name.Contains("Delete", StringComparison.OrdinalIgnoreCase)
                || m.Name.Contains("Remove", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Theory]
    [InlineData(typeof(IDonationRepository))]
    [InlineData(typeof(IAuditEventRepository))]
    public void BagisVeDenetimDeposu_GuncellemeSunmaz(Type depo)
    {
        Assert.DoesNotContain(depo.GetMethods(), m => m.Name.Contains("Update", StringComparison.OrdinalIgnoreCase));
    }

    // --- Koşullu güncelleme ve işlem sınırı ---

    [Fact]
    public void TahsisDeposu_TryUpdate_DurumKosulluGuncellemeSozlesmesidir()
    {
        var yontem = typeof(IAllocationRepository).GetMethod("TryUpdate");

        Assert.NotNull(yontem);
        Assert.Equal(typeof(bool), yontem.ReturnType);
        Assert.Equal(
            [typeof(Allocation), typeof(AllocationStatus)],
            yontem.GetParameters().Select(p => p.ParameterType).ToArray());
    }

    [Fact]
    public void UnitOfWorkFabrikasi_Begin_ModAlirVeIsBirimiDondurur()
    {
        var begin = typeof(IUnitOfWorkFactory).GetMethod("Begin");

        Assert.NotNull(begin);
        Assert.Equal(typeof(IUnitOfWork), begin.ReturnType);
        Assert.Equal([typeof(UnitOfWorkMode)], begin.GetParameters().Select(p => p.ParameterType).ToArray());
    }

    [Fact]
    public void UnitOfWork_AltiDepoModVeCommitSunar_VeAtilabilir()
    {
        var ozellikler = typeof(IUnitOfWork).GetProperties().Select(p => p.Name).Order().ToArray();

        Assert.Equal(
            new[] { "Allocations", "AuditEvents", "Deliveries", "Donations", "Mode", "NeedRequests", "Users" }.Order().ToArray(),
            ozellikler);
        Assert.Equal(typeof(void), typeof(IUnitOfWork).GetMethod("Commit")!.ReturnType);
        Assert.True(typeof(IDisposable).IsAssignableFrom(typeof(IUnitOfWork)));
    }

    [Fact]
    public void UnitOfWorkMode_ReadVeWriteDegerleridir()
    {
        Assert.Equal(["Read", "Write"], Enum.GetNames<UnitOfWorkMode>());
    }

    [Fact]
    public void StoreBusyException_Exceptiondir_VeMesajIleOlusturulur()
    {
        var ic = new InvalidOperationException("ic");
        var hata = new StoreBusyException("meşgul", ic);

        Assert.IsAssignableFrom<Exception>(hata);
        Assert.Equal("meşgul", hata.Message);
        Assert.Same(ic, hata.InnerException);
        Assert.Equal("meşgul", new StoreBusyException("meşgul").Message);
    }
}
