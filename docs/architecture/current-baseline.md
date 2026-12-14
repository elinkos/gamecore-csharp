# 当前事实基线（Step 1）

> 状态：事实基线快照
> 生成背景：`docs/game-framework-architecture-roadmap.md` §15 Step 1「建立事实基线」的调查输出。
> 调查日期：2026-11-06。所有路径均相对仓库根（`iml/`）。
>
> 本文件只记录**当前代码事实**，不定义目标架构。目标见 [../game-framework-architecture-roadmap.md](../game-framework-architecture-roadmap.md)；当前规范见 [../architecture-boundaries-and-migration.md](../architecture-boundaries-and-migration.md)。
>
> 最新更新：2026-11-07（加入当前 Core 轨复核实测与 Godot 4.8.0-beta.2 生成器阻塞；2026-11-06 Step 1 快照保留并逐步标注时点，历史值不冒充当前值）；2026-11-10 本地 JSON 持久化改为原子写入（§3.1 更新注记，规则 H9）。

## 0. 证据口径

本文使用四类标记区分结论强度：

| 标记 | 含义 |
|---|---|
| 【代码确认】 | 本次调查直接读源码/工程文件确认的事实，附路径与行号 |
| 【运行确认】 | 本次调查实际执行命令得到的输出结果（见 §7 检查记录） |
| 【文档声明】 | 文档写了但本次未逐条验证的内容，或与代码存在差异的声明（差异在 §6 单列） |
| 【结构推断】 | 基于代码结构做出的推断风险，未经运行验证 |
| 【待实测】 | 需要后续运行/环境才能回答的问题 |

## 1. 基线一：项目和程序集依赖图

### 1.1 解决方案内的项目清单

【代码确认】`engine-free-rpg.sln` 收录 10 个项目（`engine-free-rpg.sln:4-26`）：

| 项目 | 类型 | 路径 |
|---|---|---|
| engine-free-rpg | Godot 宿主程序集（Godot.NET.Sdk/4.8.0-beta.2，net10.0；【时点注记】Step 1 调查时点为 4.7.2，按当时记录保留） | `engine-free-rpg.csproj` |
| Game.Core | 领域内核（classlib） | `src/Game.Core/` |
| Game.Content | 内容装配（classlib） | `src/Game.Content/` |
| Game.Application | 应用服务（classlib） | `src/Game.Application/` |
| Game.Infrastructure | 外部适配（classlib） | `src/Game.Infrastructure/` |
| Game.Headless | Headless 宿主（Exe） | `src/Game.Headless/` |
| StoryDsl.Runtime | 剧情脚本运行时（classlib） | `src/StoryDsl.Runtime/` |
| Game.Tests | xunit 测试 | `test/Game.Tests/` |
| StoryDsl.Runtime.Tests | xunit 测试 | `test/StoryDsl.Runtime.Tests/` |
| StoryDsl.DetectiveConsumer.Tests | xunit 测试 | `test/StoryDsl.DetectiveConsumer.Tests/` |

【代码确认】`Game.Godot` 不是独立 csproj：根 `engine-free-rpg.csproj:15` 用 `<Compile Include="src\Game.Godot\**\*.cs">` 把 `src/Game.Godot/` 的 122 个 `.cs` 编入宿主程序集。各程序集源码规模（实测）：Game.Core 269、Game.Application 151、Game.Godot 122、Game.Content 20、StoryDsl.Runtime 11、Game.Infrastructure 9、Game.Headless 4 个 `.cs` 文件。（【历史时点】以上程序集源码规模为 2026-11-06 调查快照（Step 1 时点，本轮修正前口径）的历史值，按当时记录保留；截至 2026-11-06 当前 Game.Application 源码为 148 个 `.cs` 文件，其余以代码和测试为准。）

【代码确认】解决方案之外还存在 6 个工具 csproj（`tools/ClosureCompleter`、`tools/IterativeRemover`、`tools/JinyongRemover`、`tools/KeepListAnalyzer`、`tools/LegacyAnimationImporter`、`tools/WhitelistRemover`），均未加入 `engine-free-rpg.sln`，`dotnet test engine-free-rpg.sln` 不会构建它们。

### 1.2 项目引用方向

【代码确认】引用关系（各 csproj 的 `ProjectReference`）：

```text
engine-free-rpg (Godot 宿主)
  -> StoryDsl.Runtime, Game.Content, Game.Application, Game.Infrastructure
     （engine-free-rpg.csproj:19-22；未直接引用 Game.Core，经 Application 传递）

Game.Core -> StoryDsl.Runtime                    （src/Game.Core/Game.Core.csproj）
Game.Content -> Game.Core, StoryDsl.Runtime      （src/Game.Content/Game.Content.csproj）
Game.Application -> Game.Core, StoryDsl.Runtime  （src/Game.Application/Game.Application.csproj；
                                                   不引用 Game.Content、Game.Infrastructure）
Game.Infrastructure -> Game.Application, Game.Core
Game.Headless -> Game.Application, Game.Content, Game.Core, Game.Infrastructure

Game.Tests -> Application, Core, Content, Infrastructure, Headless
StoryDsl.Runtime.Tests -> StoryDsl.Runtime
StoryDsl.DetectiveConsumer.Tests -> StoryDsl.Runtime
```

【结构推断】依赖图无环；`Game.Core -> StoryDsl.Runtime` 意味着"领域内核"依赖剧情脚本运行时，`StoryDsl.Runtime` 是事实上的最底层共享库。这与路线图"SharedKernel/游戏包"分层（roadmap §5.1）中的位置设想不同，属于当前真实形态。

### 1.3 Godot / 文件系统 / HTTP 依赖

【代码确认】**Godot 依赖只在宿主程序集**：

- `engine-free-rpg.csproj:1` 当前使用 `Godot.NET.Sdk/4.8.0-beta.2`（【时点注记】2026-11-06 Step 1 调查时为 `Godot.NET.Sdk/4.7.2`，该历史记录不代表当前 SDK pin）。
- 在 `src/Game.Core`、`src/Game.Application`、`src/Game.Infrastructure`、`src/Game.Headless`、`src/StoryDsl.Runtime` 全部源文件中执行 `findstr /s /m /c:"Godot"`（逐项目运行）：0 命中（排除 obj）。
- `src/Game.Content` 仅 1 处命中且为注释：`src/Game.Content/Loading/InMemoryCultivationRepository.cs:8`（"由 Godot 端的 Game.ContentRepository 同时暴露"），无代码依赖。
- 在这些项目中执行 `findstr "using Godot"`：0 命中。
- 【运行确认·历史时点】2026-11-06 Step 1 时 `dotnet build engine-free-rpg.sln` 成功、0 警告 0 错误，说明当时的 Godot 宿主可脱离编辑器编译。截至 2026-11-07，`engine-free-rpg.csproj` 已固定 `Godot.NET.Sdk/4.8.0-beta.2`，宿主 build 因 5 个源生成器 CS1503 失败（见 §7 第 9、11 条），该历史构建结论不再代表当前状态。

【代码确认】**文件系统访问分布**（本 shell 未安装 `git`/Unix 工具，全部用 `findstr` 实测）：

| 层 | 文件 | 证据 |
|---|---|---|
| Game.Core | 无 | `findstr /c:"File.Read" /c:"File.Write" /c:"Directory." /c:"Path."` 在 Core 仅命中 grid 移动 `Path` 属性（BattleCommandReplayRunner.cs:366 等），非 System.IO |
| Game.Application | 无 | 同上搜索 0 命中 |
| Game.Content | `Loading/JsonContentLoader.cs:13`、`Loading/JsonContentLoader.Directory.cs:76-272`（File.ReadAllText / Directory.GetFiles / Path.Combine） | 内容加载器直接读盘 |
| Game.Headless | `Program.cs:56,257-284,419-426`（Path/Directory/File 读写 smoke 配置与导出） | Headless 宿主读盘 |
| Game.Godot | 5 个文件使用 File/Directory API：`Persistence/LocalSaveStore.cs:24-25,43-52`、`Persistence/LocalProfileStore.cs:12-35`、`Persistence/LocalOnlineIdentityStore.cs`、`Persistence/LocalOnlineSettingsStore.cs`、`Persistence/LocalUserSettingsStore.cs`（按 `findstr /m /c:"File."` 计 5 文件）；`Content/GodotContentPackageLoader.cs:88-157` 用 `Godot.DirAccess/FileAccess` 读 `res://data` | 持久化与内容装载 |
| StoryDsl.Runtime | 无 | 搜索 0 命中 |

【代码确认】**HTTP 依赖只在 Game.Infrastructure**：

- `src/Game.Infrastructure/Online/HttpOnlineService.cs:19,33,620`（`HttpClient`，guest ID + 可选 HMAC 协议）。
- `src/Game.Infrastructure/Online/GmtoolTaskClient.cs:20,24`（`HttpClient`，gmtool 客户端）。
- `src/Game.Godot` 中搜索 `HttpClient` / `Godot.HttpRequest`：0 命中，Godot 层全部通过 `Game.Infrastructure.HttpOnlineService` 间接上网（`src/Game.Godot/Bootstrap/PreviewGameBootstrap.cs:122-143` 决定用 `HttpOnlineService` 还是 `NullOnlineService`）。

【代码确认】**平台能力全局调用**（`DateTimeOffset.UtcNow` / `Random.Shared` / `new Random()`）：

- Game.Application：26 处（26 个文件命中行数）。
- Game.Core：`Engine/SystemRandomService.cs:13,15`（抽象的默认实现）、`Event/EventDefinitions.cs:99,126`（EventState 随机种子）、`Probability.cs:23`。
- Core 已有 `IRandomService` 抽象（`src/Game.Core/Abstractions/IRandomService.cs:3`）与 `DeterministicRandomService` / `SystemRandomService`；没有 `IClock` 抽象。这与 roadmap §3.2.6"平台能力注入不完整"的诊断一致。
  > 2026-11-06 更新（roadmap Step 3）：新增 `IClock`/`SystemClock`（`src/Game.Core/Abstractions/IClock.cs`）；Core 全部直接调用已迁移（状态方法时间参数化、EventState 种子注入、Probability 便捷重载删除），Application 迁移了代表性路径（Alchemy/WorldBoss/Map/WorldTrigger/结算计算器/GameSession 播种/SaveGameService 兜底），其余批次以文件级豁免清单登记在守卫 E2（[architecture-guards.md](architecture-guards.md) 规则组 E），守卫禁止新增直接调用。

【代码确认】仓库根 `.gitmodules:1-14` 声明 3 个子模块：`jyx-legacy-data`、`jyx-legacy-dll`、`data`（指向 github.com/jyx-remake/jyxr-data）。【待实测】本环境 `git` CLI 不可用（`git --version` 报"'git' 不是内部或外部命令"），无法确认仓库是否为 Git 工作树、子模块是否正式初始化；`data/` 有实际内容（89 个 JSON），`jyx-legacy-data`、`jyx-legacy-dll` 目录为空。

## 2. 基线二：服务依赖图（GameSession 焦点）

### 2.1 GameSession 创建的服务

【代码确认】`src/Game.Application/GameSession.cs:9-135` 构造函数装配链：

```text
构造参数: GameState initialState, IContentRepository contentRepository,
          IRpgStoryHost storyRuntimeHost, IDiagnosticLogger?, GameProfile?,
          GameConfig?, GameSettings?, IOnlineService?, OnlineIdentityState?
  1) 模块 context：BattleModuleContext / StoryModuleContext / WorldModuleContext（41-43）
  2) OnlineModuleAssembler.Create(this, onlineService)（44）→ 11 个 Online 服务
  3) SaveGameService / ProfileService / SessionFlowService（57-59）
  4) RomanceService / EndingResolverService / RomanceDiagnosticService（60-62）
  5) PartyService / InventoryService / ChestService（63-65）
  6) ProgressionModuleAssembler.Create(this)（66）→ Character/SkillMastery/LifeOrigin/Cultivation/Skill
  7) ItemUseService / ShopService / EquipmentRefinementService（70-72）
  8) BattleModuleAssembler.Create(this, BattleContext)（73）→ 14 个 Battle 服务
  9) WorldModuleAssembler.Create(this, ...)（88-94）→ 10 个 World 成员
 10) StoryModuleAssembler.Create(this, ContentRepository, storyRuntimeHost)（105）→ 4 个 Story 成员
 11) ProfileOwnershipAuditService / GameFrameworkReadinessService（109-110）
 12) DeathPenalty/Alchemy/Home/Exploration/Bond/Venue/Quest/Artifact/Formation/Mount/
     Dungeon/Activity/Achievement/Roster/Storage/Economy/WorldBoss/Faction/WorldMap/
     WorldNpcEncounterService 直接 new（113-133）
 13) WorldviewService.ApplyToState()（134）
```

【代码确认】公开面：`GameSession` 共 85 个公开属性（`GameSession.cs:137-225`），其中 75 个是服务/context 属性，另含 `State`、`Profile`、`OnlineIdentity`、`Config`、`Settings`、`ContentRepository`、`Events`、`BattleContext/StoryContext/WorldContext/GameActionContext`。公开方法 3 个：`ReplaceState`（227）、`ReplaceProfile`（237）、`ReplaceOnlineIdentity`（239）。【时点注记】本段"共 85 个公开属性""75 个服务/context 属性"为早期基线快照的历史值，按当时记录保留；当前反射守卫基线为 90 个公开属性、3 个公开方法（`GameSessionPublicSurfaceGuardTests.PublicPropertyBaseline`/`PublicMethodBaseline`）。当前 `GameSession` 有 4 个 context 属性；服务属性数量依统计口径而异，本基线不将未统一口径的分类数作为当前事实。

【代码确认】读档/新游戏时状态替换路径：`ReplaceState` 会同步替换三个模块 context 的 State 引用并重放 `WorldviewService.ApplyToState()`（`GameSession.cs:227-235`）。【运行确认】`FrameworkStateBoundaryTests.ReplaceState_UpdatesAllModuleContexts`（`test/Game.Tests/FrameworkStateBoundaryTests.cs:45-56`）通过。

### 2.2 依赖完整 GameSession 的代码

【代码确认】在 `src/Game.Application` 的 151 个 `.cs` 中，97 个文件出现 `GameSession session` 形参（99 处匹配）；除 `GameSession.cs` 本体外，覆盖几乎所有服务文件（含 5 个 `Composition/*Assembler.cs`）。【时点注记】此处 151 个 `.cs` 为 Step 1 调查快照的历史值，截至 2026-11-06 当前源码为 148 个 `.cs` 文件。代表性构造签名：

- `SaveGameService(GameSession session, ...)`（`src/Game.Application/SaveGameService.cs:12`）
- `ProfileService(GameSession session, ...)`（`src/Game.Application/ProfileService.cs:11`）
- `SessionFlowService(GameSession session)`（`src/Game.Application/SessionFlowService.cs:11`）
- `BattleService(GameSession session)`（`src/Game.Application/BattleService.cs:38`）
- `QuestService(GameSession session)`（`src/Game.Application/QuestService.cs:11`）
- `StoryService(GameSession session, IRpgStoryHost host)`（`src/Game.Application/StoryService.cs:16`）

【时点注记】上述 97 个文件/99 处匹配为 2026-11-06 调查快照（Step 1 时点，本轮修正前口径）的历史值，按当时记录保留；当前以代码和测试为准。

> **2026-11-06 第二批会话依赖收敛（roadmap Step 4）的历史统计快照**
>
> 以下保留第二批完成时的统计，不代表当前值。统计口径为 `src/Game.Application` 下排除 `obj/` 的 `.cs` 源码，并按 `GameSession session` 文本匹配文件/行数及 `IContentRepository` 引用文件数。
>
> | 指标 | 第二批快照值 |
> |---|---|
> | `.cs` 文件总数 | 148 |
> | 出现 `GameSession session` 形参的文件 | 87（第二批迁移前 91） |
> | 出现 `GameSession session` 形参的行 | 93（第二批迁移前 97） |
> | 出现 `IContentRepository` 的文件 | 32（第二批迁移前 32） |
> | 仍未分类的依赖项 | **未统计** |
>
> 第二批迁移了 4 个服务。该批结束时仍有 87 个文件以 `GameSession session` 形参构造；此为历史快照，当前数量见下方最新统计。

> **2026-11-07 第三批会话依赖收敛（roadmap Step 4）后的当前统计**
>
> 口径与上表完全一致（同一命令族、同一范围 `src/Game.Application`，排除 `obj/`、`bin/`）：`.cs` 文件数；含 `GameSession session` 的文件数/行数；含 `IContentRepository` 的文件数。本轮在 Git Bash 下用等价的 `grep -rl`/`grep -rn`/`find` 复核，并用 Python `os.walk`（跳过 `obj`、`bin`）交叉验证，两次结果一致。
>
> | 指标 | 值 |
> |---|---|
> | `.cs` 文件总数 | 148 |
> | 出现 `GameSession session` 形参的文件 | 84（本批前 87） |
> | 出现 `GameSession session` 形参的行 | 90（本批前 93） |
> | 出现 `IContentRepository` 的文件 | 31（本批前 32） |
> | 仍未分类的依赖项 | **未统计**（口径同上表，只报可直接机械计数的三项，不作推断） |
>
> 本批迁移 3 个服务：`WorldTimePredicates`（→ `WorldModuleContext`）、`StoryVariableResolver`（→ `StoryModuleContext`）、`WorldNpcEncounterService`（→ `IWorldContent` 内容端口）；三者的文件已不再出现 `GameSession session`，`WorldNpcEncounterService.cs` 同时移出 `IContentRepository` 文件清单。**`BattleObjectivePreviewService` 本批明确暂缓**：服务本身没有 Godot 直接调用点；它仍经公共静态 `BattleObjectiveProjectionService` 使用 `IContentRepository` 与角色查询，而该投影 helper 有 Godot 宿主调用点，未扩大公共 contract。仍有 84 个文件以 `GameSession session` 形参构造，依赖收敛未完成。
>
> 附带说明：`ArchitectureGuardNegativeTests.AssemblyGuard_DetectsGodotReferenceInHostBinary` 在本环境失败，原因是仓库内不存在 `engine-free-rpg.dll`（宿主程序集构建失败，见 `TODO.md:324` 已记录的 Godot 4.8 beta2 源生成器 CS1503 兼容性问题）；与本批改动无关。`--filter "FullyQualifiedName~Architecture"` 实测 35 个用例中 34 个通过、仅该 1 个失败。

【代码确认】例外——不持有完整 Session 的服务（模块 context / 端口化的代表）：

| 服务 | 依赖 | 证据 |
|---|---|---|
| BattleEncounterService | `BattleModuleContext` | `src/Game.Application/BattleEncounterService.cs:20` |
| BattleHistoryService | `BattleModuleContext` | `src/Game.Application/BattleHistoryService.cs:15` |
| BattleEncounterDeploymentService | `BattleModuleContext`（State/Config 经 context 读取） | `src/Game.Application/BattleEncounterDeploymentService.cs:24` |
| BattleReplayDiagnosticService | `Func<string, BattleReport>`（只读按 runId 查询） | `src/Game.Application/BattleReplayDiagnosticService.cs:33` |
| BattleEncounterResultPreviewService | `BattleEncounterService` + `IBattleContent`/`IWorldContent`/`IStoryContent`/`IShopContent`/`IItemContent` | `src/Game.Application/BattleEncounterResultPreviewService.cs:99-105` |
| WorldLocationCatalogService | `WorldModuleContext` | `src/Game.Application/WorldLocationCatalogService.cs:16` |
| WorldLocationProjectionService | `WorldLocationCatalogService` | `src/Game.Application/WorldLocationProjectionService.cs:84` |
| BattleObjectivePreviewService | `IContentRepository` + `Config.BattlePlayerTeam`；其调用的 `BattleObjectiveProjectionService` 公共静态 helper 另有 Godot 宿主调用点 | `src/Game.Application/BattleObjectivePreviewService.cs:58-66`；`src/Game.Godot/UI/Battle/Flow/BattlePresenter.cs:46` |
| WorldTimePredicates | `WorldModuleContext`（只读 State） | `src/Game.Application/WorldTimePredicates.cs:13-20` |
| StoryVariableResolver | `StoryModuleContext`（只读 State） | `src/Game.Application/StoryVariableResolver.cs:13-21` |
| WorldNpcEncounterService | `IWorldContent`（只读遭遇规则表，不读 State） | `src/Game.Application/WorldNpcEncounterService.cs:12-18` |

【代码确认】但各模块装配器仍把 `session` 传给大多数服务：

- `BattleModuleAssembler.Create` 造 14 个服务：9 个收 `session`（`BattleService`/`BattleReportService`/`BattleReplayPlaybackService`/`BattleObjectivePreviewService`/`BattleAiTurnService`/`BattleItemUseService`/`BattleEncounterResultProjectionService`/`BattleEncounterFlowService`/`SpecialBattleService`）；`BattleEncounterService`、`BattleHistoryService`、`BattleEncounterDeploymentService` 收 context；`BattleReplayDiagnosticService` 收 `reports.GetReport` 委托；`BattleEncounterResultPreviewService` 收 encounters + 内容端口（`src/Game.Application/Composition/BattleModuleAssembler.cs:23-69`）。
- `WorldModuleAssembler.Create` 中 `WorldTriggerService/MapService/MudCommandService/EventEngineService/WorldInteractionContentDiagnosticService/GameplayLoopService` 仍收 `session`；`WorldLocationCatalogService` 收 context，`WorldLocationProjectionService` 收 catalog 服务（`src/Game.Application/Composition/WorldModuleAssembler.cs:31-59`）。
- `StoryModuleAssembler` 中 `StoryPresentationService/StoryTimeKeyExpirationService` 收 `session`（`src/Game.Application/Composition/StoryModuleAssembler.cs:23-31`）。
- `ProgressionModuleAssembler` 5 个服务全部收 `session`（`src/Game.Application/Composition/ProgressionModuleAssembler.cs:15-20`）。
- `OnlineModuleAssembler` 11 个服务全部收 `session`（`src/Game.Application/Composition/OnlineModuleAssembler.cs:24-35`）。

【代码确认】`GameActionContext` 已按端口接收 `IWorldContent/IStoryContent/IShopContent`（`src/Game.Application/Composition/GameActionContext.cs:7-29`），但 `WorldModuleAssembler.cs:36-40` 把同一个总 `IContentRepository content` 连传三次去填充这三个端口。这与 [../architecture-boundaries-and-migration.md](../architecture-boundaries-and-migration.md) §5"新增应用服务不应默认依赖完整 IContentRepository"的方向一致但未完成。

### 2.3 依赖总 IContentRepository 的代码

【代码确认】`IContentRepository` 是总仓储：`interface IContentRepository : IBattleContent, IStoryContent, IWorldContent, IItemContent, IShopContent`（`src/Game.Core/Abstractions/IContentRepository.cs:19`），另有约 30 个领域的 Get/TryGet 方法（同文件 21-88 行）。`InMemoryContentRepository : IContentRepository, IHasCultivationRepository, IHasWorldviewRepository`（`src/Game.Content/Loading/InMemoryContentRepository.cs:22`）。

【代码确认】当前 Application 内引用 `IContentRepository` 的 31 个文件（2026-11-07 第三批迁移后）包括：`GameSession.cs`、`SaveGameService.cs`、`SessionFlowService.cs`、`NewGameStateFactory.cs`、`BattleService.cs`、`MapService.cs`、`MudCommandService.cs`、`CharacterService.cs`、`PartyService.cs`、`EquipmentRefinementService.cs`、`LifeOriginService.cs`、5 个 Formatters、`StoryCharacterCommands/StoryStateCommands/StoryPresentationService/StoryInvocationAuditService`、`Composition/StoryModuleAssembler.cs`、`Composition/WorldModuleAssembler.cs` 等。第二批的历史清单曾为 32 个；第三批 `WorldNpcEncounterService` 改用 `IWorldContent` 后当前为 31 个。

### 2.4 依赖 Godot 静态 Game 入口的代码

【代码确认】静态入口定义：`public static class Game`（`src/Game.Godot/Bootstrap/Game.cs:9-144`），静态持有 `_currentSession`，转发 `Session/State/Profile/OnlineIdentity/ContentRepository/Logger/Config/Settings` 与约 40 个服务转发属性（27-114 行）；`Game.Initialize(...)`（116）只收已构造的 `GameSession` 与 logger。

【代码确认】消费面（仅 `src/Game.Godot` 能引用它——其他项目无引用路径；Application/Core 已验证不含 "Godot" 字符串）：

- 至少 43 个文件直接引用静态 `Game.*` 成员（按 `Game.Logger/Game.Session/Game.Initialize/Game.SaveGameService/Game.StoryService/Game.InventoryService/Game.MapService` 搜索，含 `UIRoot.cs`、`World.cs`、`MapScreen.cs`、全部主要 UI 面板、`GodotStoryHost.cs`、`GodotStoryOpeningCommands.cs`、`TimedStoryCoordinator.cs`、持久化 Store 等）。
- 另有 4 个战斗 UI 文件通过别名 `using GameRoot = Game.Godot.Game` 引用：`UI/Battle/BattleScreen.cs:11`、`UI/Battle/Flow/BattleFlowOrchestrator.cs:7`、`UI/Battle/Flow/BattlePresenter.cs:6`、`UI/Battle/Presentation/BattleSkillPresentationContext.cs`（`findstr /m /c:"GameRoot"` 命中 5 文件，其中 `CombatantSelectPanel.cs` 同时出现在直接引用清单中）。
- 合计至少 47 个 Godot 文件依赖静态 Game 入口（下限估计）。

【结构推断】静态入口使 Godot 层与"当前会话"耦合：任何 UI 面板都能直接拿到任意服务，与 [../architecture-boundaries-and-migration.md](../architecture-boundaries-and-migration.md) §2"宿主把输入转换为 Application command"的边界并存。roadmap §3.2.1 对此已有诊断。

【代码确认】剧情命令库不经 Godot 静态入口：Story command/predicate 库都在 `Game.Application`（如 `StoryStateCommands.cs`、`StoryCharacterCommands.cs`），该程序集无 Godot 引用；宿主能力经 `IStoryLifecycleHost`（`src/Game.Application/IStoryLifecycleHost.cs`）与 `IRpgStoryHost` 注入。【运行确认】Game.Tests 中 Story 相关测试全部通过（见 §5）。

## 3. 基线三：状态所有权图

### 3.1 GameState（单机存档槽聚合根）

【代码确认】`src/Game.Core/Model/GameState.cs:23-200` 持有约 40 个领域状态：`World`（WorldRuntimeState）、`Adventure`、`Romance`、`ZhaoyeCampaign`、`LifeOrigin`、`Events`、`Party`、`Inventory`、`Chest`、`EquipmentInstanceFactory`、`Currency`、`Clock`、`Shop`、`Story`、`Journal`、`Quests`、`SpecialBattle`、`BattleHistory`、`OnlineBattleReports`、`OnlineRewards`、`Alchemist`、`Home`、`Bonds`、`Venues`、`Formations`、`Dungeons`、`Activities`、`Skills`、`SkillMastery`、`Warehouse`、`QuickSlots`、`Economy`、`Factions`、`Artifacts`、`Mounts`、`Roster`、`WorldBoss`、`OnlineQuests`。每个都有 `SetXxx(...)` 换整块对象。

【代码确认】创建者：

- 新游戏：`NewGameStateFactory.Create(...)`（`src/Game.Application/NewGameStateFactory.cs:20-75`），被 `SessionFlowService.StartCampaign/StartPostStorySandbox/StartNextRound` 调用（`src/Game.Application/SessionFlowService.cs:24-48`）。
- 读档：`SaveGame.RestoreState(IContentRepository, GameConfig)`（`src/Game.Core/Persistence/SaveGame.cs:102-153`），由 `SaveGameService.LoadSave` 调用并触发 `GameSession.ReplaceState` + 自动恢复 Pending 结算 + `SaveLoadedEvent`（`src/Game.Application/SaveGameService.cs:28-76`）。

【代码确认】保存：`SaveGame.Create(GameState)` 单一组装入口（`SaveGame.cs`）；`SaveGame.CurrentVersion = 46`（`BattleSettlementLedgerSaveSlotVersion = 46`）；开发期 `UpgradeToCurrent()` 只接受当前版本。Headless 输出 `saveVersion: 46`。
  > 2026-11-06 更新（roadmap Step 6）：`CurrentVersion` 升至 44（`SaveGameIdentitySaveSlotVersion`），`SaveGame` 增加 `GameId` 字段（Create 写入 `ContentPackageIdentity.Current.GameId`，已移至 `Game.Core.Persistence`）；`RestoreState` 前置 `EnsureGameId()`——不同 GameId 或声明缺失的档被 `save_game_identity_mismatch` 结构化拒绝。`UpgradeToCurrent()` 改走显式迁移链（`SaveMigrationChain.DevelopmentDefault`，开发期空链=除当前版本全拒，接口 `ISaveMigration`/结构化 `SaveMigrationResult`/`SaveMigrationException` 就绪）。ActivityState 完成首个 feature owner 切片（`ActivityStateOwner : IFeatureStateOwner<ActivityState, ActivityStateRecord>`，`RunFeatureStatesRecord` 的 Activities 映射委托 owner）。Headless 输出 `saveVersion: 44`。
  > 2026-11-08 更新（cardduel 真实会话）：`GameSession` 新增可选 `ContentPackageIdentity` 构造参数与 internal `GameId`；`SaveGameService.CreateSave/LoadSave` 使用会话 `GameId`，`SaveGame.Create(GameState, gameId)` / `RestoreState(..., expectedGameId)` 不再写死 `ContentPackageIdentity.Current`。默认（xianwu）行为不变。
  > 2026-11-09 更新（战斗结算收口）：`CurrentVersion` 升至 45（`BattleSettlementLedgerSaveSlotVersion`），`SaveGame` 新增 `BattleSettlementLedger`（`GameState.BattleSettlementLedger`）。该日志按 `RunId` 记录胜利奖励抽取快照与每个副作用阶段（资源同步、逐角色经验、货币、逐掉落、历史条目、outbox）的完成事实，使 `BattleService.CompleteBattle` 在部分失败重试和读档恢复下幂等；同 RunId 不同结果抛 `battle_settlement_conflict`。日志同时保存首次结算的 `RewardCharacterIds`、玩家 HP/MP 快照与 `SelectedCharacterIds`，`BattleService.ResumeBattle(request)` 可在没有 `BattleState` 的进程重启后补齐缺失阶段；奖励词条在应用/投影前经内容库重新 `Resolve`。历史完成条目先于奖励应用查重，outbox 入队失败时日志保持 `Pending` 并向上抛出以便重试。`GameState` 中的 `BattleSettlementLedger` 属于存档事实，不是进行中 `BattleState` 的存档。
  > 2026-11-09 更新（v46 恢复加固）：`CurrentVersion` 升至 46（`BattleSettlementLedgerSaveSlotVersion`）。结算日志新增 `RewardsFinalized`（奖励固定/历史认领后禁止重抽）与 `Source`（恢复历史来源）。`SaveGameService.LoadSave` 在 `SaveLoadedEvent` 前自动恢复所有非 `Completed` 条目，真实宿主 `SaveSlotSelectionPanel → Game.LoadSave` 因此覆盖 Pending；恢复不需要 `BattleState`。历史认领且本地无奖励快照时 `BattleCompletionResult.SettlementStatus = SettledByHistory`，`Settlement=null` 明确表示“奖励已由历史结算、不可重放”，不是“没有奖励”。上下文缺失的经验阶段抛 `battle_settlement_context_missing`，不静默标记完成；v45 存档按开发期策略以 `save_version_unsupported` 拒绝。

【代码确认】Godot 落盘：`LocalSaveStore.SaveCurrentSession` 写 `user://saves/save-slot-{i}.json` 与 `user://saves/autosave.json` 的 `LocalSaveEnvelope(Version=2, SaveGame, SavedAtUtc)`（`src/Game.Godot/Persistence/LocalSaveStore.cs:22-55,265-271`）；读档按 `LocalSaveReadFailureReason` 结构化失败（57-79,183-235）。
  > 2026-11-10 更新（原子写入）：五个本地 JSON 持久化存储（`LocalSaveStore`/`LocalProfileStore`/`LocalOnlineIdentityStore`/`LocalOnlineSettingsStore`/`LocalUserSettingsStore`）不再直接 `File.WriteAllText`，统一改经 `Game.Infrastructure.Persistence.AtomicFileWriter`（同目录 `{目标名}.tmp-{Guid:N}` 临时文件 → `Flush(flushToDisk: true)` → 目标存在时 `File.Replace`、首次写入 `File.Move`；失败路径清理本次临时文件并保全目标旧文件）。写入工具为纯 `System.IO`、无 Godot 依赖，位于 Infrastructure 进程外适配层。未采用 .bak 备份（`File.Replace` 备份参数为 null），恢复策略即"替换失败时目标保持原内容"；极端崩溃窗口可能残留 temp，由下次写入或人工清理。`Game.Headless.Program.cs` 的 `--export` JSON 属 CLI 诊断输出、不在运行时用户数据持久化范围。守卫 H9（`GodotPersistence_StoresWriteThroughAtomicFileWriter`）禁止 Persistence 目录回退到直接文件写入。

### 3.2 World 状态

【代码确认】`WorldRuntimeState` 是 Location/MapEventProgress/MudSession/WorldMap/Interactions/Triggers 的唯一 owner（`src/Game.Core/Model/WorldRuntimeState.cs:3-29`）；`GameState` 的旧平铺属性 `Location/MapEventProgress/MudSession/WorldMap/WorldInteractions/WorldTriggers` 全部转发到它（`GameState.cs:36-58`），不存第二份。【运行确认】`FrameworkStateBoundaryTests.WorldRuntimeState_OwnsAllLegacyWorldViews` 断言 `Assert.Same`（`FrameworkStateBoundaryTests.cs:10-20`）通过。

【代码确认】修改入口：地图切换走 `MapService` → `State.World.Location.ChangeMap(map.Id)`（`src/Game.Application/MapService.cs:41`）；MUD/探索/触发/事件经 `MudCommandService`、`EventEngineService`、`WorldTriggerService`（均收 `GameSession`，见 §2.2）。存档侧为独立 record：`LocationRecord`、`MapEventProgressRecord`、`MudSessionStateRecord`、`WorldMapStateRecord`、`WorldInteractionStateRecord`、`WorldTriggerStateRecord`（`SaveGame.cs:21-34`）。【运行确认】世界状态 round-trip 由 `FrameworkStateBoundaryTests.SaveGame_RestoreState_RoundTripsCanonicalWorldState`（`FrameworkStateBoundaryTests.cs:23-42`）覆盖并通过。

### 3.3 Story 状态

【代码确认】`StoryState`（`src/Game.Core/Model/StoryState.cs:6-124`）持有 Variables / CompletedStoryIds / TimeKeys / LastStoryId，方法式修改。写入点：

- 段落完成：`StoryService.CompletionObserver.OnEventAsync` → `State.Story.MarkCompleted` / `SetLastStory` + `StoryStateChangedEvent`（`src/Game.Application/StoryService.cs:68-80`）。
- 世界观变量：`WorldviewService.ApplyToState` 把世界观 flag/变量写入 `State.Story.Variables`（`src/Game.Application/WorldviewService.cs:71-93`），在 GameSession 构造（`GameSession.cs:134`）和 `ReplaceState`（`GameSession.cs:234`）时重放。
- 限时剧情：`StoryTimeKeyExpirationService` 读/写 `State.Story.TimeKeys`（`src/Game.Application/StoryTimeKeyExpirationService.cs:19,52`）。
- 剧情命令：`StoryStateCommands` 等命令库经 `StoryState` 方法修改。

【结构推断】世界观事实同时存于 `Adventure.WorldviewId`（权威，`AdventureState.cs:15`）与 `Story.Variables` 的 7 个世界观变量/flag（`WorldviewService.cs:9-14,82-88`）。后者是投影，但物理上留在存档 JSON 中，属于"同一事实两处落地"的候选风险（未发现两者可独立漂移的直接证据）。

### 3.4 Battle 状态

【代码确认】进行中的 `BattleState` **不在 GameState**：生产路径由 `BattleScreen` 经 `BattleEngineFactory.CreateActivity(...)` 创建 `BattleGameplayActivity`，在活动 `Start()` 内调用 `BattleService.BuildBattleState(...)` 构建并由活动持有；`BattleScreen._state` 只是活动状态的 UI 引用。结算只经 `BattleGameplayActivity.Complete()` → `BattleService.CompleteBattle`，Godot 战斗 UI 不再直接调用 `BuildBattleState` 或 `CompleteBattle`（守卫 G1/G2，`test/Game.Tests/Architecture/ArchitectureSourceBoundaryGuardTests.cs`）。进行中 `BattleState` 仍不随存档保存；存档含 `SpecialBattleStateRecord`、`BattleHistoryRecord` 与 v46 的 `BattleSettlementLedger`。

【结构推断】战斗进行中不可存档（存档聚合里没有活跃 BattleState 的槽位）；战斗事实进入存档的路径是结算投影（`SpecialBattleState`）、战报/历史（`BattleHistoryState`）与 RunId 结算日志（`BattleSettlementLedger`）。这与 roadmap §8.5"进行中的玩法状态是否可保存由玩法模块声明"目前是"事实上的否"；结算日志只记录已抽取奖励和副作用阶段，不是可恢复的进行中战斗。

【代码确认】结算副作用：胜利奖励由 `BattleService` 先固定到 `BattleSettlementLedgerRewards`（`RewardsFinalized`），再按阶段应用；经验按角色 ID、货币、掉落按索引、历史按 RunId、outbox 按幂等键去重。`SaveGameService.LoadSave` 自动遍历 Pending 条目调用 `BattleService.ResumeBattle(entry)`，恢复失败以 `battle_settlement_resume_failed` / `battle_settlement_context_missing` 结构化抛出，保留 Pending，不静默标记成功；历史认领且无本地奖励快照时返回 `SettledByHistory` 语义。`BattleEncounterResultProjectionService` 负责战斗结果投影（`src/Game.Application/BattleEncounterResultProjectionService.cs`）；AI 行动在 `BattleAiTurnService`（`src/Game.Application/BattleAiTurnService.cs`），但宿主入口统一经 `BattleGameplayActivity` 的 item/AI 命令分发，`BattleFlowOrchestrator` 不直接调用服务（守卫 G3）。

> 2026-11-12 更新（战斗撤销/致死/回放加固）：三项现行战斗行为收口，不改变引擎状态模型。① 移动撤销：`BattleActionContext.HasIrreversibleEffects` 由 `MoveTo` 在检测到不可逆副作用（OnEnter 触发器/移动钩子产生的治疗、伤害、怒气、MP、buff、一次性机关消耗等——以事件日志出现 `Moved`/`SpeechRequested` 以外事件判定，`BattleEngine.Movement.cs` 的 `HasIrreversibleSideEffects`）后置位，`RollbackMove` 置位时返回 Failed（"Battlefield trigger effects applied during this action cannot be rolled back."）；无触发命中的移动撤销行为不变（位置/朝向/移动力/痕迹照旧回滚，既有 `RollbackMove_RestoresStartPositionAndMovePower` 与命令重放 `MoveTo_AppliesOnEnterBattleFieldTriggersAndReplays` 均通过）。不做 HP/怒气/buff/机关的部分逆放：`trigger.Consume` 不可逆、buff 实例含内部回合状态。② 行动致死：`ValidateActingUnit` 增加行动单位存活校验（`BattleEngine.cs`，"The acting unit has been defeated."），一处覆盖 MoveTo/CastSkill/UseItem/Rest/Wait/Guard/EndAction/SelectReaction/Retreat/InteractBattleObject；`BeginAction` 在 BeforeActionStart 钩子与 ActionStart 触发器后若当选单位死亡，经 `CollapseDefeatedActingUnit` 收束该行动（事件照记、终局即评估，死者不跑 AfterActionEnd 钩子/ActionEnd 触发器）；`MoveTo` 逐步应用 OnEnter 触发器途中行动者死亡则停止后续步触发器与 AfterMove 钩子并收束；`AdvanceUntilNextAction` 内部跳过死亡当选单位继续推进（终局已定则返回死亡单位交调用方收尾），`BattleCommandReplayRunner` 的命令重放因此保持一致；编排层 `BattleFlowOrchestrator.ContinueBattleFlowAsync` 对推进后无行动者/死亡行动者直接重入循环重评终局（一方全灭经既有 `BattleService.EvaluateCompletion` 存活回退正确收束），`HandlePlayerPostMoveAsync` 对移动途中死亡者回流程推进而非展示行动菜单。不引入自动复活。③ 战报回放：帧→状态算法从 Godot `BattleReportPanel` 抽出为 `Game.Application.BattleReplayStateRebuilder`（纯函数，无头可测）；面板 `SelectReplayFrame` 改为按 `InitialUnits + frames[0..index]` 确定性重建，替代"当前状态+单帧增量"——倒退恢复真值、重复选同一伤害帧不重复扣血、任意跳帧与播完重启幂等、换战报独立；状态维度如实限定为帧数据可表达的位置/朝向/HP/MP/存活（RageChanged/BuffApplied/BuffRemoved 帧无对应分支，不参与重建）；64 事件存储上限与 partial 诊断告警不变。相邻发现并修复：`BattleEnded` 事件帧 UnitId 为空（`BattleState.cs:264` 记 `string.Empty`），面板播放反馈对空 UnitId 直接跳过（此前选中该帧 `PlayFloatText` 抛 ArgumentException，属既有可达崩溃）。宿主隔离验证：`--dev-action=battle-report-replay-smoke`（`scripts/run-battle-report-replay-smoke.ps1`，临时 APPDATA + `IML_DEV_USER_ROOT`），信号级驱动 '<'/'>'/列表跳转/播完重启四入口断言面板状态与重建器一致；信号级驱动不等于真实点击目检。回归证据见 `docs/dev-logs/2026-11-battle-rollback-death-replay-hardening.md`。

> 2026-11-12 更新（施法/交互致死收束与死亡治疗守卫，审查残留小补丁）：上一条收口后审查证实三个同源残留，本条在同一收束模式下闭合，不改变引擎状态模型、不引入自动复活。① 施法途中死亡（CastSkill 目标循环）：`CastSkill` 目标循环内行动者死亡（典型：`after_damage_taken` 反应反杀，shipped `smoke-hex-pointy-demo.json` 的 `smoke_counter` 即此管线）即停止命中剩余目标——与 `MoveTo` 途中死亡停止后续步触发器同型；死者不再执行专属技能效果、攻击怒气、AfterSkillCast 钩子/链与 ActionEnd 阶段，经 `CollapseDefeatedActingUnit` 收束，命令照记（结果 Success，消息注明 defeat），命令重放保持一致。② 死亡治疗守卫：`ApplyHealing` 对死亡目标一律 no-op 返回 0（引擎无复活机制，`BattleUnit.IsAlive == Hp > 0`）——闭合"死者被自身 ActionEnd 治疗触发器复活"及任何治疗来源（触发器/钩子/反应/物品/休息）对死亡单位的效果；死亡单位的 MP 变化不在本条范围（不影响存活判定，未改）。③ 交互致死收束：`InteractBattleObject` 对象效果施加后若行动者死亡，无论 `ConsumeMainAction` 与否都经 `CollapseDefeatedActingUnit` 收束——修复"致死+不消耗主行动对象把 `CurrentAction` 永久卡在死者上"（该卡死在上条存活校验后从'死者可 EndAction 逃生'恶化为无法逃生；shipped data 当前无 battleObjects，属内容可达前修复）。既有保护保持：上条的入口存活校验、BeginAction/MoveTo 收束、回放确定性重建、移动撤销拒绝全部不变（全量 Battle 过滤套件 365/365 通过）。已知边界（如实声明，未声称修复）：UseItem/Rest 的行动前钩子若在物品/休息生效前杀死行动者，行动仍会完成且死者走 EndActionCore 的 ActionEnd 阶段——死亡不可逆由 ② 保证（治疗 no-op 不复活），死者行动结束阶段的其他效果语义与收束路径（Collapse 跳过 ActionEnd）不一致，留待后续按同一模式收口。回归证据见 `docs/dev-logs/2026-11-battle-midcast-death-and-heal-guard-hardening.md`。

> 2026-11-12 更新（UseItem/Rest 行动内死亡收口，审查后续收口①；②缓议）：闭合上一条声明的 UseItem/Rest 边界。① 行动内死亡统一收束：`Rest`（BeforeRest 钩子后）与 `UseItem`（BeforeItemUse 钩子后）行动者死亡时行动体整体不再执行（休息不掷回复、物品不使用——无 `Rested`/`ItemUsed`/`Healed` 事件），行动后阶段（AfterRest/AfterItemUse 钩子）致死时行动体已执行的部分照旧在案；两种情形都经新增 `CollapseDefeatedActingUnitWithCommand`（`BattleEngine.Actions.cs`）收束——死者不进入 ActionEnd 阶段，ActionEnd 触发器不再被死者"无效果消耗"（`trigger.Consume` 对齐，审查 S7 点名的细节）、怒气/计量条效果不再施加于死者；结果 Success、命令照记（保持"成功结果=一条命令轨迹"的重放不变量），消息注明 defeat。② 物品保留门控：`BattleItemUseService.Use` 只在结果含 `ItemUsed` 事件时扣除背包（`src/Game.Application/BattleItemUseService.cs`）——行动前钩子致死的收束结果同样 Success 但物品未使用，不扣；物品真实使用（含行动后致死）照常扣除。③ 审查后续收口②（施法 MP 消耗的 `ResourceChanged(Mp)` 帧参与回放重建）**缓议未实施**：MP 消耗增量根本不入会话摘要——`BattleSessionSummaryBuilder.ToHistoryEventTrace`（`BattleSessionSummaryBuilder.cs:71-83`）只落 `Damage`/`Rest?.Hp`/`Rest?.Mp` 三类数值，`battleEvent.Resource` 被丢弃，回放帧 `Amount=null`（`BattleReplayPlaybackService.ResolveEventAmount`），且 `BattleHistoryEventTrace` 无 Resource 字段并有非负校验（`BattleHistoryState.cs:435-446`）——闭合必须扩持久化战报/回放格式或按内容伪造历史，均违反现行约束（"不扩新回放格式""只使用现有帧和初态，不伪造未记录历史"）；审查自评其为展示层口径、非行为缺陷，故按约束如实缓议并在此记录证据。既有保护全部保持（全 Battle 过滤套件 369/369）。回归证据见 `docs/dev-logs/2026-11-battle-inaction-death-collapse-and-mp-replay-boundary.md`。

> 2026-11-12 更新（死者资源效果守卫与致死触发器中断，审查"后续统一收口"）：闭合上条审查声明的两个剩余边缘，完成死亡处理契约的统一收口，不改变引擎状态模型、不引入自动复活。① 死者不受资源效果：`ChangeRage`/`SetRage`/`ChangeMp` 顶部死亡守卫 no-op 返回 0（`src/Game.Core/Battle/Engine/BattleEngine.Resources.cs`，与既有 `ApplyHealing` 死亡守卫同型）——效果列表内"先杀伤后施加怒气/MP"不再落到尸体且不产生事件；`SetActionGaugeBattleEffectDefinition` 的两处施加点（`BattleEngine.Effects.cs` 效果路径与 `BattleHookExecutor.cs` 钩子路径）同样对死者 no-op——死者计量条不被技能/触发器/钩子效果列表改写。② 致死触发器中断同位置后续触发器：`ApplyBattleFieldTriggers`（`BattleEngine.Effects.cs`）每个触发器结算后若来源已死亡即 break——同位置/同时机的后续触发器不再被触发与消耗（`trigger.Consume` 与 `BattleFieldTriggered` 事件都不再发生），与 `MoveTo` 步进中断、`CollapseDefeatedActingUnit` 收束同型。死亡契约最终状态：死者不能行动（入口存活校验）、不能被复活（治疗守卫）、不受资源/计量条效果（本条）、不触发/消耗后续机关（本条）、所有行动路径 Collapse 收束且命令照记（重放一致）；跨路径残余（同效果列表内先杀伤后对尸体施加 buff 类效果）为展示层口径，不在本条范围。既有保护全部保持（全 Battle 过滤套件 373/373；探针 41 项断言含前四批全部回归段）。回归证据见 `docs/dev-logs/2026-11-battle-corpse-resource-guard-and-trigger-loop-break.md`。

> 2026-11-14 更新（战斗取消/异常清理旧活动与令牌；宿主战棋验收 harness；技能 affix 空 skillId self 作用域）：闭合宿主战棋有限验收（`--dev-action=battle-host-acceptance`，`scripts/run-battle-host-acceptance.ps1`）复现的取消清理缺陷，并闭合验收过程中在真实生产路径复现的 affix 快照崩溃。① 取消收口：`BattleScreen.AwaitBattleOutcomeAsync` 的取消注册回调与 `_ExitTree` 现在都会把仍在 Running/Paused 的 `BattleGameplayActivity` 经 `Cancel()` 收进 Cancelled 终态（`BattleScreen.CancelRunningBattleActivity`；取消不触发结算、不写历史/战报/结算日志，与正常完成区分）——此前取消只 TrySetCanceled 等待任务并释放屏幕，活动永久滞留 Running 态、令牌持续有效（宿主验收 B 阶段先红复现：activity.Phase got Running）；活动已 Completed/Failed/未创建时不做任何转换（正常结算路径 `_ExitTree` 无副作用）。② 自动推进终态守卫：`BattleFlowOrchestrator.ContinueBattleFlowAsync` 循环顶部新增 `_activity.CanAcceptCommands` 守卫——活动已取消/失败/完成（宿主取消战斗等待、异常清理）时停止自动推进并直接返回，不把命令继续发进终态活动、不触发任何结算；在途自动回合的后续分发按既有生命周期契约收到 `gameplay_activity_not_accepting_commands` 结构化拒绝。引擎侧 AI 连续推进的步数上限仍由战斗完成定义的 `MaxActionCount`（引擎 timeout 结局）承担，宿主不新增预算守卫。③ 技能 affix 空 skillId self 作用域：技能自带 affix 中 skill-scoped 效果（`SkillBonusModifierAffix`/`LegendSkillChanceModifierAffix`）的 `SkillId` 为空表示作用于该技能自身（shipped `data/internal-skills.json` 既有显式自引用约定如 纯阳无极功→纯阳无极功，也有遗留空引用条目如 玄岳心法 minimumLevel 14）——`AffixResolver.ResolveSkillAffixes` 新增拥有者技能 id 参数并在解析期补全空引用（`AffixResolver.cs`，两处调用点 `CharacterInstance.CollectActiveAffixes` 传入 `skill.Definition.Id`）；此前空键原样进入 `SnapshotBuilder` 的桶字典（不接受 null 键），`RebuildSnapshot`（含生产 `PartyService.Join`→`CreateInitialCharacter`→`LevelUpAllSkillsMaxLevel` 路径）抛 ArgumentNullException——宿主验收 D 阶段 party fixture 一手复现（run8 exit 1，栈 `SnapshotBuilder.cs:96`←`:29`）后收口，正式资源（data）未改；`CharacterTests` 新增 `RebuildSnapshot_ResolvesNullSkillIdScopeToOwningSkill` 与 `ResolveSkillAffixes_KeepsExplicitSkillIdAndFillsOnlyNullScope` 两用例回归锁定。宿主验收覆盖（同批次 `BattleHostAcceptanceDevAction.cs`，信号级驱动生产 handler，非真实鼠标）：A 阶段真实 `InputEventMouseButton`→`BattleBoardView._GuiInput`→六边形多边形命中坐标转换（六边形内部偏移点解析到目标格、棋盘外点零 CellPressed 负例）+ 技能预览→提交两段式（预览不改引擎状态、取消清空预览与选中、提交格恒等于预览格）+ 物品面板两段式（真实战斗物品面板、经生产 UseItem 命令恰好扣一件背包）；A4/B/C 三种终局（投降 lose / 取消 Cancelled / 引擎步数上限 timeout）均经生产结算路径恰好一次（history+1、ledger 单条 completed、取消零结算）；D 阶段生产入口闭环——D1 经 `UIRoot.ShowCombatantSelectPanelAsync`（地图/剧情 battle 动作同入口）驱动真实出战面板（必选预选、禁选卡片 Disabled+OnPressed 双守卫拒绝、唯一部署槽位上限拒绝、确认返回恰为必选英雄、面板释放），D2 经生产地图入口（`World.ShowMap`）确认地图在场后走 `UIRoot.ShowBattleScreenForOutcomeAsync` 模态战斗，真实投降→生产结算→面板确认→outcome 返回调用方，断言模态层清空、世界地图场景存活且战后可经生产 `RefreshCurrentMap` 重建（map/剧情 battle 动作返回世界契约的宿主级证据）。E 阶段经生产 `BattleEncounterFlowService.RunProjectedBattleAndHandleActionAsync`（`GodotActionResultHandler.OpenBattleAsync:281-285` 同入口，battleHost=UIRoot、结果宿主为生产同缝隙记录适配器——镜像 `ActionResultHostAdapter`，只记录不执行续接）驱动完整分发链：部署服务 → 真实出战面板（smoke_hex_pointy_demo allowSelection）→ 模态战斗 → 生产结算 → `ApplyWriteback`——写回追加 completion + encounter_projection 两条历史（`RecordProjection` 为既定独立条目，按 kind 断言）并写遭遇 journal log，无 flow 的遭遇不产生续接 `ActionResult`（记录宿主收到 0 条）；【部署→战斗屏分发链】与【投影写回→结果宿主交接】升级为宿主级实测，终 73/73 检查全绿。隔离约束同 replay smoke（临时 APPDATA/XDG_DATA_HOME/IML_DEV_USER_ROOT，user:// marker 校验）。回归证据见 `docs/dev-logs/2026-11-battle-host-acceptance-cancellation-cleanup.md`。

### 3.5 Progression 状态

【代码确认】角色/技能成长状态在 `GameState.Party`（`Party/CharacterInstance`，`src/Game.Core/Model/Party.cs`、`Model/Character/CharacterInstance.cs`）与 `GameState.Skills/SkillMastery/LifeOrigin/Cultivation`（Core Model + `RunFeatureStatesRecord` 归组保存，`src/Game.Core/Persistence/RunFeatureStatesRecord.cs`，649 行聚合 17 个 feature record）。修改入口为 `CharacterService/SkillService/SkillMasteryService/LifeOriginService/CultivationService`（ProgressionModule 装配，§2.2）与 `ItemUseService`。【运行确认】相关测试（CharacterTests、SkillMasteryServiceTests、CultivationServiceTests、LifeOriginServiceTests 等）通过（§5）。

### 3.6 GameProfile（跨周目全局档案）

【代码确认】`GameProfile` 持有 Titles / UnlockedAchievementIds / DeathCount / KillCount（`src/Game.Core/Model/GameProfile.cs:6-72`），不属于任何 SaveGame 槽位（`SaveGame` 参数表无 profile 字段）。生命周期：

- 创建：GameSession 构造 `Profile = initialProfile ?? new GameProfile()`（`GameSession.cs:36`）。
- 恢复：`ProfileService.LoadProfile` → `GameSession.ReplaceProfile` + `ProfileLoadedEvent`（`src/Game.Application/ProfileService.cs:26-34`）；Godot 启动时 `PreviewGameBootstrap.LoadPersistentProfile`（`src/Game.Godot/Bootstrap/PreviewGameBootstrap.cs:173-177`）。
- 落盘：`LocalProfileStore` 写 `user://saves/profile.json`（`src/Game.Godot/Persistence/LocalProfileStore.cs:12-37`）；触发点是显式流程 `Game.PersistProfile()`（`src/Game.Godot/Bootstrap/Game.cs`）——保存槽写入、自动存档（`MapScreen.AutoSaveIfEnabled`）、返回主菜单（`GameFlow.ReturnToMainMenu`）、重开新局（`GameFlow.StartNewGameAsync`）、新周目（`GameFlow.StartNextRoundAsync`，与重开对称先落盘再替换运行状态）。用户可达的退出（Game Over 退出按钮、OS 窗口关闭 `UIRoot._Notification` WMCloseRequest、战斗验收截图结束）统一经唯一退出协调入口 `GameFlow.ExitApplication` / `TryPersistProfileForExit`（`src/Game.Godot/Bootstrap/GameFlow.cs`）：先落盘全局 profile，失败必须可见（错误日志 + `UIRoot.ShowSuggestion`）并取消退出，禁止假成功退出；`UIRoot.AutoAcceptQuit=false` 使窗口关闭可被取消。**不是**存档槽写入动作本身（`LocalSaveStore.SaveCurrentSession` 只写存档 envelope，`LocalSaveStore.cs:36-55`）；`UIRoot` 不再订阅 `ProfileChangedEvent` 写盘。带 `--dev-action=` 的启动另受 `PreviewGameBootstrap.EnsureIsolatedUserRootForDevAction` 启动前校验约束（`IML_DEV_USER_ROOT` 隔离临时根，见 architecture-guards.md H8）。
- 修改入口：`ProfileService.UnlockAchievement/AddDeaths/AddKills`（`ProfileService.cs:36-61`）；另有 `AchievementService.cs:19` 直接调 `_session.Profile.UnlockAchievement`——Profile 状态存在两个应用层修改入口。

【结构推断】读档替换 `GameState` 但不替换 `GameProfile`（`SaveGameService.LoadSave` 只调 `ReplaceState`）；若存档/档案在不同槽位间迁移，`ProfileChangedEvent` 是否会被正确触发以持久化档案，取决于事件流，属于【待实测】。

### 3.7 Online 状态

【代码确认】三处归属：

- `OnlineIdentityState`（guest ID）：GameSession 属性（`GameSession.cs:39,140`），创建于 Godot 启动 `LocalOnlineIdentityStore.LoadOrCreate`（`PreviewGameBootstrap.cs:119-120`），可经 `ReplaceOnlineIdentity` 替换（`GameSession.cs:239-243`）；**不在 SaveGame 中**，由 Godot 侧独立文件持久化。
- `GameState.OnlineQuests / OnlineRewards / OnlineBattleReports`：随存档槽保存（`SaveGame.cs:35-36,40`）。写入点：`OnlineQuestService`（`src/Game.Application/Online/OnlineQuestService.cs:70`）、`OnlineRewardService`（`src/Game.Application/Online/OnlineRewardService.cs:99`，带可注入 `_clock`，默认 `DateTimeOffset.UtcNow`）、`OnlineBattleReportQueueService`（`src/Game.Application/Online/OnlineBattleReportQueueService.cs:138-163`）。
- 在线平台连接：`OnlinePlatformService` 包装 `IOnlineService`（Null 或 `HttpOnlineService`），由 Godot 设置驱动（`PreviewGameBootstrap.cs:103-143`）。

【代码确认】`GmtoolTaskClient`（`src/Game.Infrastructure/Online/GmtoolTaskClient.cs`）在全部 `src/` 中无任何消费者（`findstr /s /m /c:"GmtoolTaskClient" src/*.cs` 仅命中定义文件本身），也没有测试。这与 [../online-architecture-target.md](../online-architecture-target.md) §8"gmtool 任务 adapter 完整接线"列为未完成一致。

### 3.8 重复持有事实的风险清单

| # | 现象 | 证据 | 类别 |
|---|---|---|---|
| 1 | 世界观事实双落地：`Adventure.WorldviewId` + `Story.Variables` 的世界观变量/flag | `WorldviewService.cs:42,82-88`、`AdventureState.cs:15` | 结构推断 |
| 2 | `GameProfile` 有两个解锁入口（ProfileService 与 AchievementService） | `ProfileService.cs:36-47`、`AchievementService.cs:19` | 代码确认 |
| 3 | 静态 `Game` 把约 45 个成员再暴露一次，同一会话有两个公开面 | `Game.cs:27-114` | 代码确认 |
| 4 | 三个模块 context 与 `GameSession.State` 持同一 `GameState` 引用（设计如此，读档时同步替换） | `GameSession.cs:227-235`；`FrameworkStateBoundaryTests.cs:45-56` | 代码确认（已测试） |
| 5 | `GameActionContext` 三个端口由同一个总仓储对象充当 | `WorldModuleAssembler.cs:36-40` | 代码确认 |
| 6 | `GameState` 旧平铺属性转发 `WorldRuntimeState`——这是单存储而非重复持有，但需要转发纪律 | `GameState.cs:36-58` | 代码确认（已测试） |

## 4. 基线四：内容入口图

### 4.1 权威来源

【代码确认】正式内容权威目录是仓库根 `data/`（`.gitmodules:12-14` 声明为子模块 jyxr-data）：

- Godot 运行时从 `res://data` 读取：`PreviewGameBootstrap.DataDirectoryPath = "res://data"`（`src/Game.Godot/Bootstrap/PreviewGameBootstrap.cs:20`），经 `GodotContentPackageLoader` 组装 `ContentPackage`，再交给 `JsonContentLoader.LoadFromPackage`（`PreviewGameBootstrap.cs:48-52`）。
- Headless 与测试从文件系统 `data/` 读取：Headless 默认 `--data data`（`src/Game.Headless/Program.cs:1103`）；`test/Game.Tests.csproj:38-41` 把 `data/**/*.json` 与 `src/Game.Content/SampleData/**/*.json` 拷入测试输出目录。
- `game-config.json` 不在 ContentPackage 内：Godot 经 `GodotContentPackageLoader.ReadText` 单独读（`PreviewGameBootstrap.cs:73-89`）；Headless 同样单独读（`Program.cs:283-284`）。

【代码确认】加载管线（Game.Content）：

```text
文件/目录 → ContentPackage（JsonContentLoader.LoadFromFile/LoadFromDirectory/LoadFromPackage，
           src/Game.Content/Loading/JsonContentLoader.cs:9-41）
       → BuildRepository（JsonContentLoader.Build.cs:25-109：索引 definition、
         BuildStorySegments 跨 program 去重 story segment、ResolveAffixes、
         ResolveBattleEffects、definition.Resolve、Cultivation/Worldview 子仓储）
       → ValidateRepository → InMemoryContentRepository
```

- 遗留规范化：`wuxue = -1 → 9999`（`JsonContentLoader.Build.cs:23,260-278`）。
- story segment 跨文档重复即失败（`JsonContentLoader.Build.cs:280-304`）。

### 4.2 内容文件清单与加载入口

【代码确认】`JsonContentLoader.Directory.cs:23-72` 声明全部内容文件/目录：`battles(.json+battles/)`、`battle-encounters(.json+目录)`、`battle-ai-profiles.json`、`characters.json`、`external-skills.json`、`game-tips.json`、`grow-templates.json`、`internal-skills.json`、`legend-skills.json`、`maps.json`、`mud-rooms.json`、`world-npc-battles.json`、`world-npc-encounter-rules.json`、`world/zones.json`、`world/npcs.json`、`world-triggers.json`、`world/events.json`、`resources(.json+目录)`、`sects.json`、`shops.json`、`special-skills.json`、`story-beats.json`+`story-arcs/`、`endings(.json+目录)`、`items(.json+目录)`、`equipment-random-affixes.json`、`event-effect-profiles.json`、`buffs.json`、`talents.json`、`life-origin-talents.json`、`towers.json`、`cultivation-paths.json`、`cultivation-realms.json`、`alchemy-recipes.json`、`activities.json`、`artifacts.json`、`mounts.json`、`companions.json`、`world-bosses.json`、`quests.json`、`formations.json`、`dungeons.json`、`worldview.json`。

【运行确认】当前 `data/` 实际有 89 个 JSON（`dir /s /b data\*.json | find /c ".json"`）；Headless 完整加载结果：characters 49、items 36、shops 10、battles 21、battle-encounters 21、story segments 121、mud rooms 41、worldview `western_divine_demon`、framework readiness 32/32 通过、battle result projection issue 0、world projection 43 locations。

### 4.3 canonical story 文档

【代码确认】`data/story/**/*.story.json` 全部经 `StoryContentDocumentLoader.AddToPackage`（`src/Game.Content/Loading/StoryContentDocumentLoader.cs:28-51`）：

- 用 `StoryDsl.StoryCompiler` 编译（`StoryDsl.Runtime`），编译选项 `ValidateJumpTargets=false`、允许根扩展 `beats/quests/mapEntries`（12-26 行）。
- canonical 文档可拥有 beats、quests、mapEntries；`ValidateOwnedContent` 强制"beat 引用同文档 segment、segment 必须执行 complete_beat、quest 必须同文档、map entry 目标必须是被拥有的 segment"（53-92 行）；map entry 注入 `maps` 的 location events（125-170 行）。
- 当前 story 文件分布：`data/story/zhaoye/`（c01–c05 共 5 个）、`data/story/western/`（c01-workbench 1 个）、`data/story/zyty-guihe.story.json`（story 根）、`data/story/taiping/` 与 `data/story/generated/`、`data/story-arcs/` 为空目录。

### 4.4 TSV 源表与生成内容

【代码确认】TSV 源表目前只有 1 个：`data-src/story-segments/table-smoke.tsv`（列：segmentId/stepId/parentId/kind/speaker/text/name/args/target/encounterId/outcome/when）。

【代码确认】生成链路是 PowerShell 工具，不在运行时：`tools/Build-StoryBeatsFromTsv.ps1`、`tools/Build-StoryScriptsFromTsv.ps1`（生成 `data/story/generated/*.story.json`）、`tools/Check-GeneratedStoryContent.ps1`（新鲜度检查）。[../content-authoring-pipeline.md](../content-authoring-pipeline.md) §36-40、§55-62 与此一致。

【代码确认】当前 `data/story/generated/` 为空 → 当前没有由 TSV 生成的运行时内容；`data/story/generated` 缺失对应 TSV 的生成物这一风险目前不成立，但机制仍在。

### 4.5 Godot 专属的并行数据入口

【代码确认】两类数据绕过 `JsonContentLoader` 直接从 `res://` 读取：

| 数据 | 入口 | 说明 |
|---|---|---|
| `data/visual-theme.json` | `src/Game.Godot/Assets/VisualThemeCatalog.cs:13` | 视觉主题，不进内容仓储 |
| `assets/art/zhaoye/manifest.json` | `src/Game.Godot/Assets/AssetCatalog.cs:16`（307,593 字节） | 美术语义 ID 目录；候选区 `assets/art/generated/` 存在 |

【结构推断】`data/visual-theme.json` 物理上放在正式内容目录内、却走 Godot 专属加载路径，意味着"data/ 是内容权威目录"与"所有内容经 JsonContentLoader"两条陈述之间有一个已知例外。

### 4.6 内容入口的重复持有事实与 legacy/生成物风险

【代码确认】**Godot 与 Content 两份文件清单**：`src/Game.Godot/Content/GodotContentPackageLoader.cs:27-76` 逐条重复了 `src/Game.Content/Loading/JsonContentLoader.Directory.cs:23-72` 的 45+ 个文件/目录常量与装载顺序。新增一个内容文件需要同时改两处，否则 Godot 与 Headless/测试装载结果不一致。这是内容入口图上最大的重复事实。
  > 2026-11-06 更新（roadmap Step 5）：已解决。清单收敛为 Content 层单一事实源（`ContentPackageLayout`/`ContentPackageReader`），`JsonContentLoader` 与 `GodotContentPackageLoader`（现为实现 `IContentSource` 原语的 `GodotContentSource`）共用同一清单与装载逻辑；并引入包身份 `ContentPackageIdentity`（GameId/包版本/内容 schema 版本/依赖，可选 `content-package.json` 声明，缺失时用代码声明的当前身份）与来源诊断（`ContentPackage.LoadedSources`）。错误游戏包（GameId 不匹配 / schema 过高）在 `JsonContentLoader.LoadFromPackage` 被结构化拒绝。
  > 2026-11-08 更新：`ContentPackage` 改为非 sealed，第二包条目移出共享容器；`CardDuelContentPackage : ContentPackage` 承载 `Deck`，`ContentPackageReader.Read<T>(source, entries, package)` 支持独立包容器。`CardDuelGamePackage.LoadContent`/`CreateActivity` 现在校验自身 `content-package.json` 的 GameId/schema 与牌组（≥4 张、1..13）；牌库不足时 `CardDuelActivity` 返回 `card_duel_deck_exhausted` 结构化拒绝且不改局面，`RestoreDuel` 使用跨会话唯一 id。真实 CLI 入口 `--game cardduel`。

【代码确认】仓库根的 legacy/生成物残留（`dir` 实测）：

- 备份目录：`data_backup_jinyong_20260814_103837/`、`data_backup_prerestore_20260814_131700/`、`data_backup_whitelist_20260814_121544/`。
- 清理脚本与清单：`jinyong_remove_dryrun.ps1`、`jinyong_remove_exec.ps1`、`keep_*.txt`（11 个）、`tools/JinyongRemover/`、`tools/WhitelistRemover/`、`tools/ClosureCompleter/`、`tools/IterativeRemover/`、`tools/KeepListAnalyzer/`、`tools/RestoreTemplates.ps1` 等。
- 过期工程文件：`engine-free-rpg.csproj.old`、`.old.1`、`.old.2`。
- 空的 legacy 子模块目录：`jyx-legacy-data/`、`jyx-legacy-dll/`（`.gitmodules` 声明但未检出）。
- 产物二进制与数据库：`gmtool/gmtool/` 内含 `gmtool.exe`、`server.exe`、`gmtool.db`(-shm/-wal)、`docker-compose.yml`、完整 Go 工程（`cmd/`、`internal/`、`migrations/`、`web/` 等）；`server/` 含 `cmd/`、`internal/`、`configs/`、`go.mod`。
- 内容本体已迁移：当前活跃世界观为 `western_divine_demon`（`data/game-config.json:2`），Headless 读到 49 角色/121 story segment，旧金庸内容已被移除（【运行确认】`--party 主角,阿青,华山郭襄` 报 `KeyNotFoundException: 阿青`）。

【结构推断】风险：数据清理产物与备份目录仍在仓库根，容易被误当权威源；`data/` 是子模块，其提交状态在本次环境无法核对（git 不可用）。

## 5. 基线五：测试矩阵

### 5.1 测试项目与规模

【运行确认·历史时点】2026-11-06 Step 1 时 `dotnet build engine-free-rpg.sln` 成功后执行 `dotnet test engine-free-rpg.sln --no-build --nologo`，结果全部通过（下表为当时快照；截至 2026-11-07 宿主构建为 BLOCKED，当前计数见下方注记与 §7 第 8、11 条）：

| 测试项目 | 测试文件数 | 测试结果 |
|---|---|---|
| Game.Tests（xunit） | 69 个 `.cs`（含工厂/LegacyStoryFixtures；【时点注记】69 为 Step 1 调查快照的历史值，按当时记录保留，当前文件数以源码为准） | **665 通过 / 0 失败 / 0 跳过** |
| StoryDsl.Runtime.Tests | 2 个（StoryCompilerTests、StoryRunnerTests） | **9 通过 / 0 失败** |
| StoryDsl.DetectiveConsumer.Tests | 1 个（DetectiveStoryConsumerTests） | **2 通过 / 0 失败** |
| 合计 | — | **676 通过 / 0 失败 / 0 跳过** |

> 【时点注记】上表 665/9/2/676 为 2026-11-06 Step 1 调查时点的基线快照值，按当时记录保留，不代表当前。截至 2026-11-07 当前：Game.Tests 共 785 个用例，排除唯一宿主程序集探针 `ArchitectureGuardNegativeTests.AssemblyGuard_DetectsGodotReferenceInHostBinary` 后 784/784 通过；架构守卫排除同一探针后 34/34 通过；StoryDsl.Runtime.Tests 9/9、DetectiveConsumer.Tests 2/2 通过；可执行通过合计 795/795（784+9+2）。完整宿主/Godot readiness 因 5 个 CS1503 为 **BLOCKED**。

### 5.2 Game.Tests 覆盖面（按测试文件名归域）

【代码确认】`test/Game.Tests/` 实际覆盖（文件名清单实测）：

- 角色/成长：`CharacterTests`、`CharacterTalentTests`、`CharacterAppearanceTests`、`SkillMasteryServiceTests`、`CultivationServiceTests`、`LifeOriginServiceTests`、`StatCatalogTests`、`DeathPenaltyServiceTests`。
- 背包/经济/商店：`InventoryTests`、`ItemUseServiceTests`、`ShopServiceTests`。
- 队伍/存档/流程：`PartyTests`、`SaveGameTests`、`SaveGameServiceTests`、`SessionFlowServiceTests`、`GameProfileTests`、`SessionEventsTests`。
- 战斗：`BattleEngineTests`、`BattleAiTests`、`BattleRuleTests`、`BattleGridTopologyTests`、`BattleServiceTopologyTests`、`BattleCompletionTests`、`BattleHistoryTests`、`BattleReplayPlaybackServiceTests`、`BattleReportServiceTests`、`BattleItemUseServiceTests`、`OrdinaryBattleVictorySettlementCalculatorTests`、`BattleEncounterDeploymentServiceTests`、`BattleEncounterFlowServiceTests`、`BattleEncounterResultPreviewServiceTests`、`BattleEncounterResultProjectionServiceTests`。
- 世界/剧情：`MapServiceTests`、`MudCommandServiceTests`、`GameActionDispatcherTests`、`GameplayLoopServiceTests`、`EventEngineServiceTests`、`WorldDataContentTests`、`WorldLocationProjectionServiceTests`、`WorldInteractionContentDiagnosticServiceTests`、`StoryServiceTests`、`StoryBinderTests`、`StoryPredicateTests`、`StoryCommandLineServiceTests`、`StoryContentDocumentLoaderTests`、`StoryPresentationServiceTests`、`StoryInvocationAuditServiceTests`、`FavorabilityStoryTests`、`RomanceStoryTests`、`WorldviewServiceTests`。
- 架构/框架级：`FrameworkStateBoundaryTests`（WorldRuntimeState 所有权、世界状态 round-trip、ReplaceState 同步、旧版本存档拒绝）、`GameFrameworkReadinessServiceTests`、`HeadlessSmokeConfigTests`、`ContentAndReplayTests`、`DiagnosticLoggerTests`、`ClockFormatterTests`、各 Formatter 测试。
- 在线：`HttpOnlineServiceTests`（用 `FakeHttpMessageHandler` 注入响应，`HttpOnlineServiceTests.cs:737-738`，不触网）、`OnlinePlatformServiceTests`、`OnlineRewardServiceTests`、`OnlineBattleReportQueueServiceTests`、`OnlineBattleReportPayloadTests`、`OnlineFrameworkServiceTests`。

### 5.3 能证明什么 / 不能证明什么

| 层级 | 已有证据能证明 | 不能证明 |
|---|---|---|
| Core 规则（无 Godot） | 角色、技能、战斗内核、伤害、存档 record 的纯规则与不变量（665 为 2026-11-06 Step 1 基线快照的历史值；截至 2026-11-07 当前 Game.Tests 共 785 个用例，排除 1 个宿主程序集探针后 784/784 通过） | 跨模块真实装配顺序之外的组合行为 |
| Content | canonical story 文档编译与所有权校验（StoryContentDocumentLoaderTests）、world 数据校验（WorldDataContentTests）、重复 segment 拒绝 | 真实 `data/` 的新鲜度——测试拷贝的是构建时快照（`Game.Tests.csproj:38-41`），`data/` 更新需重新构建 |
| Application | 会话/服务用例、存档 Create/Restore round-trip、模块 context 状态替换、在线服务对 fake HTTP 响应的行为 | 真实网络行为、gmtool JWT 协议（`GmtoolTaskClient` 无测试也无消费者） |
| Headless | 【运行确认】内容装载校验、smoke 场景（story/shop/itemUse/battle/projection/topology）、framework readiness 32/32、`saveVersion 43`（历史值；截至 2026-11-06 当前为 44） | Godot 实机表现、导出包内 `res://` 路径行为（需 Godot 编辑器/导出模板） |
  > 2026-11-06 更新（roadmap Step 10 第二宿主验证）：Headless smoke 新增 `cardDuel` 玩法 contract 场景（start→dispatch→快照随 save/load round-trip→恢复断言，真实 data/ 包输出 cardDuelPhase=Running/PlayerHandCount=4/RestoredHandCount=4）；无 Godot 环境的完整验证矩阵 = 全量测试套件 + Headless 真实包 smoke（内容 84 来源/规则 smoke/readiness/saveVersion 44）。【历史时点】本步时点为 Game.Tests 759 + StoryDsl 9+2 = 770 例（测试程序集无 GodotSharp 引用）；2026-11-06 独立审查以同一命令复核实测 Game.Tests 765 + StoryDsl 9+2 = 776 例。截至 2026-11-07 当前为 Game.Tests 784（排除唯一宿主程序集探针）+ StoryDsl 9+2 = 795 例通过。
  > 【历史运行快照】上条更新中的 cardDuel 输出（PlayerHandCount=4/RestoredHandCount=4；Step 10 旧随机牌组时点的手牌/牌库/事件数为 4/46/6/4）为历史运行结果，按当时记录保留；截至 2026-11-06，Step 11 确定性牌组后当前输出为 Running、玩家手牌 3、牌库 15、事件 5、恢复手牌 3。
| Godot 宿主 | 无自动化测试 | 全部：UI 面板、`GodotContentPackageLoader`（无直接测试，仅被 Headless 之外的运行路径覆盖）、资源加载、音频、存档面板交互 |
| 跨宿主一致性 | 无 | Godot 与 Headless/测试装载同一 `data/` 的结果一致性（依赖两份手工同步的文件清单，见 §4.6） |

### 5.4 测试缺口

【结构推断】以下缺口以"测试项目/文件不存在"为依据（`dir`/`findstr` 实测）：

1. **没有架构守卫测试**：不存在 Architecture.Tests 或按项目划分的禁止依赖测试（roadmap Step 2 的目标）。当前"Core/Application 无 Godot 字符串"是本次人工 findstr 结论，没有失败测试保护。
   > 2026-11-06 更新：Step 2 已补齐。守卫位于 `test/Game.Tests/Architecture/`，规则清单见 [architecture-guards.md](architecture-guards.md)；`src/Game.Godot` 的两处存量越权写状态（`ActivityPanel` 直接重置活动状态、`DevTestScene` 直接 `SetBattleHistory`）已收敛到 `ActivityService.EnsurePeriodReset` 与 `BattleHistoryService.ReplaceEntry`。后续严格化批次进一步把活动周期重置从 `ActivityPanel.Refresh` 移到 `SessionFlowService.InitializeRuntimeState()`，规则组 H4 守住 UI 不再执行该写入。
2. **无 Godot 宿主测试**：没有任何测试项目引用 `engine-free-rpg.csproj`；`Game.Godot` 122 个文件零测试覆盖。
3. **`GmtoolTaskClient` 无测试、无接线**（§3.7）。
4. **Godot 内容清单无防漂移测试**：`GodotContentPackageLoader` 与 `JsonContentLoader.Directory` 的文件清单一致性没有自动检查（手工对比本次一致）。
5. **档案（GameProfile）持久化**：`GameProfileTests` 覆盖状态行为；profile 落盘/读回由 Godot 侧 `LocalProfileStore` 完成，无测试。
6. 【待实测】测试对真实 `data/` 的依赖程度：`Game.Tests` 拷贝 `data/**/*.json` 进输出目录，若测试同时使用 SampleData 与正式 data，其确定性受 `data/` 内容变化影响，需要在 Step 2 明确隔离策略。

## 6. 文档与代码差异清单

以下差异均【代码确认】或【运行确认】；只记录，不修改文档或代码。

| # | 文档声明 | 代码事实 | 出处 |
|---|---|---|---|
| 1 | `AGENTS.md:111`："SaveGame.CurrentVersion 当前为 39" | `SaveGame.CurrentVersion = 43`（`SaveGame.cs:48-49`）；Headless 输出 `saveVersion: 43`（【历史时点】43 为截至该记录时的历史值；截至 2026-11-06 当前 SaveGame.CurrentVersion 与 Headless saveVersion 均为 44） | 差异 |
| 2 | `AGENTS.md:122-139`：GameSession 持有 15 个服务 | 构造函数装配 60+ 服务、公开 75 个服务/context 属性（`GameSession.cs:9-135,137-225`）（【时点注记】75 为 Step 1 调查快照的历史值；截至 2026-11-06 当前反射守卫基线为 90 个公开属性、3 个公开方法，当前 context 属性为 4 个；服务属性分类口径未在本基线中统一） | 差异（文档严重滞后） |
| 3 | `AGENTS.md:140-158`：`Game` 转发 18 个成员 | `Game.cs:27-114` 转发 `Session/State/Profile/OnlineIdentity/ContentRepository/Logger/Config/Settings` + 约 40 个服务属性 | 差异 |
| 4 | `AGENTS.md:170`："Game.Content.csproj 通过链接根目录 data/**/*.json 把正式内容拷贝到输出目录" | 当前 `src/Game.Content/Game.Content.csproj` 无任何 data 链接项；实际由 `test/Game.Tests.csproj:38-41` 拷贝 data 到测试输出 | 差异 |
| 5 | `AGENTS.md:163,602-604`：PreviewGameBootstrap 默认初始队伍 `主角/阿青/华山郭襄` | `阿青` 不在当前 `data/` 角色表中（【运行确认】Headless `--party 主角,阿青,华山郭襄` 抛 KeyNotFoundException）；`game-config.json` 的实际初始队伍可运行 | 差异 |
| 6 | `AGENTS.md:475-491`：SessionEvents 列出 18 个事件 | `src/Game.Application/SessionEvents/SessionEvents.cs:110-167` 定义 22 个事件 record（多出 RomanceChanged、LifeOriginChanged、BattleHistoryChanged、OnlineBattleReportQueueChanged、OnlineRewardClaimed、DeathPenaltyApplied、WeaknessStateApplied 等） | 差异 |
| 7 | `CLAUDE.md:121`："Current save format version: check TODO.md" | `TODO.md:9` 只记录"不兼容旧版本、直接提升版本"策略，未写当前版本号；版本号只在代码 `SaveGame.cs:49` | 差异（文档互相指空） |
| 8 | `docs/game-framework-overview.md:373-376`："WorldState 归组"仍在推进 | `WorldRuntimeState` 已落地并成为 canonical owner（`WorldRuntimeState.cs:3-29`；测试断言引用同一性） | 一致（文档滞后于进度） |
| 9 | [../architecture-boundaries-and-migration.md](../architecture-boundaries-and-migration.md) §10：Battle/World 代表服务改用模块 context | 属实但覆盖面小：14 个 Battle 服务中 1 个、World 10 成员中 1 个使用 context，其余仍收完整 `GameSession`（§2.2） | 部分一致 |
| 10 | [../online-architecture-target.md](../online-architecture-target.md) §3：`server/` 是轻量在线服务 | `server/` 有 Go 工程（`cmd/`、`internal/`、`configs/`），本次未运行验证其 API | 【文档声明】未验证 |
| 11 | [../online-architecture-target.md](../online-architecture-target.md) §3：gmtool 承载 JWT 账号/活动任务 | `gmtool/gmtool/` Go 工程与 SQLite DB 存在；其 4 条任务 API 路由（activities/tasks 等）本次未实测 | 【文档声明】未验证 |
| 12 | `AGENTS.md:440-441`："写存档时会同步写入全局档案" | 存档槽写入（`LocalSaveStore.SaveCurrentSession`，`LocalSaveStore.cs:36-55`）不写档案；档案落盘由显式流程 `Game.PersistProfile()`（保存槽写入、自动存档、返回主菜单、重开新局/新周目、退出协调入口 `GameFlow.ExitApplication`：Game Over 退出按钮、OS 窗口关闭、战斗验收截图结束）调用 `LocalProfileStore`（2026-11 批次起，`UIRoot` 不再订阅 `ProfileChangedEvent` 写盘；退出协调入口保存失败可见并取消退出） | 差异（机制描述不同；本表为历史调查快照，现行机制以本条为准） |

## 7. 运行检查记录（2026-11-06 Step 1 历史快照 + 2026-11-07 当前复核）

第 1-7、10 条为 2026-11-06 Step 1 调查时实际执行的历史证据；第 8、9、11 条为 2026-11-07 当前复核。当前代码/测试状态以最新批次注记、TODO 和现行工具验证为准（工作目录为 `D:\proj\iml\iml`；Step 1 当时尚未使用当前 Godot 4.8 beta2 路径）：

1. `dotnet --version` → `10.0.401`。
2. `dotnet build engine-free-rpg.sln -v q --nologo` → **Step 1 历史记录**：当时成功，0 警告 0 错误；该结果基于当时 Godot SDK/生成产物，不代表当前 4.8 beta2 宿主构建。
3. `dotnet test engine-free-rpg.sln --no-build --nologo` → **Step 1 历史记录**：Game.Tests 665 通过、StoryDsl.Runtime.Tests 9 通过、StoryDsl.DetectiveConsumer.Tests 2 通过，0 失败 0 跳过。（【历史时点】665/676 为截至该记录时的历史值；当前以 §7 后续 Core 轨复核结果为准。）
4. `dotnet run --project src\Game.Headless --no-build -- --json --party 主角,阿青,华山郭襄` → **Step 1 历史记录**：退出码 0，但 smoke 抛 `KeyNotFoundException: 阿青`（`InMemoryContentRepository.GetCharacter`，`InMemoryContentRepository.cs:88`）；当时该命令用于核对 AGENTS.md 初始队伍与 data 是否一致。
5. `dotnet run --project src\Game.Headless --no-build -- --json`（默认 `data/` 与 `data/smoke-config.json`）→ **Step 1 历史记录**：退出码 0；当时输出 worldview `western_divine_demon`、characters 49、items 36、shops 10、battles 21、encounters 21、story segments 121、mud rooms 41、framework readiness 32/32、`saveVersion 43`。（【历史时点】`saveVersion 43` 为截至该记录时的历史值；当前为 44。）
6. 逐项目 `findstr` 检查（Godot 字符串、`using Godot`、`HttpClient`、`File./Directory./Path.`、`DateTimeOffset.UtcNow/Random.Shared`、`GameSession session`、`IContentRepository`、静态 `Game.*` 成员），证据见各节引用。
7. 目录盘点：`dir` 确认 sln/csproj 清单、`data/`（89 JSON）、`data-src`（1 个 TSV）、`SampleData`（28 JSON）、`data/story` 子目录、`assets/art`（generated/、zhaoye/manifest.json）、`server/`、`gmtool/gmtool/`、备份目录与 `.gitmodules`。
8. **2026-11-07 Core 轨验证**：`scripts/run-framework-validation.ps1` 的 Application、Headless、Game.Tests 构建均通过（0 警告/0 错误）；Headless readiness 输出 32/32、GameId=xianwu、loadedSourceCount=84、saveVersion=44、CardDuel 快照 3/15/5/3；Game.Tests 排除唯一依赖宿主 DLL 的 `ArchitectureGuardNegativeTests.AssemblyGuard_DetectsGodotReferenceInHostBinary` 后 784/784 通过，架构守卫排除该探针后 34/34 通过。StoryDsl.Runtime.Tests 9/9、StoryDsl.DetectiveConsumer.Tests 2/2 分别通过；合计可执行测试 795/795（784+9+2）。
9. **2026-11-07 Godot 4.8.beta2 轨验证**：readiness 宿主构建失败 5 处 CS1503，错误位于生成的 `*_ScriptMethods.generated.cs`；smoke 按依赖顺序未启动，统一入口返回非零 BLOCKED。全量 Game.Tests 因宿主 DLL 缺失，唯一宿主程序集探针失败，其余 784 通过；不将该失败归类为本轮 Application 业务回归。
10. Git 工具状态：Git for Windows 2.55.0 已安装，但当前目录不是 Git checkout；`git -C D:\\proj\\iml\\iml rev-parse --show-toplevel` 返回 `fatal: not a git repository`，无法核验提交或子模块状态。
11. **2026-11-07 生成器兼容复核（当前）**：
    - `dotnet restore engine-free-rpg.csproj --force --source <本地 4.8 包源>` → 退出码 0；`project.assets.json` 解析 `GodotSharp/4.8.0-beta.2`、`godot.sourcegenerators/4.8.0-beta.2`。
    - `dotnet build engine-free-rpg.csproj --no-restore --no-incremental` → 退出码 1，5 处 CS1503（`GodotObject` → `scoped in Godot.Control`），位于 5 个 UI 类的 `*_ScriptMethods.generated.cs`。
    - 对本地 GodotSharp 4.7.2 与 4.8.0-beta.2 反射核对：`Godot.Control._MakeCustomTooltip(System.String)` 两版均返回 `Godot.GodotObject`；项目 5 个方法均为合法的 `Control?` 协变返回 override（`CharacterEquipmentBox.cs:36`、`BattleSkillBox.cs:48`、`InventoryItemBox.cs:45`、`ShopItemBox.cs:85`、`SkillBox.cs:51`）。
    - 最小复现：单个 `Control` 子类 + 同一 override 即产生 1 处 CS1503（生成 trampoline 第 99 列）；仅把返回类型改为 `GodotObject?` 可编译（诊断结论，不应用于项目）。
    - `scripts/run-framework-validation.ps1 -GodotPath "D:\Godot_v4.8-beta2_mono_win64\Godot_v4.8-beta2_mono_win64_console.exe"`（不传 `-Export`）→ 退出码 1；总结 `core: PASSED`、`readiness: BLOCKED`、`smoke: NOT RUN`、`result: BLOCKED`。Core 分项实测：Game.Tests 784/784（排除宿主探针）、架构守卫 34/34、Headless readiness 32/32、saveVersion 44、CardDuel 3/15/5/3。
    - 结论：4.8.0-beta.2 源生成器回归，非项目源码违反 API；不改 UI 源码、不回退 SDK。详见 `docs/local-development-environment.md` 的 2026-11-07 blocker 条目。

**工具可用性说明**：Git for Windows 2.55.0 已安装于 `C:\Program Files\Git`，但 `D:\proj\iml\iml` 与其父目录 `D:\proj\iml` 均不是 Git 工作树（`git -C ... rev-parse --show-toplevel` 返回 not a git repository；目录下无 `.git` 元数据），因此无法核验提交状态或子模块提交。Godot 4.8.beta2 Mono 位于 `D:\Godot_v4.8-beta2_mono_win64`；宿主构建、导出 readiness 和 framework smoke 的本次结果见 §7。Godot headless 快速启动退出时输出 5 个 ObjectDB instances leaked 警告，尚未确认是否只由 `--quit-after` 快速退出引起。

## 8. 需要后续实测的问题

1. 【待实测】`server/` 与 `gmtool/gmtool` 的真实 API 行为（本次未启动服务）。
2. 【待实测】Windows Desktop 实际导出及导出包运行：Godot 4.8.beta2 Mono 下 `scripts/check-export-readiness.ps1` 当前因宿主 5 个 CS1503 构建错误而失败，本次未传 `-Export`；修复上游生成器兼容后再验证导出产物中的 `res://data` 与 `res://assets/art/zhaoye/manifest.json`。
3. 【待实测】读档后 `GameProfile` 的持久化触发路径（§3.6：显式 `Game.PersistProfile()` 流程）在实机上的行为。
4. 【待实测】`Game.Tests` 与真实 `data/` 的耦合度：哪些测试实际依赖 `data/` 而不是 SampleData（需逐一排查测试工厂 `TestContentFactory.cs` 与 data 拷贝的引用关系）。
5. 【待实测】战斗进行中中断/恢复行为（BattleState 不入存档，§3.4）对玩家的实际表现。
6. 【待实测】Godot headless 快速退出时报告的 5 个 ObjectDB instances leaked 警告是否在正常窗口运行/关闭时仍出现。
7. 【待实测】data 子模块的真实提交状态与上游一致性（Git 已安装，但当前目录不是 Git 工作树；需在原始仓库 checkout 中核验）。

## 9. 与后续步骤的衔接

- **Step 2 历史记录**：架构守卫已把 §1.3 的依赖结论写成失败测试（`test/Game.Tests/Architecture/`，规则见 [architecture-guards.md](architecture-guards.md)）：程序集级禁止 Godot/HTTP/跨层反向引用；宿主越权写状态（`State.SetXxx`、禁区 mutation、链上赋值）；测试数据隔离。§3.8 中的宿主越权实例（#2、#3 涉及的写入入口）在守卫建立时同步修复。Step 2 时点的历史统计为 Application 内 97 个文件依赖完整 GameSession、33 个文件引用总 `IContentRepository`；本次调查时点的数据见 §2.2/§2.3 更新块。`GmtoolTaskClient` 无消费者。守卫不使用数量豁免。
- §4.6 的"两份内容文件清单"与 §3.8 的重复事实清单，是 Step 4/5（会话与内容依赖收敛、游戏包身份）的输入。
- §6 的文档差异需在后续按 [../README.md](../README.md) 的文档维护规则修正对应入口文档（本文件不代为修复）。
