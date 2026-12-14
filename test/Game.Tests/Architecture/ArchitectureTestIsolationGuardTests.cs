using Xunit;

namespace Game.Tests.Architecture;

/// <summary>
/// 规则组 C：测试数据隔离守卫。
/// 依据 docs/game-framework-architecture-roadmap.md §4.1（吸收自参考项目）：
/// 测试使用隔离的数据目录，不读取真实本机存档/用户目录；测试不加载 Godot 宿主。
/// 例外：test/Game.Tests/Architecture 是守卫自身的规则定义场所（规则文本与负例
/// 样本必然包含被禁模式），按精确目录排除；其余测试源码全部受检。
/// </summary>
public sealed class ArchitectureTestIsolationGuardTests
{
    private static readonly string[] GuardDefinitionDirectory = ["Game.Tests/Architecture"];

    [Fact]
    public void TestSources_DoNotTouchHostUserDirectories()
    {
        var rules = new List<SourceScanRule>
        {
            new("C1.user-protocol", "tests must not read Godot user:// storage", @"user://"),
            new("C1.get-folder-path", "tests must not read real profile directories",
                @"\bGetFolderPath\s*\("),
            new("C1.special-folder", "tests must not use Environment.SpecialFolder",
                @"\bSpecialFolder\b"),
            new("C1.app-userdata", "tests must not read Godot app_userdata paths",
                @"app_userdata"),
        };

        var violations = SourceRuleScanner.Scan(
            ArchitectureGuardPaths.TestRoot,
            rules,
            GuardDefinitionDirectory);

        Assert.True(
            violations.Count == 0,
            "Tests must stay isolated from real user data directories:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void TestSources_DoNotUseAbsoluteMachinePaths()
    {
        // 测试只能使用输出目录内被拷贝的 data 副本或临时目录；禁止机器特定绝对路径。
        var violations = SourceRuleScanner.Scan(
            ArchitectureGuardPaths.TestRoot,
            [new SourceScanRule(
                "C1.machine-absolute-path",
                "tests must not hardcode machine-specific absolute paths",
                @"@?""[A-Za-z]:\\")],
            GuardDefinitionDirectory);

        Assert.True(
            violations.Count == 0,
            "Tests must not hardcode machine-specific absolute paths:\n" +
            string.Join("\n", violations));
    }
}
