namespace Game.Tests.Architecture;

/// <summary>
/// 可移植性守卫（规则组 I3 / I4 / I6c）：
/// 所有核心与模块项目必须多目标 net8.0;net10.0、开启 IsAotCompatible、双目标零 NuGet 包依赖、
/// 不引用引擎、且源码中不含引擎路径协议字面量。
/// </summary>
public sealed class PortabilityGuardTests
{
    private static readonly string RootBuildProps = Path.Combine(ArchitectureGuardPaths.RepoRoot, "Directory.Build.props");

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
    public void CoreProjects_DeclareZeroNuGetPackages()
    {
        var violations = EngineIndependenceScanner.CoreProjectPaths(ArchitectureGuardPaths.RepoRoot)
            .Append(RootBuildProps)
            .Where(File.Exists)
            .Select(path => (Name: Path.GetFileName(path), Text: File.ReadAllText(path)))
            .SelectMany(project => PortabilityScanner.ScanPackageReferenceText(project.Name, project.Text))
            .ToArray();

        Assert.True(
            violations.Length == 0,
            "engine-free core projects must stay strictly zero-NuGet on both net8.0 and net10.0:\n" +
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
    public void CoreProjects_HaveNoEnginePathProtocolLiterals()
    {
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
    [InlineData("<PackageReference Include=\"System.Text.Json\" Version=\"9.0.23\" />", 1)]
    [InlineData("<ProjectReference Include=\"..\\Game.Foundation\\Game.Foundation.csproj\" />", 0)]
    public void PortabilityScanner_DetectsAnyPackageReference(string projectFragment, int expectedViolations)
    {
        var violations = PortabilityScanner.ScanPackageReferenceText("Sample.csproj", projectFragment);

        Assert.Equal(expectedViolations, violations.Count);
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
}
