using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace FoodCycle.Tests.Architecture;

/// <summary>
/// Derlenmiş bir derlemenin metadata'sını (derleme ve tip referans tabloları) okur; yeni paket gerektirmez
/// (<c>System.Reflection.Metadata</c> .NET paylaşılan çerçevesindedir). Derleyici yalnızca fiilen kullanılan
/// derlemeler ve tipler için referans yazar; bu nedenle araç, geçişli paket <i>görünürlüğünü</i> değil gerçek
/// <i>tip kullanımını</i> ölçer. Dize ile yansıma ve dinamik yükleme yakalanmaz.
/// </summary>
internal static class MetadataInspector
{
    /// <param name="AssemblyName">Tipin geldiği derleme; derleme referansı değilse boş.</param>
    /// <param name="Namespace">Tipin (iç içe ise en dıştaki tipin) ad alanı.</param>
    /// <param name="Name">Tip adı.</param>
    internal readonly record struct TypeUsage(string AssemblyName, string Namespace, string Name);

    public static IReadOnlyList<string> GetAssemblyReferences(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();

        return metadata.AssemblyReferences
            .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))
            .ToList();
    }

    public static IReadOnlyList<TypeUsage> GetTypeReferences(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();

        var result = new List<TypeUsage>();
        foreach (var handle in metadata.TypeReferences)
        {
            var reference = metadata.GetTypeReference(handle);
            var name = metadata.GetString(reference.Name);

            // İç içe tipin çözümleme kapsamı başka bir tip referansıdır; derleme ve ad alanı en dıştaki tipten okunur.
            var outermost = reference;
            while (outermost.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                outermost = metadata.GetTypeReference((TypeReferenceHandle)outermost.ResolutionScope);
            }

            var assemblyName = outermost.ResolutionScope.Kind == HandleKind.AssemblyReference
                ? metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)outermost.ResolutionScope).Name)
                : string.Empty;

            result.Add(new TypeUsage(assemblyName, metadata.GetString(outermost.Namespace), name));
        }

        return result;
    }
}
