# 架构守卫（Step 2）

> 状态：现行规范
> 建立背景：`docs/game-framework-architecture-roadmap.md` §15 Step 2「架构守卫」。
> 守卫实现：`test/Game.Tests/Architecture/`（xunit，无新增测试框架依赖）。
> 建立日期：2026-11-06。事实基线见 [current-baseline.md](current-baseline.md)。

## 1. 定位

本文件是架构守卫规则的 canonical 入口。守卫把 [../architecture-boundaries-and-migration.md](../architecture-boundaries-and-migration.md) §2 的分层禁止事项与 Step 2 的三类目标写成**失败测试**：

1. **禁止依赖**（规则组 A/B）：Godot、HTTP、跨层反向引用不得进入规则/应用/内容层。
2. **宿主越权写状态**（规则组 B4-B6）：`Game.Godot` 不得绕过 Application service 直接修改 `GameState`。
3. **测试数据隔离**（规则组 C）：测试不读取真实本机存档/用户目录，不加载 Godot 宿主。

验收口径（roadmap §15 Step 2）：**构造一个违规引用或违规调用时测试失败；现有代码通过基线。** 负例由 `ArchitectureGuardNegativeTests` 固化，包括真实构建产物（宿主程序集对 GodotSharp 的引用）与临时构造的违规源码样本。

## 2. 规则清单

### 规则组 A：程序集依赖守卫

检查对象是各程序集编译期固化的 `AssemblyReferences` 表（`System.Reflection.Metadata` 读取，注释与字符串不参与判定）。实现：`AssemblyReferenceInspector` + `ArchitectureDependencyGuardTests`。

| ID | 规则 | 依据 | 建立时基线 |
|---|---|---|---|
| A1 | `Game.Core` / `Game.Content` / `Game.Application` / `Game.Infrastructure` / `Game.Headless` / `StoryDsl.Runtime` 禁止引用 `GodotSharp` | boundaries §2 | 全部 0 命中 |
| A2 | `Game.Core` 禁止引用任何其他 `Game.*` 程序集（只允许 `StoryDsl.Runtime` + BCL） | boundaries §2（领域内核） | 0 命中 |
| A3 | `Game.Application` 禁止引用 `Game.Content` / `Game.Infrastructure` / `Game.Headless` | boundaries §2 | 0 命中 |
| A4 | `Game.Content` 禁止引用 `Game.Application` / `Game.Infrastructure` / `Game.Headless` | boundaries §2 | 0 命中 |
| A5 | `Game.Core` / `Game.Content` / `Game.Application` / `StoryDsl.Runtime` 禁止引用 `System.Net.*`（HTTP 只属于 `Game.Infrastructure`） | boundaries §2 | 0 命中 |
| A6 | `Game.Tests.dll` 禁止引用 `GodotSharp`（测试不加载宿主） | roadmap §4.1 | 0 命中 |

### 规则组 B：源码边界守卫

程序集引用检查覆盖不到宿主内部的边界，用源码扫描（`SourceRuleScanner`、`HostStateMutationScanner`，生产检查与负例共用同一实现）。扫描排除 `obj/`、`bin/`。

| ID | 规则 | 依据 | 建立时基线 |
|---|---|---|---|
| B1 | `using Godot` 只允许出现在 `src/Game.Godot/`（A1 的源码级双保险） | boundaries §2 | 0 命中 |
| B2 | `res://`、`user://` 协议只允许出现在 `src/Game.Godot/` | boundaries §2（读 `res://`/`user://` 是宿主职责） | 非 Godot 层 0 命中 |
| B3 | `src/Game.Content/` 不得出现 `GameState` 类型引用（Content 只装配只读内容，不修改运行时状态） | boundaries §2 | 0 命中 |
| B4 | `src/Game.Godot/` 禁止调用 `GameState` 聚合根整块替换方法（`Game[.Session]/_session/Session` 前缀的 `State.SetXxx(...)`） | boundaries §2（宿主禁止直接修改 `GameState` 子对象绕过 Application service） | 建立**前** 1 处违规（已修复，见 §6） |
| B5 | `src/Game.Godot/` 禁止调用子状态禁区 mutation 方法（名单见 §3），覆盖直接链与同文件单级局部变量中转 | 同上 | 建立**前** 2 处违规（已修复，见 §6） |
| B6 | `src/Game.Godot/` 禁止对 `State.*` 链赋值 | 同上 | 0 命中 |

### 规则组 C：测试数据隔离守卫

依据 roadmap §4.1（吸收自参考项目 SwordmanHD 的纪律）：测试使用隔离数据目录，不读取真实本机存档。实现：`ArchitectureTestIsolationGuardTests`。

| ID | 规则 | 建立时基线 |
|---|---|---|
| C1 | `test/**/*.cs` 禁止 `user://`、`GetFolderPath(`、`SpecialFolder`、`app_userdata` | 0 命中 |
| C2 | `test/**/*.cs` 禁止机器特定绝对路径字面量（`"X:\...`） | 0 命中 |
| C3 | `Game.Tests.dll` 禁止引用 `GodotSharp`（并入 A6） | 0 命中 |

例外：`test/Game.Tests/Architecture/` 是守卫自身的**规则定义场所**——规则正则文本与负例样本必然包含被禁模式，按精确目录排除出 C1/C2 扫描范围。该排除不得用于其他目录；其余测试源码全部受检。

### 规则组 D：宿主用户目录隔离（roadmap Step 3）

| ID | 规则 | 建立时基线 |
|---|---|---|
| D1 | `src/Game.Headless/` 禁止 `GetFolderPath(`、`SpecialFolder`、`app_userdata`、`user://`、`%APPDATA%`（Headless 读取内容 `data/` 与写 smoke 输出是宿主职责，不在本规则范围） | 0 命中 |

### 规则组 E：规则层禁直接平台时钟/随机（roadmap Step 3）

能力端口：`Game.Foundation.Abstractions.IClock`/`SystemClock`（时钟）、`IRandomService`/`SystemRandomService`/`DeterministicRandomService`（随机，已有）。装配入口 `GameSession` 以可选构造参数接收并传给子服务（internal 读取属性，不扩公开服务面）。

| ID | 规则 | 豁免（显式清单，只减不增） |
|---|---|---|
| E1 | `Game.Core` 源码禁止 `DateTime.UtcNow`/`DateTimeOffset.UtcNow`/`DateTime.Now`/`DateTimeOffset.Now`/`Random.Shared`/`new Random(`/`RandomNumberGenerator.` | 仅 3 个实现体：`Abstractions/IClock.cs`、`Engine/SystemRandomService.cs`、`Engine/DeterministicRandomService.cs` |
| E2 | `Game.Application` 源码同规则，未迁移批次按文件级清单登记 | 见下方迁移清单 |

E2 已迁移（2026-11-06，Step 3）：Activity/Dungeon/Economy/Quest 状态方法时间参数化、EventState 种子注入（`EnsureRandomSeed`/`SetRandomSeed`，0 表示未播种）、Probability 便捷重载删除、AlchemyService/WorldBossService/MapService/WorldTriggerService/OrdinaryBattleVictorySettlementCalculator、`GameSession` 构造播种与 `SaveGameService.LoadSave` 兜底传参。2026-11-06 追加：`OnlineBattleReportQueueService` 时钟改为**强制注入**（唯一生产构造点 `OnlineModuleAssembler` 传入会话 `Clock` 端口，测试全部显式传固定钟），`DateTimeOffset.UtcNow` 回退删除，豁免条目移除（独立审查确认所有构造路径均可注入）。

2026-12-02 清零（本批变更）：`Online/OnlineModels.cs` 的 7 处协议 DTO 默认时间戳改为**纯数据**（默认零值），时间由 `HttpOnlineService`/`OnlineCloudSaveService` 等用注入 `IClock` 显式赋值（`...Empty(...)` 工厂新增 `serverTime` 参数，新增 `OnlineMailbox.EmptyAt`）。E2 文件级迁移清单现已**为空**；同一变更把时间规则扩展为 J 组（覆盖 `Game.Infrastructure`、补 `DateTime.Today`），见下。

2026-11-29 收口：`ConsoleDiagnosticLogger` 属宿主设施，已从 `Game.Application` 移至 `Game.Headless`（核心程序集不得写控制台或读本地时钟）；`BattleService` 未显式传 `randomSeed` 时的种子改为注入 `IRandomService`（唯一生产构造点 `BattleModuleAssembler` 传 `SystemRandomService.Instance`），删除 `RandomNumberGenerator.GetInt32`。规则组 E 模式同步补入 `DateTime.Now`/`DateTimeOffset.Now`/`RandomNumberGenerator.`，并在 `ArchitectureGuardNegativeTests` 增加对应负例。同批清零 8 个存量文件：`AdventurePredicates`、`ExplorationService`、`SpecialBattleService`、`Services/CultivationService` 改走会话 `IRandomService`；`OnlinePlatformService` 增加 `IClock` 构造注入（装配点传会话时钟）、`OnlineQuestService`/`OnlineRewardService`/`OnlineCloudSaveService` 改走会话 `IClock`。当时仅余 `OnlineModels`（协议 DTO 默认时间戳），已于 2026-12-02 清零。


### 规则组 F：会话公开面基线守卫（roadmap Step 4）

| ID | 规则 | 依据 | 建立时基线 |
|---|---|---|---|
| F1 | `GameSession` **不得新增公开成员**（public 属性/方法，声明于 `GameSession` 本体）；基线显式列出当前全部公开成员，**只减不增** | roadmap §15 Step 4 验收「Session 公开面不再增长」；TODO.md 现状清单「`GameSession` 公开面不得增长」 | 90 个公开属性 + 3 个公开方法（2026-11-06 反射实测；实现 `GameSessionPublicSurfaceGuardTests`） |

为什么允许冻结全部现有公开成员（审查要求显式解释）：

- 本规则**不是新政策**，是把 roadmap Step 4 验收与 TODO.md 已声明的「公开面不得增长」变成失败测试。存量 90 个公开属性是历史遗留的会话门面（Godot 宿主装配/UI 消费），其收敛方向是 internal 模块 context 与能力端口（`Clock`/`RandomService`/`ProgressionContext` 即该模式的落地形态）。
- 新能力**有既定出路**：新增服务以模块 context/端口构造（TODO.md Step 4 条目明文要求），宿主可见面经模块 context 暴露；不需要改动公开面即可扩展玩法（CardDuel 之后的接入必须走此路径）。
- 基线是**审查点而不是禁区**：确需新增公开成员时，在同一变更中更新 `GameSessionPublicSurfaceGuardTests` 的基线并写明理由（谁消费、为何不能走模块 context/端口），纪律与 E2 文件级豁免清单、§3 禁区名单相同。守卫无法自动判断"必要 API"，因此以显式基线变更作为人工决策点，而不是静默放行。

### 规则组 G：战斗结算所有权守卫

| ID | 规则 | 依据 | 建立时基线 |
|---|---|---|---|
| G1 | `src/Game.Godot/` 禁止直接调用 `BattleService.CompleteBattle(...)`；结算只能经 `BattleGameplayActivity.Complete()` | 生产战斗唯一结算入口；直接调用会绕过 RunId 结算日志与活动生命周期 | 0 命中（`ArchitectureSourceBoundaryGuardTests.GodotLayer_DoesNotSettleBattlesOutsideGameplayActivity`） |
| G2 | `src/Game.Godot/UI/Battle/` 禁止 `new BattleEngine(...)`，除 `Flow/BattleEngineFactory.cs` | 引擎构造必须有唯一装配点，避免绕过活动持有的状态/引擎 | 0 命中（`GodotBattleFlow_ConstructsBattleEnginesOnlyInTheFactory`） |
| G3 | `src/Game.Godot/UI/Battle/` 禁止直接调用 `BattleItemUseService.Use(...)` 或 `BattleAiTurnService.PlanTurn/ExecutePlannedMove/ExecutePlannedMainAction(...)` | 物品与 AI 行动必须经 `BattleGameplayActivity.Dispatch`，否则 stale 输入可绕过活动 phase/token 继续修改 Engine/State | 0 命中（`GodotBattleFlow_DoesNotBypassActivityForItemOrAiCommands`） |

`DevTestScene` 的 `BATTLE_SETTLEMENT_SMOKE_OK` 同样经生产工厂 + `BattleGameplayActivity` 重放，不直接调用 `BattleService.CompleteBattle`。

### 规则组 H：事件订阅隔离守卫

| ID | 规则 | 依据 | 建立时基线 |
|---|---|---|---|
| H1 | `src/Game.Godot/UI/` 生产订阅禁止裸用 `.Subscribe` / `.SubscribeAll(`，必须使用 `SubscribeIsolated` / `SubscribeAllIsolated` | UI 回调异常不得中断同一事件的关键业务订阅者和后续通知 | 0 命中（`GodotUiSubscriptions_UseIsolatedVariants`） |
| H2 | `QuestService` 的 `ItemAcquiredEvent` 业务订阅保持普通 `Subscribe`；`Game.Application` 禁止 `PublishIsolated(new ItemAcquiredEvent(...))` | `ItemAcquiredEvent` 是混合事件，任务进度失败必须 fail-fast，不得被静默吞掉 | 0 命中（`QuestService_KeepsItemAcquiredBusinessSubscriptionFailFast`） |
| H3 | `Game.Application` 禁止调用 `PublishIsolated(...)` | 事件隔离只在订阅端用 `SubscribeIsolated` / `SubscribeAllIsolated` 声明，禁止把整类事件强制降级为隔离发布 | 0 命中（`Application_DoesNotUseForceIsolatedPublishing`） |
| H4 | `src/Game.Godot/UI/` 禁止 `EnsurePeriodReset` / `EnterInitialRoom` / `LocalProfileStore` / `SaveCurrentProfile` | 活动周期重置、初始 MUD 房间、全局 profile 写盘属于显式会话流程，UI Refresh/事件回调只能读状态 | 0 命中（`GodotUi_DoesNotOwnRuntimeInitializationOrProfilePersistence`） |
| H5 | `GameFlow.StartNewGameAsync` 必须在 `Game.SessionFlowService.StartNewGame()` 之前调用 `Game.PersistProfile()` | 重开新局丢弃运行状态；死亡数/成就/称号等全局 profile 必须先显式落盘，避免随后崩溃丢失 | 通过（`GameFlow_PersistsProfileBeforeReplacingRunState`） |
| H6 | `src/Game.Godot/UI/` 禁止直接 `GetTree().Quit(...)`（唯一豁免 `UIRoot.cs` 会话未初始化分支）；Game Over 退出、战斗验收截图退出、窗口关闭必须经 `GameFlow.ExitApplication` / `TryPersistProfileForExit` 先落盘全局 profile | 唯一退出持久化协调入口：保存失败必须可见并取消退出，禁止假成功退出（Game Over 退出按钮曾直接 Quit 丢失死亡数/成就） | 0 命中（`GodotUi_ExitsOnlyThroughPersistenceCoordinator`） |
| H7 | `GameFlow.StartNextRoundAsync` 必须在 `Game.SessionFlowService.StartNextRound()` 之前调用 `Game.PersistProfile()`；`PersistProfile` 检索限定在该方法体内（全文检索会先命中 `StartNewGameAsync` 的同名调用，方法内删除后守卫假通过，已按回归先行验证负例） | 新周目与重开新局对称地丢弃运行状态，可能携带本局新累积的死亡数/成就，须先显式落盘 | 通过（`GameFlow_PersistsProfileBeforeNextRound`） |
| H8 | `PreviewGameBootstrap.Initialize` 必须在任何 Local*Store IO（首个写入 `online-identity.json`）之前执行 `EnsureIsolatedUserRootForDevAction()`：`--dev-action=` 运行要求 `IML_DEV_USER_ROOT` 指向隔离临时根且 `user://` 落在其内 | 直接 `--dev-action` 运行曾会在 marker 校验前把真实 identity 写进真实用户目录；启动前校验保证零真实用户目录写入 | 通过（`PreviewGameBootstrap_GuardsDevActionUserRootBeforeFirstStoreWrite`） |
| H9 | `src/Game.Infrastructure/Persistence/` 禁止直接 `File.WriteAllText` / `File.AppendAllText` / `File.WriteAllBytes`；五个 Local*Store 必须含 `AtomicFileWriter.` 调用（同目录临时文件 + `Flush(flushToDisk)` + `File.Replace`/`File.Move` 原子换名） | 本地 JSON 持久化（存档槽/自动存档/profile/在线身份/在线与用户设置）曾直接 `File.WriteAllText` 覆写，进程中途崩溃留下截断目标文件；读侧失败分类无法弥补写侧损坏 | 0 命中（`LocalStores_WriteThroughAtomicFileWriter`，2026-11-10 建立于 `src/Game.Godot/Persistence/`；2026-12-01 随存储下沉迁至基础设施层并更名；2026-12-01 反向测试：临时改回 `File.WriteAllText` → 守卫报红，恢复后哈希一致） |
| H10 | `src/Game.Godot/Diagnostics/` 禁止出现访客身份标识、战报签名密钥或 token/密钥字段名（诊断只输出计数与内容 id）；`SystemPanel` 必须含 `FrameworkDiagnosticsButton`，且 `ApplyConsoleConfig` 中 `_frameworkDiagnosticsButton.Disabled = !Game.Config.ConsoleEnabled`；`system_panel.tscn` 必须含同名按钮节点 | 运行时诊断面板直读身份/密钥字段会把敏感数据暴露到 UI 文本；按钮还必须沿既有 `ConsoleEnabled` 门禁（release `consoleEnabled=false` 时整行不可见且按钮禁用） | 0 命中（`RuntimeDiagnosticsSnapshot_ExposesNoIdentitySecretsAndStaysBehindConsoleGate`，2026-11-10 建立；负例已按回归先行验证：临时植入 `GuestId` 引用 → 守卫失败，恢复后通过） |
| H11 | `addons/jyxr_tools/jyxr_tools_plugin.gd` 编辑器工具入口只允许三条固定 `OS.execute`（Headless `--data/--json/--export` 内容诊断、`scripts/validate-zhaoye-art.ps1` 美术校验与 `scripts/validate-godot-script-uids.ps1` UID 配对校验（只读），与 CLI 同参同实现）；必须含「内容检查」「美术清单校验」「UID配对校验」按钮与 `_run_content_check`/`_run_art_validation`/`_run_uid_validation` handler，状态文本由 `exit=` 驱动；新增执行点必须显式更新本守卫（只收紧），禁止从资源或用户输入拼出任意脚本执行 | 编辑器入口是唯一 GUI 触发外部进程的位置，白名单化防止任意资源脚本执行；退出码由校验器决定成败，按钮不自行判定成功 | 3 处 OS.execute（`EditorToolsEntry_ExecutesOnlyRegisteredValidators`，2026-11-10 建立为 2 处；2026-11-12 收紧为 3 处，新增 UID 配对校验执行点，白名单计数 2→3 为显式登记而非放宽） |
| H12 | `src/Game.Godot` 内除 `Persistence/HostStores.cs` 外禁止出现 `new Local*Store`、目标类型 `new(` 与 `Local*Store x = new(`；`Persistence/HostStores.cs` 与 `Persistence/DeferredGameLogger.cs` 的字段/属性初始化器不得直接取 `Game.Logger` / `GameRoot.Logger` | 存储下沉（I6）后，节点若在字段初始化器里直接构造存储并取 `Game.Logger`，会在构造期触发 `Game.EnsureInitialized()` 抛异常，使节点构造依赖引导顺序；统一经宿主工厂 `HostStores` 注入延迟日志器，保持重构前「写日志时才解析 Game.Logger」的时序 | 0 命中（`GodotHost_BuildsLocalStoresOnlyThroughHostStores`，2026-12-01 建立；负例：显式 new、目标类型 new、字段初始化器直取 Game.Logger 均报红；规划者复核：宿主侧植入 `new LocalSaveStore(` → 报红，恢复后哈希一致） |

### 规则组 I：引擎独立性守卫

通用核心必须能在**没有游戏引擎**的机器上构建与测试。判定只读项目文件与核心解决方案文本，不读取任何引擎构建产物。

| ID | 规则 | 依据 | 建立时基线 |
|---|---|---|---|
| I1 | `src/Game.Foundation`、`src/Game.Foundation.Hosting`、`src/Game.Modules.Economy`、`src/Game.Modules.Quests`、`src/Game.Modules.Cards`、`src/StoryDsl.Runtime`、`src/Game.Core`、`src/Game.Content`、`src/Game.Application`、`src/Game.Infrastructure`、`src/Game.Headless` 的 `.csproj` 禁止出现 `Godot.NET.Sdk`、`GodotSharp`、`Game.Godot`、`engine-free-rpg.csproj` | 核心层的可移植性不能靠"本机刚好装了引擎"；任何一条引擎 SDK/程序集/宿主工程引用都会把引擎变成构建依赖 | 0 命中（`CoreProjects_DoNotDeclareEngineSdkOrReferenceEngineHost`） |
| I2 | `engine-free-core.sln` 必须存在，且只能包含上述十一个核心/模块项目外加三个测试项目；禁止出现 `engine-free-rpg.csproj`、`Game.Godot`、`Godot` 字样 | 需要一条与宿主解决方案分离的、可在无引擎环境复现的构建/测试入口 | 0 命中，14 个项目（`EngineFreeCoreSolution_ExistsAndExcludesEngineHost`） |
| I3 | 上述十一个核心/模块 `.csproj` 必须恰好声明 `<TargetFrameworks>net8.0;net10.0</TargetFrameworks>`；单目标、缺项、多项均违规 | 核心要适配任何以 net8 / net10 为目标的 C# 引擎宿主，就不能只绑定 `net10.0`；退回单目标会让部分宿主直接无法引用 | 11/11 合规（`PortabilityGuardTests.CoreProjects_MultiTargetNet8AndNet10`） |
| I4 | 上述十一个核心/模块 `.csproj` 与根 `Directory.Build.props` 禁止声明白名单之外的 `PackageReference`（白名单仅 `System.Text.Json`，且只用于 `Game.Core` 的 `net8.0` 目标补齐基础库；`Game.Foundation`、`Game.Foundation.Hosting` 与三个 `Game.Modules.*` 双目标零 NuGet） | 第三方包与引擎自带程序集的版本冲突是跨引擎宿主最常见的断裂点，核心保持零第三方依赖 | 0 命中（`PortabilityGuardTests.CoreProjects_DeclareOnlyAllowlistedPackages`，2026-12-01 建立） |
| I5 | `scripts/run-framework-validation.ps1`、`tools/Apply-ContentPromotion.ps1`、`tools/Export-ContentDiagnostics.ps1` 中每处 `dotnet run` 必须带 `--framework net10.0`；`addons/jyxr_tools/jyxr_tools_plugin.gd` 的内容检查命令必须带 `--framework` 与 `net10.0`（并入 H11） | `Game.Headless` 自 2026-12-01 起为多目标项目，不带 `--framework` 的 `dotnet run` 会被 SDK 直接拒绝，入口静默失效 | 3 个脚本 3 处 + 插件 1 处全部带框架（`PortabilityGuardTests.HeadlessInvocationScripts_SpecifyTargetFramework`，2026-12-01 建立） |
| I6 | 五个 `Local*Store` 与 `UserSettingsRecord` / `OnlineSettingsRecord` 的声明必须位于 `src/Game.Infrastructure/Persistence/`；`src/Game.Godot` 不得声明 `class Local*Store`；核心六项目源码不得出现 `"user://` 与 `"res://` 字面量 | 存储是基座能力而非宿主能力：换引擎时只需实现一个 `IUserDirectory` 适配器，不必重写存档/profile/设置/在线身份；引擎路径协议字面量只允许存在于宿主适配器 `GodotUserDirectory` | 全部通过（`LocalStoresAndRecords_AreDeclaredOnlyInInfrastructurePersistence`、`CoreProjects_HaveNoEnginePathProtocolLiterals`，2026-12-01 建立；负例：Godot 侧伪造 `class LocalSaveStore`、核心植入 `"user://` 均报红） |
| I7 | `src/Game.Content` 下除 `Loading/ContentSource.cs`（`FileSystemContentSource` 与接口同文件）外，任何 `.cs` 不得出现 `File.` / `Directory.` 的 IO 调用 | 内容装载只能经 `IContentSource` 端口；原 `JsonContentLoader.LoadFromFile` 绕过端口直接读盘，2026-12-01 移除，整包 JSON 改用零 IO 的 `LoadFromJson(string)` | 0 命中（`GameContent_ReadsContentOnlyThroughContentSource`，2026-12-01 建立；规划者复核：`JsonContentLoader.cs` 植入 `File.Exists` → 报红，恢复后哈希一致） |

负例：`EngineIndependenceScanner_DetectsInjectedGodotProjectFile` 在临时目录构造一个同时声明引擎 SDK、引用 `GodotSharp`、引用宿主工程的项目文件，断言四类标记全部被报告。该负例不依赖引擎构建产物，未安装引擎时照样成立。 2026-12-01：禁入名单扩展到其它常见 C# 引擎（`UnityEngine`、`UnityEditor`、`MonoGame`、`Stride.`、`FNA.`、`WaveEngine`、`Evergine`、`FlatRedBall`、`Duality`），负例样本同步覆盖全部标记。I3 / I4 / I5 的内联负例在 `PortabilityGuardTests`（单目标 / 缺项 / 多项目标框架、白名单外的包）；四条规则另做过临时破坏生产文件的回归先行验证，四个守卫均报红，恢复后文件逐字节一致（见 `dev-logs/2026-12-multi-target-net8-net10.md`）。

### 规则组 J：系统时间读取边界（时钟端口，2026-12-02）

规则组 E 的强化/扩展：把“规则层不得直读系统时间”覆盖到 `Game.Infrastructure`，并补上 `DateTime.Today`。实现：`test/Game.Tests/Architecture/TimeSourceBoundaryGuardTests.cs`（复用 `SourceRuleScanner`）。

| ID | 规则 | 豁免（显式清单，只减不增） | 建立时基线 |
|---|---|---|---|
| E1 / J1 | `Game.Foundation`/`Game.Foundation.Hosting`/`Game.Modules.*`/`Game.Core`/`Game.Application`/`Game.Infrastructure` 源码禁止 `DateTime.UtcNow`、`DateTime.Now`、`DateTime.Today`、`DateTimeOffset.UtcNow`、`DateTimeOffset.Now`（`.Date` 经前缀一并覆盖） | `Game.Foundation`：E1 豁免 `Abstractions/IClock.cs`、`Engine/SystemRandomService.cs`、`Engine/DeterministicRandomService.cs`；J1 仅豁免 `Abstractions/IClock.cs`。其余层：当前**为空**。`Game.Headless` 不在扫描范围 | 0 命中（`CoreApplicationInfrastructure_HaveNoDirectSystemTimeReads`、`CoreLayer_HasNoDirectTimeOrRandomCallsOutsideEngineImplementations`） |
| J2 | 端口实现“非空转”校验：`Abstractions/IClock.cs` 必须存在且确实含系统时间读取；它只应因文件豁免而不被 J1 报告 | — | 通过（`ClockPortImplementation_IsTheOnlyAllowedSystemClockRead`） |
| J3 | `src/Game.Godot` 源码同样禁止上述五种直接系统时间读取；宿主只能经 `Game.Godot.HostClock`（宿主保存的 `IClock` 实例，与 `GameSession` 注入的是同一对象）与 `DailyResetCalendar` 取时间 | 见下「J 组宿主豁免表」，当前 2 个文件 | 0 命中（`GodotHost_HaveNoDirectSystemTimeReads`）；扫描根由 `ArchitectureGuardPaths.SrcRoot`（`<repo>/src`）拼 `Game.Godot` 得到，确认覆盖宿主目录 |
| J4 | 宿主豁免完整性：每条 `GodotTimeExemptions` 必须指向真实存在的宿主源文件，且以 `src/Game.Godot/<相对路径>` 原文出现在本文档 J 组豁免表 | — | 通过（`GodotTimeExemptions_AreExistingHostFilesRegisteredInDocs`） |

**J 组宿主豁免表（`src/Game.Godot` 内允许直接读系统时间的文件，只减不增）**：

| 文件 | 用途 | 理由 |
|---|---|---|
| `src/Game.Godot/Dev/DevTestScene.cs` | achievement 探针 id 的 ticks、日志行前缀时间戳 | 纯开发/冒烟场景，不参与游戏规则时间与任何跨天判定 |
| `src/Game.Godot/UI/MainMenu/AssetPreviewPanel.cs` | 导出截图/JSON 的文件名时间戳 | 主菜单美术预览工具，纯开发产物命名，不参与规则时间 |

**豁免登记（扫描范围外的系统时间点）**：

| 文件 | 用途 | 理由 |
|---|---|---|
| `src/Game.Headless/ConsoleDiagnosticLogger.cs` | 日志行前缀时间戳 | 宿主诊断输出，本地系统时间合理；不属于游戏规则时间 |
| `src/Game.Headless/Program.cs`（`HeadlessContentToolingExport.GeneratedAtUtc`） | 导出文件生成时间元数据 | 等同日志/文件名时间，非游戏规则时间 |

（`Game.Headless` 整体不在 J 组扫描范围；上表为“为什么不扫描它”的显式说明。`src/Game.Godot` 自 2026-12-02 起纳入 J3/J4 扫描：`UI/Activity/ActivityPanel.cs` 与 `UI/Dungeon/DungeonPanel.cs` 的跨天判定改走 `DailyResetCalendar.ResetDayFor(HostClock.Instance)`，`Persistence/HostStores.cs` 的 `LocalSaveStore` 与 `Bootstrap/PreviewGameBootstrap.cs` 的 `HttpOnlineService`/在线身份创建改注入同一 `HostClock.Instance`，其余命中点见上表豁免。）

**反向测试方法（2026-12-02 已执行）**：在 `src/Game.Application/Online/OnlinePlatformService.cs` 顶部临时插入一行 `DateTime.UtcNow`（注释形式即可命中规则）→ `dotnet test --filter FullyQualifiedName~TimeSourceBoundaryGuardTests` 报红（`J.no-direct-system-time: OnlinePlatformService.cs:6`）→ 删除该行 → 文件 SHA256 恢复为 `95fcd821b98b617f323e63f4c8b2a0f381b5f583cb7a1b07faef69fa7ab505d1`，守卫 3/3 通过。另有内联负例 `TimeSourceGuard_DetectsInjectedSystemTimeRead`（三种读取必须全部报告）。

**J 组宿主反向测试（2026-12-02 已执行）**：在非豁免文件 `src/Game.Godot/UI/Dungeon/DungeonPanel.cs` 的 `Refresh()` 首行临时插入 `var t = DateTime.UtcNow;` → `dotnet test test/Game.Tests/Game.Tests.csproj --no-build --filter FullyQualifiedName~GodotHost_HaveNoDirectSystemTimeReads` 报红（`J.no-direct-system-time: ...DungeonPanel.cs:37: var t = DateTime.UtcNow;`）→ 删除该行 → SHA256 恢复为 `7032b36e94732e2feb3abc741df97a308886dbe33ec9a40b4ac531835ad2ea6f`，守卫 1/1 通过。另有内联负例 `GodotHostTimeGuard_DetectsInjectedSystemTimeRead`。

## 3. 宿主写状态禁区名单

`HostStateMutationScanner.ForbiddenMutationMethods` 是**显式禁区**（不是白名单）：每项对应一条已确认的状态所有权规则。当前：

| 子状态 | 禁区方法 | 归属 Application 入口 | 理由 |
|---|---|---|---|
| `Activities` | `TryDailyReset`、`TryWeeklyReset` | `ActivityService.EnsurePeriodReset()` | 周期重置清空/改写活动事实（`LastDailyReset`、`Records`、积分），必须经服务触发 |

禁区纪律：

- **只收紧，不放宽**：新确认一条宿主写状态路径就向名单增加一项；从名单移除项必须通过 ADR 说明为何该路径不再是宿主禁区。
- 名单之外的 mutation 调用**不在本守卫覆盖范围内**，不得把禁区当作"宿主可以调用其余一切方法"的许可。把新的 mutation 纳入名单属于新增规则，属于守卫维护工作。

## 4. 守卫能力边界

机械检查能守住什么、守不住什么，必须如实声明：

- **覆盖**：编译期固化的程序集引用；`src/Game.Godot` 中 `Game` / `Game.Session` / `_session` / `Session` 前缀的 `State.*` 直接访问链、同文件内的 `var x = ...State.<Sub>[.Prop]` 单级局部变量中转、`State.*` 链赋值；测试源码的宿主路径访问模式；规则层的直接平台时钟/随机调用（E 组，按模式文本匹配 + 显式文件豁免）。
- **不覆盖**：跨方法/跨类型传递状态对象后的调用（无数据流跟踪）；反射或字符串构造的调用；经包装类型的间接平台访问；UI 中实现业务规则等语义级边界（boundaries §2/§8）无法用正则判定，靠评审与人工检查。
- E 组豁免清单的纪律与宿主禁区名单相同：**只收紧不放宽**；豁免条目必须带去向说明，迁移完成后即从清单删除。
- 宿主读取状态是允许的（boundaries §8：简单面板可直接读稳定只读状态）；负例测试 `HostStateGuard_AllowsReadAccessPatterns` 固化了读取模式不得误报，防止守卫退化成"禁一切"。

## 5. 运行命令

```text
# 引擎无关核心（不需要 Godot SDK / 引擎产物）
dotnet build engine-free-core.sln -v q --nologo
dotnet test engine-free-core.sln --nologo

# 含 Godot 宿主的完整解决方案
dotnet build engine-free-rpg.sln -v q --nologo
dotnet test engine-free-rpg.sln --no-build --nologo

# 只跑架构守卫
dotnet test test\Game.Tests --no-build --nologo --filter "FullyQualifiedName~Architecture"

# net8.0 运行时按需验证（本仓库未内置验证脚本；可安装 .NET 8 运行时或指定含 .NET 8 的 DOTNET_ROOT 后运行测试）
```

守卫找不到仓库根（`Directory.Build.props` + `src/Game.Core/Game.Core.csproj`）或源码目录时**必须失败**，不允许静默跳过（`ArchitectureGuardPaths`）。仓库根定位不再依赖 `engine-free-rpg.sln`，因此只检出核心子树时守卫照常运行。

## 6. 存量违规修复记录（2026-11-06，建立守卫时）

| 位置 | 违规 | 修复 |
|---|---|---|
| `src/Game.Godot/UI/Activity/ActivityPanel.cs:46-47` | UI 刷新路径直接调用 `state.TryDailyReset()/TryWeeklyReset()` | 新增 `ActivityService.EnsurePeriodReset()`（`src/Game.Application/ActivityService.cs`），面板改调 `Game.Session.ActivityService.EnsurePeriodReset()`；测试 `ActivityServiceTests`。后续批次已进一步移出 UI：由 `SessionFlowService.InitializeRuntimeState()` 在 Start/Replace/Load 显式调用，`ActivityPanel.Refresh` 只读状态 |
| `src/Game.Godot/Dev/DevTestScene.cs:745` | Dev 场景直接调用 `Game.State.SetBattleHistory(...)` | 新增 `BattleHistoryService.ReplaceEntry(BattleHistoryEntry)`（`src/Game.Application/BattleHistoryService.cs`），Dev 场景改调 `Game.BattleHistoryService.ReplaceEntry(...)`；测试 `BattleHistoryTests.ReplaceEntry_*` |

两处修复均为"把状态写入收敛到 Application service"，行为不变。修复与守卫建立过程的完整记录（含一次编码损坏事故及其恢复、残留差异）见 [../dev-logs/2026-11-architecture-guards.md](../dev-logs/2026-11-architecture-guards.md)。

## 7. 扩展纪律

- 新增守卫规则：先在本文档登记（ID、依据、当前基线），再实现测试；不允许先写检查再补理由。
- 新增禁区项（收紧）：更新 §3 表与 `ForbiddenMutationMethods`，补充负例。
- 数量基线（如"某层 `GameSession` 依赖文件数"）是 Step 4 的迁移工具，不是本守卫的验收形式；本守卫不使用数量豁免。
- 与 roadmap 的衔接：§3.2.1（会话门面）、§3.2.2（总仓储）的收敛属于 Step 4，不在本守卫范围。
