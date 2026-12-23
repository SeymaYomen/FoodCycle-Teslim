using System.Collections;
using System.Reflection;

namespace FoodCycle.Tests.Support;

/// <summary>
/// İki Entities nesnesinin (iç içe nesneler ve koleksiyonlar dahil) bütün genel özelliklerinin eşdeğer olduğunu
/// denetler. Yeniden kurmanın kayıpsızlığı sınanırken, ileride eklenecek özelliklerin de otomatik karşılaştırılması
/// için yansıma kullanır. <see cref="DateTime"/> değerlerinde <c>Kind</c> da karşılaştırılır.
/// </summary>
internal static class EntityAssert
{
    private const int MaxDepth = 8;

    public static void Equivalent(object? expected, object? actual)
    {
        var farklar = new List<string>();
        Compare("$", expected, actual, farklar, 0);

        if (farklar.Count > 0)
        {
            Assert.Fail("Nesneler eşdeğer değil:" + Environment.NewLine + string.Join(Environment.NewLine, farklar));
        }
    }

    private static void Compare(string path, object? expected, object? actual, List<string> farklar, int depth)
    {
        if (expected is null || actual is null)
        {
            if (!(expected is null && actual is null))
            {
                farklar.Add($"{path}: beklenen {Describe(expected)}, gerçek {Describe(actual)}");
            }

            return;
        }

        var type = expected.GetType();
        if (type != actual.GetType())
        {
            farklar.Add($"{path}: tip farkı ({type.Name} / {actual.GetType().Name})");
            return;
        }

        if (expected is DateTime tarihBeklenen)
        {
            var tarihGercek = (DateTime)actual;
            if (tarihBeklenen.Ticks != tarihGercek.Ticks || tarihBeklenen.Kind != tarihGercek.Kind)
            {
                farklar.Add($"{path}: beklenen {Describe(expected)} ({tarihBeklenen.Kind}), gerçek {Describe(actual)} ({tarihGercek.Kind})");
            }

            return;
        }

        if (IsSimple(type))
        {
            if (!expected.Equals(actual))
            {
                farklar.Add($"{path}: beklenen {Describe(expected)}, gerçek {Describe(actual)}");
            }

            return;
        }

        if (depth >= MaxDepth)
        {
            farklar.Add($"{path}: en büyük derinlik aşıldı");
            return;
        }

        if (expected is IEnumerable beklenenListe)
        {
            var beklenen = beklenenListe.Cast<object?>().ToList();
            var gercek = ((IEnumerable)actual).Cast<object?>().ToList();
            if (beklenen.Count != gercek.Count)
            {
                farklar.Add($"{path}: eleman sayısı beklenen {beklenen.Count}, gerçek {gercek.Count}");
                return;
            }

            for (var i = 0; i < beklenen.Count; i++)
            {
                Compare($"{path}[{i}]", beklenen[i], gercek[i], farklar, depth + 1);
            }

            return;
        }

        foreach (var ozellik in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.GetIndexParameters().Length == 0 && p.CanRead)
                     .OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            Compare($"{path}.{ozellik.Name}", ozellik.GetValue(expected), ozellik.GetValue(actual), farklar, depth + 1);
        }
    }

    private static bool IsSimple(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)
        || type == typeof(DateTimeOffset) || type == typeof(TimeSpan) || type == typeof(Guid);

    private static string Describe(object? value) => value is null ? "null" : $"'{value}'";
}
