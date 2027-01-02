using Xunit;

namespace Game.Tests.Architecture;

/// <summary>
/// 规则组 J：系统时间读取边界（时钟端口）。
/// <para>
/// 核心/应用/基础设施层只能经注入的 <see cref="Game.Foundation.Abstractions.IClock"/> 读取时间，
/// 不得直接读系统时钟。规则层（Game.Core / Game.Application）、基础设施层（Game.Infrastructure）
/// 与宿主（Game.Godot）都在扫描范围；核心侧唯一豁免是时钟端口实现本身（<c>Abstractions/IClock.cs</c>）。
/// </para>
/// <para>
/// Game.Godot 只能经宿主保存的同一时钟实例（<c>Game.Godot.HostClock</c>）与
/// <see cref="Game.Core.Model.DailyResetCalendar"/> 取时间；其文件级豁免逐条登记在
/// <see cref="GodotTimeExemptions"/>，并同步写入 <c>docs/architecture/architecture-guards.md</c> 的 J 组表。
/// </para>
/// <para>
/// Game.Headless 不参与本守卫（其日志行/导出文件时间属于宿主诊断/元数据，已作为显式豁免登记在
/// <c>docs/architecture/architecture-guards.md</c> §5 J 组）。
/// </para>
/// </summary>
public sealed class TimeSourceBoundaryGuardTests
{
    /// <summary>
    /// 直接读取系统时间的模式。覆盖 Utc/本地/Today 三种；<c>.Date</c> 不单列（其前缀
    /// <c>DateTime.Now</c>/<c>DateTimeOffset.Now</c> 已被捕获）。
    /// </summary>
    internal static readonly string[] DirectSystemTimePatterns =
    [
        @"DateTime\.UtcNow",
        @"DateTime\.Now",
        @"DateTime\.Today",
        @"DateTimeOffset\.UtcNow",
        @"DateTimeOffset\.Now",
    ];

    /// <summary>Game.Core 内唯一豁免：时钟端口实现文件（相对 src/Game.Core）。</summary>
    internal const string ClockImplementationFile = "Abstractions/IClock.cs";

    /// <summary>
    /// Game.Infrastructure 的文件级豁免（相对 src/Game.Infrastructure，只减不增）。
    /// 2026-12-02 建立时为空：<c>HttpOnlineService</c> 与 <c>LocalSaveStore</c> 均已改走注入 <c>IClock</c>。
    /// 新增条目必须在本数组登记并在 architecture-guards.md 写明去向。
    /// </summary>
    internal static readonly string[] InfrastructureTimeExemptions = [];

    /// <summary>
    /// Game.Godot 的文件级豁免（相对 src/Game.Godot，只减不增）。
    /// 每条都必须写清用途与理由，并同步登记在 architecture-guards.md 的 J 组豁免表。
    /// </summary>
    internal static readonly string[] GodotTimeExemptions =
    [
        // 纯开发冒烟场景：achievement 探针 id 的 ticks 与日志行前缀时间戳，不参与游戏规则时间。
        "Dev/DevTestScene.cs",
        // 主菜单美术预览工具：导出截图/JSON 的文件名时间戳，不参与游戏规则时间。
        "UI/MainMenu/AssetPreviewPanel.cs",
    ];

    [Fact]
    public void CoreApplicationInfrastructure_HaveNoDirectSystemTimeReads()
    {
        var violations = new List<SourceScanViolation>();
        violations.AddRange(ScanLayer("Game.Foundation", ClockImplementationFile));
        violations.AddRange(ScanLayer("Game.Foundation.Hosting"));
        violations.AddRange(ScanLayer("Game.Modules.Economy"));
        violations.AddRange(ScanLayer("Game.Modules.Quests"));
        violations.AddRange(ScanLayer("Game.Modules.Cards"));
        violations.AddRange(ScanLayer("Game.Core"));
        violations.AddRange(ScanLayer("Game.Application"));
        violations.AddRange(ScanLayer("Game.Infrastructure", InfrastructureTimeExemptions));

        Assert.True(
            violations.Count == 0,
            "Foundation/Core/Application/Infrastructure must read time through IClock, not the system clock " +
            "(only Game.Foundation/Abstractions/IClock.cs is exempt):\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void ClockPortImplementation_IsTheOnlyAllowedSystemClockRead()
    {
        // 防止守卫空转：确认端口实现里确实存在系统时间读取，且只因文件豁免而未被报告。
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
        // 规则有效性负例：临时样本里植入三种系统时间读取，扫描器必须全部报告。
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

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotHost_HaveNoDirectSystemTimeReads()
    {
        var violations = ScanLayer("Game.Godot", GodotTimeExemptions);

        Assert.True(
            violations.Count == 0,
            "The Godot host must read time through the host-held clock (Game.Godot.HostClock) and " +
            "DailyResetCalendar, not the system clock (only the registered exemptions may do so):\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotTimeExemptions_AreExistingHostFilesRegisteredInDocs()
    {
        var docPath = Path.Combine(
            ArchitectureGuardPaths.RepoRoot,
            "docs",
            "architecture",
            "architecture-guards.md");
        Assert.True(File.Exists(docPath), $"Guard documentation must exist: {docPath}");
        var docText = File.ReadAllText(docPath);

        foreach (var exemption in GodotTimeExemptions)
        {
            var hostFile = Path.Combine(
                ArchitectureGuardPaths.GodotSourceRoot,
                exemption.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(
                File.Exists(hostFile),
                $"Exempted Godot host file does not exist (stale exemption): {exemption}");
            Assert.Contains($"src/Game.Godot/{exemption}", docText, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void GodotHostTimeGuard_DetectsInjectedSystemTimeRead()
    {
        // 规则有效性负例：宿主扫描范围（src/Game.Godot）必须与核心共用同一扫描器与规则集合。
        var sandbox = Directory.CreateTempSubdirectory("iml-godot-time-guard-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(sandbox, "Panel.cs"), "var t = DateTime.UtcNow;\n");

            var rules = DirectSystemTimePatterns
                .Select(pattern => new SourceScanRule("J.godot-negative", "negative sample", pattern))
                .ToList();

            var violations = SourceRuleScanner.Scan(sandbox, rules);

            Assert.Single(violations);
            Assert.Equal("J.godot-negative", violations[0].RuleId);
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
                "Core/Application/Infrastructure must obtain time through the injected IClock port",
                pattern,
                excludedFiles.Length == 0 ? null : excludedFiles))
            .ToList();

        return SourceRuleScanner.Scan(Path.Combine(ArchitectureGuardPaths.SrcRoot, layer), rules);
    }
}
