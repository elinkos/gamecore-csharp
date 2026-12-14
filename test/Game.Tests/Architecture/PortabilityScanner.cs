using System.Text.RegularExpressions;

namespace Game.Tests.Architecture;

/// <summary>
/// 可移植性静态扫描（规则组 I3 / I4 / I6 / I7）：核心必须保持多目标框架，且不得引入白名单之外的 NuGet 包；
/// 本地存储必须归属引擎无关的基础设施层并经用户目录端口访问文件，内容加载不得绕过内容端口直接读盘。
/// <para>
/// 多目标（net8.0;net10.0）让任何能以 net8 或 net10 为目标的 C# 引擎宿主都能引用核心；
/// 第三方包会与引擎自带的程序集版本冲突，是跨引擎宿主最常见的断裂点，因此核心只允许零依赖
/// （唯一例外：net8.0 目标下的 System.Text.Json 基础库补齐包）。
/// </para>
/// 判定只读项目文件与源码文本，不依赖构建产物。
/// </summary>
internal static partial class PortabilityScanner
{
    /// <summary>六个核心项目必须且只能声明的目标框架集合。</summary>
    internal static readonly string[] RequiredTargetFrameworks = ["net8.0", "net10.0"];

    /// <summary>核心项目允许声明的 PackageReference（Id，大小写敏感）。</summary>
    internal static readonly string[] AllowedPackageReferences = ["System.Text.Json"];

    /// <summary>
    /// I6：五个本地存储与两个纯数据记录，声明只允许出现在 src/Game.Infrastructure/Persistence。
    /// 换宿主只需实现 IUserDirectory 适配器，而不是重写存储。
    /// </summary>
    internal static readonly string[] StoreOwnershipTypes =
    [
        "LocalSaveStore",
        "LocalProfileStore",
        "LocalUserSettingsStore",
        "LocalOnlineSettingsStore",
        "LocalOnlineIdentityStore",
        "UserSettingsRecord",
        "OnlineSettingsRecord",
    ];

    /// <summary>I6c：核心六项目源码中禁止出现的引擎路径协议字面量（含起始引号，注释里的说明不算）。</summary>
    internal static readonly string[] EnginePathProtocolLiterals = ["\"user://", "\"res://"];

    /// <summary>
    /// I7：Game.Content 只能经 IContentSource 读内容，直接 File./Directory. 调用只允许出现在
    /// 文件系统内容来源（FileSystemContentSource，位于 Loading/ContentSource.cs）。
    /// </summary>
    internal static readonly SourceScanRule ContentDirectIoRule = new(
        "I7.content-no-direct-io",
        "Game.Content must read content through IContentSource; direct File./Directory. calls belong to FileSystemContentSource only",
        @"\b(?:File|Directory)\s*\.\s*\w+\s*\(",
        ["Loading/ContentSource.cs"]);

    [GeneratedRegex(@"<PackageReference\s+Include=""([^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex PackageReferencePattern();

    [GeneratedRegex(@"\b(?:class|record)\s+(?<name>Local\w*Store|UserSettingsRecord|OnlineSettingsRecord)\b", RegexOptions.CultureInvariant)]
    private static partial Regex StoreDeclarationPattern();

    /// <summary>一条本地存储/数据记录类型的声明位置（I6a/I6b）。</summary>
    internal sealed record StoreDeclaration(string TypeName, string FilePath, int LineNumber);

    /// <summary>I6a/I6b：返回文本中声明的 Local*Store / Record 类型名（纯文本函数，供守卫与负例共用）。</summary>
    public static IReadOnlyList<string> FindStoreDeclarationNames(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return StoreDeclarationPattern().Matches(text)
            .Select(match => match.Groups["name"].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// I6a/I6b：扫描源码根目录下全部 .cs（排除 obj/ 与 bin/），报告 Local*Store 与两个 Record 的全部声明位置。
    /// </summary>
    public static IReadOnlyList<StoreDeclaration> FindStoreDeclarations(string rootDirectory)
    {
        var declarations = new List<StoreDeclaration>();
        foreach (var file in EnumerateSourceFiles(rootDirectory))
        {
            var lines = File.ReadAllLines(file);
            for (var index = 0; index < lines.Length; index++)
            {
                foreach (Match match in StoreDeclarationPattern().Matches(lines[index]))
                {
                    declarations.Add(new StoreDeclaration(match.Groups["name"].Value, file, index + 1));
                }
            }
        }

        return declarations;
    }

    /// <summary>I6c：返回文本中出现的引擎路径协议字面量（纯文本函数，供守卫与负例共用）。</summary>
    public static IReadOnlyList<string> FindEnginePathProtocolLiterals(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return EnginePathProtocolLiterals
            .Where(literal => text.Contains(literal, StringComparison.Ordinal))
            .ToList();
    }

    /// <summary>枚举目录树下全部 .cs 源文件（排除 obj/ 与 bin/ 生成目录）；根目录不存在时必须失败。</summary>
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

    /// <summary>检查项目文件文本声明的目标框架；返回违规描述（空列表表示合规）。</summary>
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

    /// <summary>检查项目文件文本声明的 PackageReference；返回违规描述（空列表表示合规）。</summary>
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
                violations.Add($"{fileName}: PackageReference '{packageId}' is outside the core allow list.");
            }
        }

        return violations;
    }
}
