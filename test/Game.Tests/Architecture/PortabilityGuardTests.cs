using Xunit;

using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Architecture;

/// <summary>
/// 可移植性守卫（规则组 I3 / I4 / I5 / I6 / I7）：把「核心可被任何以 net8 / net10 为目标的 C# 引擎宿主引用」
/// 这条约束固化成失败测试。
/// <list type="bullet">
/// <item>I3：六个核心项目必须恰好声明 <c>net8.0;net10.0</c> 多目标框架。</item>
/// <item>I4：核心项目与根 <c>Directory.Build.props</c> 不得声明白名单之外的 PackageReference。</item>
/// <item>I5：通过 <c>dotnet run</c> 调用无头宿主的脚本必须显式指定 <c>--framework</c>，
///   否则多目标项目会被 <c>dotnet run</c> 直接拒绝，入口静默失效。</item>
/// <item>I6：五个 <c>Local*Store</c> 与 <c>UserSettingsRecord</c>/<c>OnlineSettingsRecord</c> 只声明在
///   <c>src/Game.Infrastructure/Persistence</c>，宿主下不得再出现任何 <c>class Local\w*Store</c>；
///   核心六项目源码不得出现 <c>"user://</c> / <c>"res://</c> 引擎路径协议字面量。</item>
/// <item>I7：<c>src/Game.Content</c> 除文件系统内容来源所在文件外不得直接 <c>File.</c>/<c>Directory.</c> 读盘。</item>
/// </list>
/// 负例放在同一个类里：直接把违规样本作为文本交给扫描器，断言扫描器必须报告它。
/// </summary>
public sealed class PortabilityGuardTests
{
    private static readonly string RootBuildProps = Path.Combine(ArchitectureGuardPaths.RepoRoot, "Directory.Build.props");

    private static readonly string InfrastructurePersistenceRoot = Path.Combine(
        ArchitectureGuardPaths.InfrastructureSourceRoot,
        "Persistence");

    private static readonly string[] HeadlessInvocationScripts =
    [
        Path.Combine(ArchitectureGuardPaths.RepoRoot, "scripts", "run-framework-validation.ps1"),
        Path.Combine(ArchitectureGuardPaths.RepoRoot, "tools", "Apply-ContentPromotion.ps1"),
        Path.Combine(ArchitectureGuardPaths.RepoRoot, "tools", "Export-ContentDiagnostics.ps1"),
    ];

    [Fact]
    public void CoreProjects_MultiTargetNet8AndNet10()
    {
        var violations = EngineIndependenceScanner.CoreProjectPaths(ArchitectureGuardPaths.RepoRoot)
            .Select(path => (Name: Path.GetFileName(path), Text: File.ReadAllText(path)))
            .SelectMany(project => PortabilityScanner.ScanTargetFrameworkText(project.Name, project.Text))
            .ToArray();

        Assert.True(
            violations.Length == 0,
            "engine-free core projects must multi-target exactly net8.0 and net10.0:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void CoreProjects_DeclareIsAotCompatible()
    {
        foreach (var projectPath in EngineIndependenceScanner.CoreProjectPaths(ArchitectureGuardPaths.RepoRoot))
        {
            var text = File.ReadAllText(projectPath);
            Assert.Contains("<IsAotCompatible>true</IsAotCompatible>", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CoreProjects_DeclareOnlyAllowlistedPackages()
    {
        var violations = EngineIndependenceScanner.CoreProjectPaths(ArchitectureGuardPaths.RepoRoot)
            .Append(RootBuildProps)
            .Where(File.Exists)
            .Select(path => (Name: Path.GetFileName(path), Text: File.ReadAllText(path)))
            .SelectMany(project => PortabilityScanner.ScanPackageReferenceText(project.Name, project.Text))
            .ToArray();

        Assert.True(
            violations.Length == 0,
            "engine-free core projects must stay free of third-party packages " +
            $"(allow list: {string.Join(", ", PortabilityScanner.AllowedPackageReferences)}):\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void RootBuildProps_DoNotReferenceAnyEngine()
    {
        Assert.True(File.Exists(RootBuildProps), "Directory.Build.props must exist at the repository root.");

        var violations = EngineIndependenceScanner.Scan([RootBuildProps]);

        Assert.True(
            violations.Count == 0,
            "Directory.Build.props applies to every core project and must not reference a game engine:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void HeadlessInvocationScripts_SpecifyTargetFramework()
    {
        // Game.Headless 是多目标项目：不带 --framework 的 dotnet run 会被 SDK 直接拒绝。
        foreach (var scriptPath in HeadlessInvocationScripts)
        {
            Assert.True(File.Exists(scriptPath), $"{scriptPath} must exist.");
            var text = File.ReadAllText(scriptPath);
            var runCount = CountOccurrences(text, "dotnet run");
            var frameworkCount = CountOccurrences(text, "--framework net10.0");

            Assert.True(
                runCount > 0 && runCount == frameworkCount,
                $"Every 'dotnet run' in {Path.GetFileName(scriptPath)} must pass '--framework net10.0' " +
                $"(found {runCount} dotnet run, {frameworkCount} --framework net10.0).");
        }
    }

    [Fact]
    public void LocalStoresAndRecords_AreDeclaredOnlyInInfrastructurePersistence()
    {
        // I6a/I6b：五个 Local*Store 与两个 Record 的声明只允许出现在 src/Game.Infrastructure/Persistence；
        // 扫描覆盖整个 src（含 Godot 宿主），因此宿主下任何 class Local\w*Store 都会被报告。
        var allowedRoot = Path.GetFullPath(InfrastructurePersistenceRoot)
            .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var declarations = PortabilityScanner.FindStoreDeclarations(ArchitectureGuardPaths.SrcRoot);

        var declaredNames = declarations
            .Select(declaration => declaration.TypeName)
            .ToHashSet(StringComparer.Ordinal);
        var missing = PortabilityScanner.StoreOwnershipTypes
            .Where(name => !declaredNames.Contains(name))
            .ToArray();
        var violations = declarations
            .Where(declaration => !Path.GetFullPath(declaration.FilePath)
                .StartsWith(allowedRoot, StringComparison.OrdinalIgnoreCase))
            .Select(declaration =>
                $"{declaration.FilePath}:{declaration.LineNumber}: declares {declaration.TypeName} outside " +
                $"{InfrastructurePersistenceRoot}.")
            .ToArray();

        Assert.True(
            missing.Length == 0,
            "Local stores/records disappeared from source; the ownership guard must not pass vacuously. Missing: " +
            string.Join(", ", missing));
        Assert.True(
            violations.Length == 0,
            "Local stores and their data records must live in Game.Infrastructure/Persistence " +
            "(hosts only provide an IUserDirectory adapter):\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void CoreProjects_HaveNoEnginePathProtocolLiterals()
    {
        // I6c：引擎路径协议只允许出现在宿主适配器里（GodotUserDirectory）；核心六项目源码
        // 一旦出现 "user:// 或 "res:// 字面量，就意味着存储/装载重新绑定了某个引擎。
        var violations = new List<string>();
        foreach (var layer in ArchitectureGuardPaths.NonHostAssemblyNames)
        {
            var layerRoot = Path.Combine(ArchitectureGuardPaths.SrcRoot, layer);
            foreach (var file in PortabilityScanner.EnumerateSourceFiles(layerRoot))
            {
                violations.AddRange(PortabilityScanner
                    .FindEnginePathProtocolLiterals(File.ReadAllText(file))
                    .Select(literal => $"{layer}{Path.DirectorySeparatorChar}{Path.GetRelativePath(layerRoot, file)}: contains {literal}"));
            }
        }

        Assert.True(
            violations.Count == 0,
            "engine-free core projects must not contain engine path protocol literals:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void GameContent_ReadsContentOnlyThroughContentSource()
    {
        // I7：内容装载统一经 IContentSource（文件系统 / 引擎资源层各自提供原语）；
        // Game.Content 内直接 File./Directory. 读盘只允许出现在 FileSystemContentSource 所在文件。
        var violations = SourceRuleScanner.Scan(
            ArchitectureGuardPaths.ContentSourceRoot,
            [PortabilityScanner.ContentDirectIoRule]);

        Assert.True(
            violations.Count == 0,
            "Game.Content must load content through IContentSource, not direct file IO:\n" +
            string.Join("\n", violations));
    }

    [Theory]
    [InlineData("<TargetFramework>net10.0</TargetFramework>", 1)]
    [InlineData("<TargetFramework></TargetFramework>", 1)]
    [InlineData("<TargetFrameworks>net8.0;net10.0</TargetFrameworks>", 0)]
    [InlineData("<TargetFrameworks>net10.0;net8.0</TargetFrameworks>", 0)]
    [InlineData("<TargetFrameworks>net9.0;net10.0</TargetFrameworks>", 1)]
    [InlineData("<TargetFrameworks>net8.0;net9.0;net10.0</TargetFrameworks>", 1)]
    [InlineData("<TargetFrameworks>net8.0</TargetFrameworks>", 1)]
    [InlineData("", 1)]
    public void PortabilityScanner_DetectsTargetFrameworkRegression(string projectFragment, int expectedViolations)
    {
        var violations = PortabilityScanner.ScanTargetFrameworkText("Sample.csproj", projectFragment);

        Assert.Equal(expectedViolations, violations.Count);
    }

    [Theory]
    [InlineData("<PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.3\" />", 1)]
    [InlineData("<PackageReference Include=\"System.Text.Json\" Version=\"9.0.23\" />", 0)]
    [InlineData("<ProjectReference Include=\"..\\Game.Core\\Game.Core.csproj\" />", 0)]
    public void PortabilityScanner_DetectsPackageOutsideAllowList(string projectFragment, int expectedViolations)
    {
        var violations = PortabilityScanner.ScanPackageReferenceText("Sample.csproj", projectFragment);

        Assert.Equal(expectedViolations, violations.Count);
    }

    [Theory]
    [InlineData("public sealed class LocalSaveStore { }", "LocalSaveStore")]
    [InlineData("public sealed record OnlineSettingsRecord(int Version);", "OnlineSettingsRecord")]
    [InlineData("public sealed class LocalUserSettingsStore(IUserDirectory d) { }", "LocalUserSettingsStore")]
    [InlineData("public sealed class GodotUserDirectory : IUserDirectory { }", null)]
    [InlineData("// LocalSaveStore/LocalProfileStore 走完 profile 写盘", null)]
    [InlineData("", null)]
    public void PortabilityScanner_DetectsStoreDeclarationInText(string sourceFragment, string? expectedName)
    {
        var names = PortabilityScanner.FindStoreDeclarationNames(sourceFragment);

        Assert.Equal(expectedName is null ? [] : [expectedName], names);
    }

    [Theory]
    [InlineData("var path = \"user://saves/save-slot-1.json\";", 1)]
    [InlineData("var data = \"res://data\";", 1)]
    [InlineData("var a = \"user://x\"; var b = \"res://y\";", 2)]
    [InlineData("// user:// and res:// mentioned in a comment only", 0)]
    [InlineData("var p = Path.Combine(root, \"saves/profile.json\");", 0)]
    public void PortabilityScanner_DetectsEnginePathProtocolLiteralInText(string sourceFragment, int expectedCount)
    {
        var literals = PortabilityScanner.FindEnginePathProtocolLiterals(sourceFragment);

        Assert.Equal(expectedCount, literals.Count);
    }

    [Theory]
    [InlineData("var json = File.ReadAllText(path);", 1)]
    [InlineData("if (Directory.Exists(p)) { }", 1)]
    [InlineData("var x = Path.DirectorySeparatorChar;", 0)]
    [InlineData("if (!source.FileExists(fileName)) { }", 0)]
    public void ContentDirectIoRule_DetectsDirectFileOrDirectoryCalls(string sourceFragment, int expectedViolations)
    {
        // I7 文本级负例：规则本身必须识别 File./Directory. 调用，且不误报 Path.DirectorySeparatorChar、
        // IContentSource.FileExists 等同名成员；目录级扫描与豁免见 GameContent_ReadsContentOnlyThroughContentSource
        // 与 ArchitectureGuardNegativeTests.ContentGuard_DetectsDirectFileIoInGameContent。
        var matches = PortabilityScanner.ContentDirectIoRule.Build().Matches(sourceFragment).Count;

        Assert.Equal(expectedViolations, matches);
    }

    private static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }
}
