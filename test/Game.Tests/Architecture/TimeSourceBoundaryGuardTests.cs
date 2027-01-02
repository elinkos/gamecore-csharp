namespace Game.Tests.Architecture;

/// <summary>
/// 规则组 J：系统时间读取边界（时钟端口）。
/// 六个纯净核心/模块程序集只能经注入的 <see cref="Game.Foundation.Abstractions.IClock"/> 读取时间，
/// 唯一豁免为时钟端口实现文件 <c>Game.Foundation/Abstractions/IClock.cs</c>。
/// </summary>
public sealed class TimeSourceBoundaryGuardTests
{
    internal static readonly string[] DirectSystemTimePatterns =
    [
        @"DateTime\.UtcNow",
        @"DateTime\.Now",
        @"DateTime\.Today",
        @"DateTimeOffset\.UtcNow",
        @"DateTimeOffset\.Now",
    ];

    internal const string ClockImplementationFile = "Abstractions/IClock.cs";

    [Fact]
    public void CoreAndModuleLayers_HaveNoDirectSystemTimeReads()
    {
        var violations = new List<SourceScanViolation>();
        violations.AddRange(ScanLayer("Game.Foundation", ClockImplementationFile));

        foreach (var layer in ArchitectureGuardPaths.NonHostAssemblyNames.Where(static name => name != "Game.Foundation"))
        {
            violations.AddRange(ScanLayer(layer));
        }

        Assert.True(
            violations.Count == 0,
            "Core and module layers must read time through IClock, not the system clock " +
            "(only Game.Foundation/Abstractions/IClock.cs is exempt):\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void ClockPortImplementation_IsTheOnlyAllowedSystemClockRead()
    {
        var clockPath = Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Foundation", ClockImplementationFile);
        Assert.True(File.Exists(clockPath), $"{ClockImplementationFile} must exist as the IClock implementation.");
        Assert.Contains("DateTimeOffset.UtcNow", File.ReadAllText(clockPath), StringComparison.Ordinal);

        var withExemption = ScanLayer("Game.Foundation", ClockImplementationFile);
        Assert.DoesNotContain(
            withExemption,
            violation => violation.FilePath.EndsWith("IClock.cs", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TimeSourceGuard_DetectsInjectedSystemTimeRead()
    {
        var sandbox = Directory.CreateTempSubdirectory("iml-time-guard-").FullName;
        try
        {
            File.WriteAllText(
                Path.Combine(sandbox, "Sample.cs"),
                "var a = DateTime.UtcNow;\n" +
                "var b = DateTimeOffset.Now;\n" +
                "var c = DateTime.Today;\n");

            var rules = DirectSystemTimePatterns
                .Select(pattern => new SourceScanRule("J.negative", "negative sample", pattern))
                .ToList();

            var violations = SourceRuleScanner.Scan(sandbox, rules);

            Assert.Equal(3, violations.Count);
            Assert.All(violations, violation => Assert.Equal("J.negative", violation.RuleId));
        }
        finally
        {
            Directory.Delete(sandbox, recursive: true);
        }
    }

    private static IReadOnlyList<SourceScanViolation> ScanLayer(string layer, params string[] excludedFiles)
    {
        var rules = DirectSystemTimePatterns
            .Select(pattern => new SourceScanRule(
                "J.no-direct-system-time",
                "Core and module layers must obtain time through the injected IClock port",
                pattern,
                excludedFiles.Length == 0 ? null : excludedFiles))
            .ToList();

        return SourceRuleScanner.Scan(Path.Combine(ArchitectureGuardPaths.SrcRoot, layer), rules);
    }
}
