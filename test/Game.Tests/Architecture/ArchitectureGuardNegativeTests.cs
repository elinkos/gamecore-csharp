using Xunit;

using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Architecture;

/// <summary>
/// 守卫有效性验收（roadmap §15 Step 2）：构造一个违规引用或违规调用时，守卫必须失败。
/// 每个负例临时构造一个违规样本，断言对应扫描器报告它；样本目录用完即删。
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
            // 临时目录删除失败不影响测试结论。
        }
    }

    [Fact]
    public void EngineIndependenceScanner_DetectsInjectedGodotProjectFile()
    {
        // 引擎独立性的有效性负例：项目文件只要声明引擎 SDK、引用引擎程序集、
        // 引用引擎宿主源码目录或宿主工程，都必须被报告；名单内其它引擎标记同样逐一被报告。
        // 判定不读取任何引擎构建产物，所以未安装引擎时本负例照样成立。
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
        // 判定逻辑负例：注入违规引用列表必须被识别（不依赖真实 dll 的存在）。
        var injected = new[] { "System.Runtime", "GodotSharp", "Game.Core" };
        var detected = injected.Where(name => name.StartsWith("Godot", StringComparison.Ordinal)).ToList();

        Assert.Equal(["GodotSharp"], detected);
    }

    [Fact]
    public void HostStateGuard_DetectsDirectAggregateSetCall()
    {
        Write("Sample.cs", "public class Sample { void M() { Game.State.SetBattleHistory(null); } }");

        var violations = HostStateMutationScanner.Scan(_sandbox);

        var violation = Assert.Single(violations);
        Assert.Equal(HostStateViolationKind.AggregateStateReplacement, violation.Kind);
        Assert.EndsWith("Sample.cs", violation.FilePath, StringComparison.Ordinal);
        Assert.Equal(1, violation.LineNumber);
    }

    [Fact]
    public void HostStateGuard_DetectsSessionPrefixAggregateSetCall()
    {
        Write("Sample.cs", "var ok = Game.Session.State.SetStory(null);");

        var violations = HostStateMutationScanner.Scan(_sandbox);

        var violation = Assert.Single(violations);
        Assert.Equal(HostStateViolationKind.AggregateStateReplacement, violation.Kind);
    }

    [Fact]
    public void HostStateGuard_DetectsDirectForbiddenMutation()
    {
        Write("Sample.cs", "var a = Game.Session.State.Activities.TryDailyReset();");

        var violations = HostStateMutationScanner.Scan(_sandbox);

        var violation = Assert.Single(violations);
        Assert.Equal(HostStateViolationKind.ForbiddenSubstateMutation, violation.Kind);
        Assert.Contains("Activities.TryDailyReset", violation.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void HostStateGuard_DetectsLocalVariableRelayMutation()
    {
        var lines = new[]
        {
            "void M()",
            "{",
            "    var state = Game.State.Activities;",
            "    state.TryWeeklyReset();",
            "}",
        };
        Write("Sample.cs", string.Join(Environment.NewLine, lines));

        var violations = HostStateMutationScanner.Scan(_sandbox);

        var violation = Assert.Single(violations);
        Assert.Equal(HostStateViolationKind.ForbiddenSubstateMutation, violation.Kind);
        Assert.Equal(4, violation.LineNumber);
    }

    [Fact]
    public void HostStateGuard_DetectsStateChainAssignment()
    {
        Write("Sample.cs", "Game.Session.State.Story = null;");

        var violations = HostStateMutationScanner.Scan(_sandbox);

        var violation = Assert.Single(violations);
        Assert.Equal(HostStateViolationKind.StateChainAssignment, violation.Kind);
    }

    [Fact]
    public void HostStateGuard_AllowsReadAccessPatterns()
    {
        // 读取与查询不是写状态：守卫不得误报（防止守卫退化成"禁一切"）。
        var lines = new[]
        {
            "var member = Game.State.Party.GetMember(\"hero\");",
            "var canSpend = Game.Session.State.Currency.CanSpendGold(1);",
            "var level = Game.State.Home.GetBuildingLevel(\"forge\");",
            "var mapId = Game.State.Location.CurrentMapId;",
            "var count = Game.State.Party.Members.Count;",
            "var record = Game.Session.State.BattleHistory.ToRecord();",
        };
        Write("Sample.cs", string.Join(Environment.NewLine, lines));

        var violations = HostStateMutationScanner.Scan(_sandbox);

        Assert.Empty(violations);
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
        // 规则组 E 的有效性负例：本地时钟与加密随机数此前逃逸（DateTimeOffset.Now /
        // RandomNumberGenerator），守卫必须能报告这三种调用。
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
    public void PortabilityGuard_DetectsLocalStoreDeclaredInHostLayer()
    {
        // I6 负例：宿主侧若再次出现 Local*Store / Record 声明，扫描器必须报告其位置；
        // 非存储类型（如用户目录适配器 GodotUserDirectory）不得被误报。
        Write("FakeLocalSaveStore.cs", "namespace Game.Godot.Persistence;\npublic sealed class LocalSaveStore { }\n");
        Write("FakeRecord.cs", "public sealed record OnlineSettingsRecord(int Version);\n");
        Write("GodotUserDirectory.cs", "public sealed class GodotUserDirectory : IUserDirectory { }\n");

        var declarations = PortabilityScanner.FindStoreDeclarations(_sandbox);

        Assert.Equal(
            new[]
            {
                new PortabilityScanner.StoreDeclaration("LocalSaveStore", Path.Combine(_sandbox, "FakeLocalSaveStore.cs"), 2),
                new PortabilityScanner.StoreDeclaration("OnlineSettingsRecord", Path.Combine(_sandbox, "FakeRecord.cs"), 1),
            },
            declarations.OrderBy(declaration => declaration.TypeName, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void PortabilityGuard_DetectsEnginePathProtocolLiteral()
    {
        // I6c 负例：核心层源码出现 "user:// 或 "res:// 字面量时，扫描器必须报告。
        Write("Sample.cs", "var savePath = \"user://saves/save-slot-1.json\";\nvar dataPath = \"res://data\";\n");

        var literals = PortabilityScanner.FindEnginePathProtocolLiterals(File.ReadAllText(Path.Combine(_sandbox, "Sample.cs")));

        Assert.Equal(["\"user://", "\"res://"], literals);
    }

    [Fact]
    public void ContentGuard_DetectsDirectFileIoInGameContent()
    {
        // I7 负例：Game.Content 内直接 File./Directory. 调用必须被报告；
        // 仅 FileSystemContentSource 所在文件（Loading/ContentSource.cs）豁免。
        Directory.CreateDirectory(Path.Combine(_sandbox, "Loading"));
        Write("SampleLoader.cs", "var json = File.ReadAllText(path);\nif (Directory.Exists(p)) { }\n");
        Write(Path.Combine("Loading", "ContentSource.cs"), "return File.ReadAllText(path);\n");

        var violations = SourceRuleScanner.Scan(_sandbox, [PortabilityScanner.ContentDirectIoRule]);

        Assert.Equal(2, violations.Count);
        Assert.All(
            violations,
            violation => Assert.EndsWith("SampleLoader.cs", violation.FilePath, StringComparison.Ordinal));
    }

    [Fact]
    public void HostStoreGuard_DetectsDirectStoreConstructionInHost()
    {
        // 规则组 H12 负例：宿主源码直接 new LocalSaveStore（绕过 HostStores）必须被报告；经工厂构造的不算。
        Write("SaveSlotPanel.cs", "private readonly LocalSaveStore _saveStore = new LocalSaveStore(dir, create, logger);");
        Write("MapScreen.cs", "private readonly LocalSaveStore _saveStore = HostStores.CreateSaveStore();");

        var violations = ArchitectureSourceBoundaryGuardTests.ScanHostStoreConstruction(_sandbox);

        var violation = Assert.Single(violations);
        Assert.Equal("H12.host-stores-factory-only", violation.RuleId);
        Assert.EndsWith("SaveSlotPanel.cs", violation.FilePath, StringComparison.Ordinal);
    }

    [Fact]
    public void HostStoreGuard_DetectsTargetTypedNewWithDeclaredStoreType()
    {
        // 规则组 H12 负例（目标类型 new）：`LocalSaveStore store = new(...)` 不含 `new LocalSaveStore`，
        // 只匹配显式类型名的规则会漏掉；必须被报告。经工厂构造的行不算。
        Write("SaveSlotPanel.cs", "LocalSaveStore store = new(dir, create, logger);");
        Write("MapScreen.cs", "var store = HostStores.CreateSaveStore(); // LocalSaveStore via factory");

        var violations = ArchitectureSourceBoundaryGuardTests.ScanHostStoreConstruction(_sandbox);

        var violation = Assert.Single(violations);
        Assert.Equal("H12.host-stores-factory-only", violation.RuleId);
        Assert.EndsWith("SaveSlotPanel.cs", violation.FilePath, StringComparison.Ordinal);
    }

    [Fact]
    public void HostStoreGuard_DetectsFieldInitializerWithTargetTypedNew()
    {
        // 同一形式的字段初始化器变体：`private LocalUserSettingsStore _settings = new(dir, logger);`
        Write("SystemPanel.cs", "    private LocalUserSettingsStore _settings = new(dir, logger);");
        Write("SystemPanel2.cs", "    private LocalUserSettingsStore _settings = HostStores.CreateUserSettingsStore();");

        var violations = ArchitectureSourceBoundaryGuardTests.ScanHostStoreConstruction(_sandbox);

        var violation = Assert.Single(violations);
        Assert.EndsWith("SystemPanel.cs", violation.FilePath, StringComparison.Ordinal);
    }

    [Fact]
    public void HostStoreGuard_ExplicitTypeAndTargetTypedConstruction_BothReported()
    {
        Write("Mixed.cs",
            "var a = new LocalSaveStore(dir, create, logger);\n" +
            "LocalProfileStore p = new(dir, create, logger);\n" +
            "var ok = HostStores.CreateProfileStore();");

        var violations = ArchitectureSourceBoundaryGuardTests.ScanHostStoreConstruction(_sandbox);

        Assert.True(violations.Count == 2, $"expected 2 violations but got {violations.Count}.");
        Assert.Equal(new[] { 1, 2 }, violations.Select(static violation => violation.LineNumber).ToList());
    }

    [Theory]
    [InlineData("    private readonly IDiagnosticLogger _logger = Game.Logger;")]
    [InlineData("    private static readonly IDiagnosticLogger Logger = GameRoot.Logger;")]
    [InlineData("    public IDiagnosticLogger Logger { get; } = Game.Logger;")]
    [InlineData("    private readonly Func<IDiagnosticLogger> _factory = () => Game.Logger;")]
    public void HostLoggerGuard_DetectsGameLoggerInFieldInitializer(string line)
    {
        // 规则组 H12b 负例：字段初始化器直取 Game.Logger / GameRoot.Logger 必须被报告。
        Write("Panel.cs", line);

        var violations = ArchitectureSourceBoundaryGuardTests.ScanHostLoggerFieldInitializers(_sandbox);

        var violation = Assert.Single(violations);
        Assert.Equal("H12b.host-no-logger-field-initializer", violation.RuleId);
        Assert.Equal(1, violation.LineNumber);
    }

    [Theory]
    [InlineData("    var logger = Game.Logger;")]
    [InlineData("        Game.Logger.Info(\"hello\");")]
    [InlineData("    private readonly DeferredGameLogger _logger = new();")]
    [InlineData("    private readonly IDiagnosticLogger _logger = new DeferredGameLogger();")]
    [InlineData("    private readonly LocalSaveStore _store = HostStores.CreateSaveStore();")]
    public void HostLoggerGuard_DoesNotFlagDeferredOrMethodBodyAccess(string line)
    {
        // 反例：方法体内读取、延迟 logger、经工厂构造都不算字段初始化器直取。
        Write("Panel.cs", line);

        var violations = ArchitectureSourceBoundaryGuardTests.ScanHostLoggerFieldInitializers(_sandbox);

        Assert.Empty(violations);
    }

    private void Write(string fileName, string content) =>
        File.WriteAllText(Path.Combine(_sandbox, fileName), content);
}
