using System.Reflection;
using FoodCycle.DataAccess.Rebuilding;

namespace FoodCycle.Tests.Architecture;

/// <summary>
/// DD-41: <c>DataAccess.Rebuilding</c> SQLite'tan bağımsızdır; kayıt tipleri depolamadan bağımsız alanlar taşır ve
/// hem sahte depo hem de SQLite depoları aynı yeniden kurucuyu kullanır. Business bu ad alanını kullanamaz
/// (<see cref="BusinessDependencyTests"/> yalnızca <c>Abstractions</c> tip referansına izin verir).
/// </summary>
public class RebuildingDependencyTests
{
    private static Type[] RebuildingTypes() => typeof(EntityRebuilder).Assembly.GetTypes()
        .Where(t => t.Namespace == "FoodCycle.DataAccess.Rebuilding")
        .ToArray();

    private static IEnumerable<Type> Unwrap(Type type)
    {
        if (type.HasElementType)
        {
            return Unwrap(type.GetElementType()!);
        }

        if (type.IsGenericType)
        {
            return type.GetGenericArguments().SelectMany(Unwrap).Prepend(type.GetGenericTypeDefinition());
        }

        return [type];
    }

    [Fact]
    public void Rebuilding_UyelerindeSqliteTipiKullanmaz()
    {
        const BindingFlags tum = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var tip in RebuildingTypes())
        {
            var kullanilan = tip.GetMethods(tum)
                .SelectMany(m => m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType))
                .Concat(tip.GetProperties(tum).Select(p => p.PropertyType))
                .SelectMany(Unwrap);

            foreach (var t in kullanilan)
            {
                var derleme = t.Assembly.GetName().Name ?? string.Empty;
                Assert.False(
                    derleme.StartsWith("Microsoft.Data.Sqlite", StringComparison.OrdinalIgnoreCase)
                    || derleme.StartsWith("SQLitePCLRaw", StringComparison.OrdinalIgnoreCase),
                    $"{tip.Name} üyelerinde SQLite tipi ({t.FullName}) kullanılıyor.");
            }
        }
    }

    [Fact]
    public void KayitTipleri_YalnizcaDepolamadanBagimsizAlanlarTasir()
    {
        var kayitlar = RebuildingTypes().Where(t => t.Name.EndsWith("Record", StringComparison.Ordinal)).ToArray();
        Assert.Equal(7, kayitlar.Length);

        foreach (var kayit in kayitlar)
        {
            foreach (var ozellik in kayit.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                         .Where(p => p.Name != "EqualityContract"))
            {
                foreach (var tip in Unwrap(ozellik.PropertyType))
                {
                    var temel = Nullable.GetUnderlyingType(tip) ?? tip;
                    var kabul = temel.IsPrimitive || temel.IsEnum || temel == typeof(string) || temel == typeof(decimal)
                        || temel == typeof(DateTime) || temel == typeof(Nullable<>) || temel == typeof(IReadOnlyList<>) || kayitlar.Contains(temel);

                    Assert.True(kabul, $"{kayit.Name}.{ozellik.Name} depolamadan bağımsız olmayan bir tip ({temel.Name}) taşıyor.");
                }
            }
        }
    }

    [Fact]
    public void EntityRebuilder_GenelYuzey_AltiRebuildVeYediToRecord()
    {
        var yontemler = typeof(EntityRebuilder).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);

        Assert.Equal(6, yontemler.Count(m => m.Name == "Rebuild"));
        Assert.Equal(7, yontemler.Count(m => m.Name == "ToRecord"));
        Assert.True(typeof(EntityRebuilder).IsAbstract && typeof(EntityRebuilder).IsSealed, "EntityRebuilder statik olmalıdır.");
        Assert.All(
            yontemler.Where(m => m.Name == "Rebuild"),
            m => Assert.EndsWith("Record", m.GetParameters().Single().ParameterType.Name));
    }
}
