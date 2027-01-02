using System.Text.RegularExpressions;

namespace Game.Tests.Architecture;

/// <summary>
/// 可移植性静态扫描（规则组 I3 / I4 / I6c）：
/// 所有核心与模块项目必须多目标 net8.0;net10.0、双目标零 NuGet 包依赖，且不得出现引擎路径协议字面量。
/// </summary>
internal static partial class PortabilityScanner
{
    /// <summary>所有核心与模块项目必须且只能声明的目标框架集合。</summary>
    internal static readonly string[] RequiredTargetFrameworks = ["net8.0", "net10.0"];

    /// <summary>核心与模块项目允许声明的 PackageReference（当前为空：双目标严格零 NuGet）。</summary>
    internal static readonly string[] AllowedPackageReferences = [];

    /// <summary>I6c：核心源码中禁止出现的引擎路径协议字面量（含起始引号，注释里的说明不算）。</summary>
    internal static readonly string[] EnginePathProtocolLiterals = ["\"user://", "\"res://"];

    [GeneratedRegex(@"<PackageReference\s+Include=""([^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex PackageReferencePattern();

    public static IReadOnlyList<string> FindEnginePathProtocolLiterals(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return EnginePathProtocolLiterals
            .Where(literal => text.Contains(literal, StringComparison.Ordinal))
            .ToList();
    }

    internal static IEnumerable<string> EnumerateSourceFiles(string rootDirectory)
    {
        if (!Directory.Exists(rootDirectory))
        {
            throw new DirectoryNotFoundException($"Source root not found: {rootDirectory}");
        }

        return Directory.EnumerateFiles(rootDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(static file =>
            {
                var normalized = file.Replace('\\', '/');
                return !normalized.Contains("/obj/", StringComparison.Ordinal) &&
                    !normalized.Contains("/bin/", StringComparison.Ordinal);
            });
    }

    public static IReadOnlyList<string> ScanTargetFrameworkText(string fileName, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(text);

        var violations = new List<string>();
        var single = Regex.Match(text, @"<TargetFramework>([^<]*)</TargetFramework>", RegexOptions.CultureInvariant);
        if (single.Success)
        {
            violations.Add($"{fileName}: declares a single <TargetFramework>{single.Groups[1].Value}</TargetFramework>; core must multi-target.");
            return violations;
        }

        var multi = Regex.Match(text, @"<TargetFrameworks>([^<]*)</TargetFrameworks>", RegexOptions.CultureInvariant);
        if (!multi.Success)
        {
            violations.Add($"{fileName}: missing <TargetFrameworks>.");
            return violations;
        }

        var declared = multi.Groups[1].Value
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var expected = string.Join(";", RequiredTargetFrameworks);
        var actual = string.Join(";", declared);
        if (!RequiredTargetFrameworks.Order().SequenceEqual(declared.Order()))
        {
            violations.Add($"{fileName}: declares <TargetFrameworks>{actual}</TargetFrameworks>; expected exactly '{expected}'.");
        }

        return violations;
    }

    public static IReadOnlyList<string> ScanPackageReferenceText(string fileName, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(text);

        var violations = new List<string>();
        foreach (Match match in PackageReferencePattern().Matches(text))
        {
            var packageId = match.Groups[1].Value;
            if (!AllowedPackageReferences.Contains(packageId, StringComparer.Ordinal))
            {
                violations.Add($"{fileName}: PackageReference '{packageId}' is forbidden (core is strictly zero-NuGet).");
            }
        }

        return violations;
    }
}
