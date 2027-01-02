using Xunit;

using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Architecture;

/// <summary>
/// 规则组 B：源码级边界守卫（程序集引用检查覆盖不到的宿主内部边界）。
/// 依据 docs/architecture-boundaries-and-migration.md §2：
/// - Core/Content/Application/Infrastructure/Headless/StoryDsl 不出现 Godot 标记（B1）。
/// - res://、user:// 是 Godot 宿主专属协议（B2）。
/// - Game.Content 不修改 GameState（B3）。
/// - 宿主不得直接写 GameState（整块替换 / 禁区 mutation / 链上赋值）（B4-B6）。
/// </summary>
public sealed class ArchitectureSourceBoundaryGuardTests
{
    private static readonly string[] NonGodotLayerRoots =
    [
        "Game.Foundation",
        "Game.Core",
        "Game.Content",
        "Game.Application",
        "Game.Infrastructure",
        "Game.Headless",
        "StoryDsl.Runtime",
    ];

    [Fact]
    public void NonGodotLayers_HaveNoGodotSourceMarkers()
    {
        var rules = new List<SourceScanRule>
        {
            new("B1.using-godot", "non-host layers must not use Godot", @"\busing\s+Godot\b"),
            new("B2.res-protocol", @"res:// is Godot-host only", @"res://"),
            new("B2.user-protocol", @"user:// is Godot-host only", @"user://"),
        };

        var violations = new List<SourceScanViolation>();
        foreach (var layer in NonGodotLayerRoots)
        {
            violations.AddRange(SourceRuleScanner.Scan(
                Path.Combine(ArchitectureGuardPaths.SrcRoot, layer),
                rules));
        }

        Assert.True(
            violations.Count == 0,
            "Non-host layers must stay free of Godot/source-protocol markers:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void GameContent_DoesNotReferenceGameState()
    {
        var violations = SourceRuleScanner.Scan(
            ArchitectureGuardPaths.ContentSourceRoot,
            [new SourceScanRule(
                "B3.content-no-gamestate",
                "Game.Content must not touch GameState (it assembles read-only content)",
                @"\bGameState\b")]);

        Assert.True(
            violations.Count == 0,
            "Game.Content must not reference GameState:\n" + string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotLayer_DoesNotReplaceGameStateAggregates()
    {
        var violations = HostStateMutationScanner.Scan(ArchitectureGuardPaths.GodotSourceRoot)
            .Where(v => v.Kind == HostStateViolationKind.AggregateStateReplacement)
            .ToList();

        Assert.True(
            violations.Count == 0,
            "Host code must not call GameState.SetXxx directly; state replacement belongs to " +
            "Application services (e.g. BattleHistoryService.ReplaceEntry):\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotLayer_DoesNotMutateForbiddenSubstates()
    {
        var violations = HostStateMutationScanner.Scan(ArchitectureGuardPaths.GodotSourceRoot)
            .Where(v => v.Kind == HostStateViolationKind.ForbiddenSubstateMutation)
            .ToList();

        Assert.True(
            violations.Count == 0,
            "Host code must not call forbidden sub-state mutations directly:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotLayer_DoesNotAssignThroughStateChain()
    {
        var violations = HostStateMutationScanner.Scan(ArchitectureGuardPaths.GodotSourceRoot)
            .Where(v => v.Kind == HostStateViolationKind.StateChainAssignment)
            .ToList();

        Assert.True(
            violations.Count == 0,
            "Host code must not assign through the GameState chain:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotLayer_DoesNotSettleBattlesOutsideGameplayActivity()
    {
        // 规则组 G：生产战斗结算只能由 BattleGameplayActivity.Complete 进入；
        // Godot 宿主直接调用 BattleService.CompleteBattle 会绕过 RunId 结算日志与生命周期。
        var violations = SourceRuleScanner.Scan(
            ArchitectureGuardPaths.GodotSourceRoot,
            [new SourceScanRule(
                "G1.battle-settlement-owner",
                "Godot host must settle battles through BattleGameplayActivity, not BattleService.CompleteBattle",
                @"BattleService\s*\.\s*CompleteBattle\s*\(")]);

        Assert.True(
            violations.Count == 0,
            "Godot host must not call BattleService.CompleteBattle directly:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotBattleFlow_DoesNotBypassActivityForItemOrAiCommands()
    {
        // 规则组 G3：物品使用与 AI 回合也必须经 BattleGameplayActivity.Dispatch，
        // 否则 stale 输入可绕过活动 phase/token 拒绝规则继续修改 Engine/State。
        var violations = SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "UI", "Battle"),
            [
                new SourceScanRule(
                    "G3.battle-item-command-owner",
                    "Battle item use must dispatch through BattleGameplayActivity",
                    @"BattleItemUseService\s*\.\s*Use\s*\("),
                new SourceScanRule(
                    "G3.battle-ai-command-owner",
                    "Battle AI planning/execution must dispatch through BattleGameplayActivity",
                    @"BattleAiTurnService\s*\.\s*(PlanTurn|ExecutePlannedMove|ExecutePlannedMainAction)\s*\("),
            ]);

        Assert.True(
            violations.Count == 0,
            "Battle item/AI commands must stay behind BattleGameplayActivity.Dispatch:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotBattleFlow_ConstructsBattleEnginesOnlyInTheFactory()
    {
        var violations = SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "UI", "Battle"),
            [new SourceScanRule(
                "G2.battle-engine-factory",
                "Production battle engines must be created by BattleEngineFactory",
                @"new\s+BattleEngine\s*\(",
                ["Flow/BattleEngineFactory.cs"])]);

        Assert.True(
            violations.Count == 0,
            "Battle engine construction must stay in BattleEngineFactory:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotUiSubscriptions_UseIsolatedVariants()
    {
        // 规则组 H1：UI 表现订阅必须使用 SubscribeIsolated/SubscribeAllIsolated。
        // 普通 Subscribe 会在 UI 回调异常时中断同一事件的关键业务订阅者与后续通知。
        var violations = SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "UI"),
            [new SourceScanRule(
                "H1.ui-isolated-subscriptions",
                "UI presentation subscriptions must use SubscribeIsolated/SubscribeAllIsolated",
                @"\.Subscribe(?:All)?\s*(?:<[^>]*>)?\s*\(")]);

        Assert.True(
            violations.Count == 0,
            "UI must subscribe with isolated variants for presentation callbacks:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void QuestService_KeepsItemAcquiredBusinessSubscriptionFailFast()
    {
        // 规则组 H2：ItemAcquired 是混合事件，QuestService 的业务订阅必须保持普通
        // Subscribe（fail-fast），不得用 PublishIsolated 静默吞掉任务进度失败。
        var questServicePath = Path.Combine(
            ArchitectureGuardPaths.SrcRoot,
            "Game.Application",
            "QuestService.cs");
        var source = File.ReadAllText(questServicePath);
        Assert.Contains("Events.Subscribe<ItemAcquiredEvent>", source, StringComparison.Ordinal);

        var violations = SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Application"),
            [new SourceScanRule(
                "H2.item-acquired-not-isolated",
                "ItemAcquired business publication must not be force-isolated",
                @"PublishIsolated\s*(?:<[^>]*>)?\s*\(\s*new\s+ItemAcquiredEvent")]);

        Assert.True(
            violations.Count == 0,
            "ItemAcquired must keep business failures visible:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void Application_DoesNotUseForceIsolatedPublishing()
    {
        // 规则组 H3：PublishIsolated 已删除。事件隔离只由 SubscribeIsolated
        // 在订阅端声明；应用层不得再把整类事件强行降级为隔离发布。
        var violations = SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Application"),
            [new SourceScanRule(
                "H3.no-force-isolated-publish",
                "Application must not call PublishIsolated; isolation belongs to subscriptions",
                @"\.\s*PublishIsolated\s*(?:<[^>]*>)?\s*\(")]);

        Assert.True(
            violations.Count == 0,
            "Application must not force-isolate event publication:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotUi_DoesNotOwnRuntimeInitializationOrProfilePersistence()
    {
        // 规则组 H4：周期重置/初始房间/全局 profile 写盘属于显式会话流程，
        // UI Refresh 与事件回调只能读状态。
        var violations = SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "UI"),
            [
                new SourceScanRule(
                    "H4.ui-no-runtime-state-write",
                    "UI must not run activity reset or initial room state writes",
                    @"\.\s*(?:EnsurePeriodReset|EnterInitialRoom)\s*\("),
                new SourceScanRule(
                    "H4.ui-no-profile-store",
                    "UI must not persist the global profile",
                    @"\bLocalProfileStore\b|\.\s*SaveCurrentProfile\s*\("),
            ]);

        Assert.True(
            violations.Count == 0,
            "UI must leave runtime initialization and profile persistence to explicit flows:\n" +
            string.Join("\n", violations));
    }

    /// <summary>宿主内唯一允许直接构造本地存储的文件（相对 GodotSourceRoot，'/' 分隔）。</summary>
    internal const string HostStoresRelativeFile = "Persistence/HostStores.cs";

    /// <summary>
    /// 规则组 H12：宿主不得绕过 HostStores 直接 new Local*Store。
    /// 两种形式都算违规：显式 <c>new LocalSaveStore(</c> 与目标类型 <c>LocalSaveStore store = new(</c>
    /// （后者 new 后不跟类型名，只匹配 <c>new\s+Local\w*Store</c> 会漏掉）。
    /// </summary>
    internal static readonly SourceScanRule HostStoreConstructionRule = new(
        "H12.host-stores-factory-only",
        "Godot host must construct Local*Store only through HostStores (deferred lambda + deferred logger)",
        @"\bnew\s+Local\w*Store\b|\bLocal\w*Store\s+\w+\s*=\s*new\s*\(",
        [HostStoresRelativeFile]);

    /// <summary>
    /// 字段或属性初始化器形式引用 Game.Logger / GameRoot.Logger：构造期即触发 Game.EnsureInitialized()。
    /// 行级正则：字段（<c>readonly X y = ...</c>）与属性初始化器（<c>X Y { get; } = ...</c>）都算。
    /// </summary>
    internal const string FieldInitializerLoggerPattern =
        @"^\s*(?:public|internal|private|protected)\s+(?:static\s+)?(?:readonly\s+)?[\w<>?,\s]+?\s+\w+\s*(?:\{[^}]*\})?\s*=\s*[^;]*\bGame(?:Root)?\.Logger\b";

    /// <summary>
    /// 规则组 H12b：任何宿主类型的字段初始化器都不得直接取 Game.Logger / GameRoot.Logger
    /// （必须是方法体内的延迟获取，或经 DeferredGameLogger）。
    /// </summary>
    internal static readonly SourceScanRule HostLoggerFieldInitializerRule = new(
        "H12b.host-no-logger-field-initializer",
        "Godot host must not read Game.Logger / GameRoot.Logger from a field initializer (deferred access only)",
        FieldInitializerLoggerPattern);

    internal static IReadOnlyList<SourceScanViolation> ScanHostStoreConstruction(string godotSourceRoot) =>
        SourceRuleScanner.Scan(godotSourceRoot, [HostStoreConstructionRule]);

    internal static IReadOnlyList<SourceScanViolation> ScanHostLoggerFieldInitializers(string godotSourceRoot) =>
        SourceRuleScanner.Scan(godotSourceRoot, [HostLoggerFieldInitializerRule]);

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotHost_BuildsLocalStoresOnlyThroughHostStores()
    {
        // 规则组 H12：Game.Logger getter 会触发 Game.EnsureInitialized()；节点在字段初始化器里直接取它，
        // 会让节点构造期依赖引导顺序（重构前存储内部是写日志时才取 Game.Logger）。
        // 宿主一律经 HostStores（延迟会话 lambda + DeferredGameLogger）装配本地存储，不得直接 new Local*Store。
        var violations = ScanHostStoreConstruction(ArchitectureGuardPaths.GodotSourceRoot);

        Assert.True(
            violations.Count == 0,
            "Godot host must build Local*Store only through HostStores:\n" +
            string.Join("\n", violations));

        var loggerInitializerViolations = ScanHostLoggerFieldInitializers(ArchitectureGuardPaths.GodotSourceRoot);
        Assert.True(
            loggerInitializerViolations.Count == 0,
            "Godot host must not read Game.Logger / GameRoot.Logger from a field initializer:\n" +
            string.Join("\n", loggerInitializerViolations));

        var persistenceRoot = Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "Persistence");
        foreach (var factoryFile in new[] { "HostStores.cs", "DeferredGameLogger.cs" })
        {
            var path = Path.Combine(persistenceRoot, factoryFile);
            Assert.True(File.Exists(path), $"{factoryFile} must exist as the host store composition layer.");
            var source = File.ReadAllText(path);
            var initializerMatches = System.Text.RegularExpressions.Regex.Matches(
                source,
                FieldInitializerLoggerPattern,
                System.Text.RegularExpressions.RegexOptions.Multiline);
            Assert.True(
                initializerMatches.Count == 0,
                $"{factoryFile} must not reference Game.Logger from a field initializer (it must stay deferred):\n" +
                string.Join("\n", initializerMatches.Select(match => match.Value)));
        }

        var deferredLoggerSource = File.ReadAllText(Path.Combine(persistenceRoot, "DeferredGameLogger.cs"));
        Assert.Contains("Game.Logger.Log(", deferredLoggerSource, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GameFlow_PersistsProfileBeforeReplacingRunState()
    {
        // 规则组 H5：GameOver 重开（GameFlow.StartNewGameAsync）会丢弃运行状态，
        // 必须先显式 Game.PersistProfile() 再 StartNewGame，避免崩溃丢失死亡数/成就。
        var gameFlowPath = Path.Combine(
            ArchitectureGuardPaths.GodotSourceRoot,
            "Bootstrap",
            "GameFlow.cs");
        var source = File.ReadAllText(gameFlowPath);
        var persistIndex = source.IndexOf("Game.PersistProfile()", StringComparison.Ordinal);
        var startIndex = source.IndexOf("Game.SessionFlowService.StartNewGame()", StringComparison.Ordinal);

        Assert.True(
            persistIndex >= 0 && startIndex >= 0 && persistIndex < startIndex,
            $"GameFlow.StartNewGameAsync must call Game.PersistProfile() before " +
            $"Game.SessionFlowService.StartNewGame() (persist={persistIndex}, start={startIndex}).");
    }

    /// <summary>
    /// 规则组 E：规则层禁直接平台时钟/随机（roadmap Step 3）。
    /// Core 只豁免能力端口的实现体（SystemClock、SystemRandomService、
    /// DeterministicRandomService）；Application 的豁免是已登记的未迁移存量，
    /// 只减不增（迁移清单见 docs/architecture/architecture-guards.md §5）。
    /// </summary>
    internal static readonly string[] DirectTimeOrRandomPattern =
    [
        @"DateTime\.UtcNow",
        @"DateTimeOffset\.UtcNow",
        // 本地时钟与 UTC 同样属于平台调用；宿主可通过注入 IClock 决定时区语义。
        @"DateTime\.Now",
        @"DateTimeOffset\.Now",
        @"Random\.Shared",
        @"new Random\(",
        // 加密随机数不等于可复现随机端口：核心不得用它合成种子或掷点。
        @"RandomNumberGenerator\.",
    ];

    [Fact]
    public void CoreLayer_HasNoDirectTimeOrRandomCallsOutsideEngineImplementations()
    {
        var foundationRules = DirectTimeOrRandomPattern.Select(pattern => new SourceScanRule(
            "E.core-no-direct-platform-call",
            "Foundation/Core rule layer must not read system time or global random directly",
            pattern,
            [
                // 平台能力端口的实现体本身（唯一允许直接访问平台的位置）。
                "Abstractions/IClock.cs",
                "Engine/SystemRandomService.cs",
                // 确定性随机引擎按种子构造 System.Random，是可复现性的来源。
                "Engine/DeterministicRandomService.cs",
            ])).ToList();

        var coreRules = DirectTimeOrRandomPattern.Select(pattern => new SourceScanRule(
            "E.core-no-direct-platform-call",
            "Core rule layer must not read system time or global random directly",
            pattern)).ToList();

        var violations = new List<SourceScanViolation>();
        violations.AddRange(SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Foundation"),
            foundationRules));
        violations.AddRange(SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Foundation.Hosting"),
            coreRules));
        violations.AddRange(SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Modules.Economy"),
            coreRules));
        violations.AddRange(SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Modules.Quests"),
            coreRules));
        violations.AddRange(SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Modules.Cards"),
            coreRules));
        violations.AddRange(SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Core"),
            coreRules));

        Assert.True(
            violations.Count == 0,
            "Foundation/Core rule layer must obtain time/random via injected ports:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void ApplicationLayer_DirectTimeOrRandomCallsStayWithinRegisteredBaseline()
    {
        // 未迁移批次（roadmap Step 3 的后续收敛项，逐批清零；不得新增条目）。
        // 2026-12-02：OnlineModels 的协议 DTO 默认时间戳已改为纯数据（时间由服务经注入 IClock 显式赋值），
        // 该文件级豁免随之移除；当前迁移清单为空。时间守卫的更强版本见 TimeSourceBoundaryGuardTests（J 组）。
        // 路径相对 src/Game.Application。
        var registeredBaseline = new List<(string File, string Reason)>
        {
        };
        var excluded = registeredBaseline.Select(entry => entry.File).ToArray();

        var rules = DirectTimeOrRandomPattern.Select(pattern => new SourceScanRule(
            "E.app-no-direct-platform-call",
            "Application rule paths must obtain time/random via injected ports",
            pattern,
            excluded)).ToList();

        var violations = SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Application"),
            rules);

        Assert.True(
            violations.Count == 0,
            "Application must not gain new direct platform calls. Registered baseline " +
            "(file-level, shrink-only): " + string.Join("; ", excluded) + "\nViolations:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void Headless_DoesNotTouchRealUserDirectories()
    {
        // roadmap Step 3 验收：Headless 不读真实用户目录。
        // 读取内容 data/ 与写 smoke 输出是宿主职责，不在本规则范围。
        var rules = new List<SourceScanRule>
        {
            new("D.headless-no-user-dir", "Headless must not read real user directories",
                @"\bGetFolderPath\s*\(|\bSpecialFolder\b|app_userdata|user://|%APPDATA%|APPDATA\\"),
        };

        var violations = SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Headless"),
            rules);

        Assert.True(
            violations.Count == 0,
            "Headless must stay away from real user data directories:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GodotUi_ExitsOnlyThroughPersistenceCoordinator()
    {
        // 规则组 H6：UI 层所有用户可达退出必须经 GameFlow.ExitApplication（唯一退出
        // 持久化协调入口：先落盘 profile，失败可见并取消退出）。UIRoot.cs 是唯一豁免：
        // 其 WMCloseRequest 在会话未初始化时直接放行退出（无档案可存）。
        var violations = SourceRuleScanner.Scan(
            Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "UI"),
            [new SourceScanRule(
                "H6.ui-exit-coordinator",
                "UI must exit through GameFlow.ExitApplication, not GetTree().Quit directly",
                @"GetTree\s*\(\s*\)\s*\.Quit\s*\(",
                ["UIRoot.cs"])]);

        Assert.True(
            violations.Count == 0,
            "UI exits must route through GameFlow.ExitApplication so the global profile is persisted first:\n" +
            string.Join("\n", violations));

        var gameoverPath = Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "UI", "GameOverScreen.cs");
        var gameoverSource = File.ReadAllText(gameoverPath);
        Assert.Contains(
            "GameFlow.ExitApplication(",
            gameoverSource,
            StringComparison.Ordinal);

        var battleScreenPath = Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "UI", "Battle", "BattleScreen.cs");
        var battleScreenSource = File.ReadAllText(battleScreenPath);
        Assert.Contains(
            "GameFlow.ExitApplication(",
            battleScreenSource,
            StringComparison.Ordinal);

        var uiRootPath = Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "UI", "UIRoot.cs");
        var uiRootSource = File.ReadAllText(uiRootPath);
        // 窗口关闭必须显式裁决（保存失败可取消退出），且经同一协调入口。
        Assert.Contains("AutoAcceptQuit = false", uiRootSource, StringComparison.Ordinal);
        Assert.Contains("GameFlow.ExitApplication(", uiRootSource, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void GameFlow_PersistsProfileBeforeNextRound()
    {
        // 规则组 H7：新周目（GameFlow.StartNextRoundAsync）与重开新局对称，会丢弃运行状态，
        // 必须先显式 Game.PersistProfile() 再 SessionFlowService.StartNextRound()。
        // PersistProfile 的检索必须限定在 StartNextRoundAsync 方法体内：全文检索会先命中
        // StartNewGameAsync 中的同名调用，方法内 PersistProfile 被删除时守卫会假通过。
        var gameFlowPath = Path.Combine(
            ArchitectureGuardPaths.GodotSourceRoot,
            "Bootstrap",
            "GameFlow.cs");
        var source = File.ReadAllText(gameFlowPath);
        var methodStart = source.IndexOf(
            "public static async Task StartNextRoundAsync",
            StringComparison.Ordinal);
        var startIndex = source.IndexOf(
            "Game.SessionFlowService.StartNextRound()",
            StringComparison.Ordinal);

        Assert.True(
            methodStart >= 0 && startIndex > methodStart,
            $"GameFlow.StartNextRoundAsync must declare and call " +
            $"Game.SessionFlowService.StartNextRound() (method={methodStart}, start={startIndex}).");

        var persistIndex = source.IndexOf(
            "Game.PersistProfile()",
            methodStart,
            startIndex - methodStart,
            StringComparison.Ordinal);

        Assert.True(
            persistIndex >= 0,
            $"GameFlow.StartNextRoundAsync must call Game.PersistProfile() before " +
            $"Game.SessionFlowService.StartNextRound() (method={methodStart}, persist={persistIndex}, start={startIndex}).");
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void PreviewGameBootstrap_GuardsDevActionUserRootBeforeFirstStoreWrite()
    {
        // 规则组 H8：--dev-action 命令行运行必须在任何 Local*Store IO（首个写入是
        // online-identity）之前完成隔离用户根校验（IML_DEV_USER_ROOT），
        // 防止直接运行 dev-action 在 marker 校验前把真实 identity 写进真实用户目录。
        var bootstrapPath = Path.Combine(
            ArchitectureGuardPaths.GodotSourceRoot,
            "Bootstrap",
            "PreviewGameBootstrap.cs");
        var source = File.ReadAllText(bootstrapPath);

        Assert.Contains("IML_DEV_USER_ROOT", source, StringComparison.Ordinal);

        var guardIndex = source.IndexOf("EnsureIsolatedUserRootForDevAction()", StringComparison.Ordinal);
        var identityIndex = source.IndexOf("EnsureOnlineIdentity(logger)", StringComparison.Ordinal);
        Assert.True(
            guardIndex >= 0 && identityIndex >= 0 && guardIndex < identityIndex,
            $"PreviewGameBootstrap.Initialize must validate the isolated dev user root before " +
            $"EnsureOnlineIdentity (guard={guardIndex}, identity={identityIndex}).");
    }

    [Fact]
    public void LocalStores_WriteThroughAtomicFileWriter()
    {
        // 规则组 H9：本地 JSON 持久化（五个 Local*Store，现位于引擎无关的 Game.Infrastructure/Persistence）
        // 必须经 AtomicFileWriter 原子写入（同目录临时文件 + flush 到盘 + File.Replace/Move 换名），
        // 禁止直接 File.WriteAllText/AppendAllText/WriteAllBytes 覆写——进程中途崩溃不得留下截断的
        // 目标文件（存档/档案/在线身份与设置）。
        var persistenceRoot = Path.Combine(ArchitectureGuardPaths.InfrastructureSourceRoot, "Persistence");
        var hostingPersistenceRoot = Path.Combine(ArchitectureGuardPaths.SrcRoot, "Game.Foundation.Hosting", "Persistence");
        var atomicRule = new SourceScanRule(
            "H9.persistence-atomic-writer",
            "Local*Store and Foundation.Hosting must write through AtomicFileWriter, not direct File writes",
            @"\bFile\s*\.\s*(WriteAllText|AppendAllText|WriteAllBytes)\s*\(");
        var violations = new List<SourceScanViolation>();
        violations.AddRange(SourceRuleScanner.Scan(persistenceRoot, [atomicRule]));
        violations.AddRange(SourceRuleScanner.Scan(hostingPersistenceRoot, [atomicRule]));

        Assert.True(
            violations.Count == 0,
            "Persistence stores must write through AtomicFileWriter (temp file + flush + atomic replace):\n" +
            string.Join("\n", violations));

        var fsStorageSource = File.ReadAllText(Path.Combine(hostingPersistenceRoot, "FileSystemPersistenceStorage.cs"));
        Assert.True(
            fsStorageSource.Contains("AtomicFileWriter.", StringComparison.Ordinal),
            "FileSystemPersistenceStorage.cs must route its persistence writes through AtomicFileWriter.");

        foreach (var storeFile in new[]
                 {
                     "LocalSaveStore.cs",
                     "LocalProfileStore.cs",
                     "LocalOnlineIdentityStore.cs",
                     "LocalOnlineSettingsStore.cs",
                     "LocalUserSettingsStore.cs",
                 })
        {
            var source = File.ReadAllText(Path.Combine(persistenceRoot, storeFile));
            Assert.True(
                source.Contains("IPersistenceStorage", StringComparison.Ordinal) &&
                source.Contains("FileSystemPersistenceStorage(", StringComparison.Ordinal),
                $"{storeFile} must route its persistence writes through IPersistenceStorage (and default filesystem adapter through AtomicFileWriter).");
        }
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void RuntimeDiagnosticsSnapshot_ExposesNoIdentitySecretsAndStaysBehindConsoleGate()
    {
        // 规则组 H10：运行时诊断聚合器只输出计数与内容 id，禁止引用访客身份、签名密钥或 token；
        // 面板入口沿用既有 ConsoleEnabled 门禁（release consoleEnabled=false 时整行不可见且按钮禁用）。
        var diagnosticsRoot = Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "Diagnostics");
        var snapshotPath = Path.Combine(diagnosticsRoot, "RuntimeDiagnosticsSnapshot.cs");
        Assert.True(
            File.Exists(snapshotPath),
            "RuntimeDiagnosticsSnapshot.cs must exist as the shared read-only diagnostics aggregator.");

        var violations = SourceRuleScanner.Scan(
            diagnosticsRoot,
            [new SourceScanRule(
                "H10.diagnostics-no-identity-or-secrets",
                "Diagnostics must not reference guest identity, signing secrets or tokens",
                @"\bGuestId\b|\bBattleReportSigningSecret\b|\bSigningSecret\b|\bToken\b|\bPassword\b|guest_")]);

        Assert.True(
            violations.Count == 0,
            "Runtime diagnostics must expose counts and content ids only:\n" + string.Join("\n", violations));

        var systemPanelPath = Path.Combine(ArchitectureGuardPaths.GodotSourceRoot, "UI", "System", "SystemPanel.cs");
        var systemPanelSource = File.ReadAllText(systemPanelPath);
        Assert.Contains("FrameworkDiagnosticsButton", systemPanelSource, StringComparison.Ordinal);
        Assert.Contains(
            "_frameworkDiagnosticsButton.Disabled = !Game.Config.ConsoleEnabled;",
            systemPanelSource,
            StringComparison.Ordinal);

        var scenePath = Path.Combine(
            ArchitectureGuardPaths.RepoRoot,
            "scenes",
            "ui",
            "system_panel",
            "system_panel.tscn");
        var sceneSource = File.ReadAllText(scenePath);
        Assert.Contains("FrameworkDiagnosticsButton", sceneSource, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void EditorToolsEntry_ExecutesOnlyRegisteredValidators()
    {
        // 规则组 H11：编辑器工具入口只执行三条固定命令——Headless 内容诊断（与 CLI
        // tools/Export-ContentDiagnostics.ps1 同一校验实现）、scripts/validate-zhaoye-art.ps1
        // 美术清单校验与 scripts/validate-godot-script-uids.ps1 UID 配对校验（只读）。
        // 退出码决定状态文本，不自行判定成功；新增 OS.execute 执行点必须
        // 显式更新本守卫（只收紧），禁止从资源或用户输入拼出任意脚本执行。
        var pluginPath = Path.Combine(
            ArchitectureGuardPaths.RepoRoot,
            "addons",
            "jyxr_tools",
            "jyxr_tools_plugin.gd");
        Assert.True(
            File.Exists(pluginPath),
            "addons/jyxr_tools/jyxr_tools_plugin.gd must exist as the editor tool entry.");
        var source = File.ReadAllText(pluginPath);

        Assert.Contains("内容检查", source, StringComparison.Ordinal);
        Assert.Contains("美术清单校验", source, StringComparison.Ordinal);
        Assert.Contains("UID配对校验", source, StringComparison.Ordinal);
        Assert.Contains("_run_content_check", source, StringComparison.Ordinal);
        Assert.Contains("_run_art_validation", source, StringComparison.Ordinal);
        Assert.Contains("_run_uid_validation", source, StringComparison.Ordinal);

        // 三条固定命令与 CLI 完全同参：Headless --data/--json/--export、美术校验与 UID 配对校验脚本。
        Assert.Contains("\"res://src/Game.Headless/Game.Headless.csproj\"", source, StringComparison.Ordinal);
        Assert.Contains("\"res://data\"", source, StringComparison.Ordinal);
        Assert.Contains("\"--json\"", source, StringComparison.Ordinal);
        Assert.Contains("\"--export\"", source, StringComparison.Ordinal);
        Assert.Contains("\"res://.tools/content-diagnostics.json\"", source, StringComparison.Ordinal);
        Assert.Contains("\"res://scripts/validate-zhaoye-art.ps1\"", source, StringComparison.Ordinal);
        Assert.Contains("\"res://scripts/validate-godot-script-uids.ps1\"", source, StringComparison.Ordinal);

        // Game.Headless 自 2026-12 起为 net8.0;net10.0 多目标，dotnet run 必须显式指定框架；
        // 这里固定 net10.0，与 Godot 宿主（engine-free-rpg.csproj）同一运行时。
        Assert.Contains("\"--framework\"", source, StringComparison.Ordinal);
        Assert.Contains("\"net10.0\"", source, StringComparison.Ordinal);

        // 执行点白名单：整个插件只允许这三处 OS.execute。
        var executeCount = CountOccurrences(source, "OS.execute(");
        Assert.True(
            executeCount == 3,
            $"Editor tools entry must execute only the three registered validators " +
            $"(Headless content export, validate-zhaoye-art.ps1, validate-godot-script-uids.ps1), " +
            $"but found {executeCount} OS.execute call sites.");

        // 退出码语义：状态文本由 exit= 驱动，失败必须可见而非吞掉。
        Assert.Contains("exit=", source, StringComparison.Ordinal);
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
