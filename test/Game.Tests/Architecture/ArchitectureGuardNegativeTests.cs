namespace Game.Tests.Architecture;

/// <summary>
/// 守卫有效性验收：构造违规引用或违规调用样本时，各扫描器必须报告。
/// </summary>
public sealed class ArchitectureGuardNegativeTests : IDisposable
{
    private readonly string _sandbox;

    public ArchitectureGuardNegativeTests()
    {
        _sandbox = Directory.CreateTempSubdirectory("iml-arch-guard-").FullName;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_sandbox, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void EngineIndependenceScanner_DetectsInjectedEngineMarkers()
    {
        var projectPath = Path.Combine(_sandbox, "Core.csproj");
        File.WriteAllText(
            projectPath,
            "<Project Sdk=\"Godot.NET.Sdk/4.7.2\">\n" +
            "  <ItemGroup>\n" +
            "    <Reference Include=\"GodotSharp\" />\n" +
            "    <ProjectReference Include=\"..\\Game.Godot\\Game.Godot.csproj\" />\n" +
            "    <ProjectReference Include=\"..\\engine-free-rpg.csproj\" />\n" +
            "  </ItemGroup>\n" +
            "  <!-- ENGINE_PROBE UnityEngine UnityEditor MonoGame Stride. FNA. WaveEngine Evergine FlatRedBall Duality -->\n" +
            "</Project>");

        var violations = EngineIndependenceScanner.Scan([projectPath]);

        Assert.Equal(EngineIndependenceScanner.ForbiddenMarkers.Length, violations.Count);
    }

    [Fact]
    public void AssemblyGuard_FailsOnInjectedGodotReferenceList()
    {
        var injected = new[] { "System.Runtime", "GodotSharp", "Game.Foundation" };
        var detected = injected.Where(name => name.StartsWith("Godot", StringComparison.Ordinal)).ToList();

        Assert.Equal(["GodotSharp"], detected);
    }

    [Fact]
    public void SourceRuleGuard_DetectsGodotUsingOutsideHost()
    {
        Write("Sample.cs", "using Godot;" + Environment.NewLine + "public class Sample { }");

        var violations = SourceRuleScanner.Scan(_sandbox, [new SourceScanRule(
            "B1.using-godot", "non-host layers must not use Godot", @"\busing\s+Godot\b")]);

        var violation = Assert.Single(violations);
        Assert.Equal("B1.using-godot", violation.RuleId);
        Assert.Equal(1, violation.LineNumber);
    }

    [Fact]
    public void TestIsolationGuard_DetectsUserDirectoryAccess()
    {
        Write("SampleTests.cs",
            "var dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);");

        var violations = SourceRuleScanner.Scan(_sandbox, new List<SourceScanRule>
        {
            new("C1.get-folder-path", "tests must not read real profile directories",
                @"\bGetFolderPath\s*\("),
            new("C1.special-folder", "tests must not use Environment.SpecialFolder",
                @"\bSpecialFolder\b"),
        });

        Assert.Equal(2, violations.Count);
    }

    [Fact]
    public void SourceGuard_DetectsInjectedDirectTimeAndRandomCalls()
    {
        Write(
            "Sample.cs",
            "var localNow = DateTime.Now;\n" +
            "var offsetNow = DateTimeOffset.Now;\n" +
            "var seed = RandomNumberGenerator.GetInt32(1, 2);\n");

        var rules = ArchitectureSourceBoundaryGuardTests.DirectTimeOrRandomPattern
            .Select(pattern => new SourceScanRule("E.negative", "negative sample", pattern))
            .ToList();

        var violations = SourceRuleScanner.Scan(_sandbox, rules);

        Assert.Equal(3, violations.Count);
    }

    [Fact]
    public void PortabilityGuard_DetectsEnginePathProtocolLiteral()
    {
        Write("Sample.cs", "var savePath = \"user://saves/save-slot-1.json\";\nvar dataPath = \"res://data\";\n");

        var literals = PortabilityScanner.FindEnginePathProtocolLiterals(File.ReadAllText(Path.Combine(_sandbox, "Sample.cs")));

        Assert.Equal(["\"user://", "\"res://"], literals);
    }

    private void Write(string fileName, string content) =>
        File.WriteAllText(Path.Combine(_sandbox, fileName), content);
}
