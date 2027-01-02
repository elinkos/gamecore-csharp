namespace Game.Tests.Architecture;

/// <summary>
/// 规则组 B / E / H9：纯净核心源码级边界守卫。
/// </summary>
public sealed class ArchitectureSourceBoundaryGuardTests
{
    /// <summary>规则组 E：核心与模块禁直接平台时钟/随机调用。</summary>
    internal static readonly string[] DirectTimeOrRandomPattern =
    [
        @"DateTime\.UtcNow",
        @"DateTimeOffset\.UtcNow",
        @"DateTime\.Now",
        @"DateTimeOffset\.Now",
        @"Random\.Shared",
        @"new Random\(",
        @"RandomNumberGenerator\.",
    ];

    [Fact]
    public void NonGodotLayers_HaveNoGodotSourceMarkers()
    {
        var rules = new List<SourceScanRule>
        {
            new("B1.using-godot", "non-host layers must not use Godot", @"\busing\s+Godot\b"),
            new("B2.res-protocol", @"res:// is host-adapter only", @"res://"),
            new("B2.user-protocol", @"user:// is host-adapter only", @"user://"),
        };

        var violations = new List<SourceScanViolation>();
        foreach (var layer in ArchitectureGuardPaths.NonHostAssemblyNames)
        {
            violations.AddRange(SourceRuleScanner.Scan(
                Path.Combine(ArchitectureGuardPaths.SrcRoot, layer),
                rules));
        }

        Assert.True(
            violations.Count == 0,
            "Pure core/module layers must stay free of Godot/engine-protocol markers:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void CoreLayers_HaveNoDirectTimeOrRandomCallsOutsideEngineImplementations()
    {
        var foundationRules = DirectTimeOrRandomPattern.Select(pattern => new SourceScanRule(
            "E.core-no-direct-platform-call",
            "Foundation rule layer must not read system time or global random directly",
            pattern,
            [
                "Abstractions/IClock.cs",
                "Engine/SystemRandomService.cs",
                "Engine/DeterministicRandomService.cs",
            ])).ToList();

        var strictRules = DirectTimeOrRandomPattern.Select(pattern => new SourceScanRule(
            "E.core-no-direct-platform-call",
            "Core/module layers must not read system time or global random directly",
            pattern)).ToList();

        var violations = new List<SourceScanViolation>();
        violations.AddRange(SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Foundation"),
            foundationRules));

        foreach (var layer in ArchitectureGuardPaths.NonHostAssemblyNames.Where(static name => name != "Game.Foundation"))
        {
            violations.AddRange(SourceRuleScanner.Scan(
                Path.Combine(ArchitectureGuardPaths.SrcRoot, layer),
                strictRules));
        }

        Assert.True(
            violations.Count == 0,
            "Core/module layers must obtain time/random via injected ports:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void FoundationHostingPersistence_WritesThroughAtomicFileWriter()
    {
        var hostingPersistenceRoot = Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Foundation.Hosting", "Persistence");
        var atomicRule = new SourceScanRule(
            "H9.persistence-atomic-writer",
            "Game.Foundation.Hosting persistence must write through AtomicFileWriter, not direct File writes",
            @"\bFile\s*\.\s*(WriteAllText|AppendAllText|WriteAllBytes)\s*\(");

        var violations = SourceRuleScanner.Scan(hostingPersistenceRoot, [atomicRule]);
        Assert.True(
            violations.Count == 0,
            "Persistence must write through AtomicFileWriter:\n" +
            string.Join("\n", violations));

        var fsStorageSource = File.ReadAllText(Path.Combine(hostingPersistenceRoot, "FileSystemPersistenceStorage.cs"));
        Assert.Contains("AtomicFileWriter.", fsStorageSource, StringComparison.Ordinal);
    }
}
