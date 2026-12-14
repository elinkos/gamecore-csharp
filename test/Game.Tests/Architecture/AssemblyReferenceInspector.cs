using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Game.Tests.Architecture;

/// <summary>
/// 读取托管程序集的 AssemblyReferences 表（编译期固化的程序集级依赖）。
/// 只读元数据，不加载程序集。
/// </summary>
internal static class AssemblyReferenceInspector
{
    public static IReadOnlyList<string> GetAssemblyReferences(string assemblyFilePath)
    {
        if (!File.Exists(assemblyFilePath))
        {
            throw new FileNotFoundException($"Assembly not found: {assemblyFilePath}", assemblyFilePath);
        }

        using var stream = File.OpenRead(assemblyFilePath);
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        return reader.AssemblyReferences
            .Select(handle => reader.GetString(reader.GetAssemblyReference(handle).Name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }
}
