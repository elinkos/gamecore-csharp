# 引擎无关核心（build & test without the game engine）

一条硬约束：**通用核心不依赖游戏引擎**。核心的构建、测试与内容诊断必须能在没有 Godot、没有 `Godot.NET.Sdk`、没有引擎构建产物的机器上完成；引擎只作为 `src/Game.Godot` 这一个宿主适配层存在。

本文给出可复现的入口、边界划分和验证证据。架构规则本身以 [architecture/architecture-guards.md](architecture/architecture-guards.md) 为准（规则组 A / I），本文不新增规范。

## 1. 分层与依赖方向

核心解决方案 `engine-free-core.sln` 只包含以下十一个核心与可选模块项目，全部是普通 `Microsoft.NET.Sdk` 工程（多目标 `net8.0;net10.0`，见 §2.1），没有任何引擎 SDK，也不引用任何第三方 NuGet 包（唯一例外是 `Game.Core` 在 `net8.0` 目标下补齐 `System.Text.Json`）：

| 层 | 项目 | 项目引用 |
|---|---|---|
| 基础底座 | `src/Game.Foundation` | 无（零 NuGet，命名空间 `Game.Foundation.*`） |
| 纯宿主底座 | `src/Game.Foundation.Hosting` | Game.Foundation（零 RPG / 零 `StoryDsl.Runtime` / 零 NuGet，命名空间 `Game.Foundation.Hosting.*`） |
| 可选经济模块 | `src/Game.Modules.Economy` | Game.Foundation（零 NuGet，多币种钱包/堆叠背包/原子交易/权重掉落） |
| 可选任务模块 | `src/Game.Modules.Quests` | Game.Foundation（零 NuGet，前置依赖/事件计数任务状态机） |
| 可选牌堆与回合模块 | `src/Game.Modules.Cards` | Game.Foundation（零 NuGet，确定性牌堆与先攻/阶段/AP 回合队列） |
| DSL | `src/StoryDsl.Runtime` | 无 |
| 内核 | `src/Game.Core` | Game.Foundation、StoryDsl.Runtime |
| 内容 | `src/Game.Content` | Game.Core、StoryDsl.Runtime |
| 应用 | `src/Game.Application` | Game.Core、StoryDsl.Runtime |
| 基础设施 | `src/Game.Infrastructure` | Game.Foundation.Hosting、Game.Application、Game.Core |
| 无头宿主 | `src/Game.Headless` | Game.Application、Game.Content、Game.Core、Game.Infrastructure |
| 测试 | `test/Game.Tests`、`test/StoryDsl.Runtime.Tests`、`test/StoryDsl.DetectiveConsumer.Tests` | 上述项目 |

`src/Game.Godot`（Godot 宿主）只出现在含引擎的完整解决方案 `engine-free-rpg.sln` / 根 `engine-free-rpg.csproj` 中，**不在核心解决方案里**。依赖方向单向：核心不知道宿主存在，宿主引用核心。

## 2. 构建与测试

```text
dotnet build engine-free-core.sln -v q --nologo
dotnet test  engine-free-core.sln --nologo
```

不需要执行 `dotnet restore` 之外的引擎准备，不需要安装 Godot 编辑器，不需要 `.godot/` 产物。内容诊断同样走无头宿主：

```text
dotnet run --project src/Game.Headless --framework net10.0 -- --data data --game xianwu --json
```

`Game.Headless` 是多目标项目，`dotnet run` 必须带 `--framework`（守卫 I5）。

### 2.1 多目标框架（`net8.0;net10.0`）

十一个核心/模块项目同时编译 `net8.0` 与 `net10.0`：任何能以 net8 或 net10 为目标的 C# 引擎宿主都能直接引用核心，宿主按自身框架自动拿到对应的一份。默认流程**不需要** .NET 8——每次 `dotnet build engine-free-core.sln` 都会同时编译两个目标，`net8.0` 下的 API 回归在编译期即被拦截。

- 测试项目保持默认 `net10.0`，日常 `dotnet test` 的行为与耗时不变。
- 本仓库当前未附带 `scripts/Invoke-Net8RuntimeValidation.ps1`；如需在真实 .NET 8 运行时上复核，请安装 .NET 8 运行时或用独立 `DOTNET_ROOT` 指向含 .NET 8 的目录执行测试。
- `net8.0` 下两个 .NET 9 才有的基础库 API 的处理：
  - `JsonStringEnumMemberNameAttribute`：仅 `Game.Core` 在 `net8.0` 目标引官方 `System.Text.Json` 9.0.23 包（`Game.Foundation` 在双目标下均零 NuGet；`net10.0` 全员用基础库内置版本，不引包），源码零改动。
  - `OrderedDictionary<TKey, TValue>`：`src/Game.Core/Compatibility/OrderedDictionary.cs` 只在 `net8.0` 下参与编译，沿用基础库完整类型名，所有引用处零改动。其语义由 `OrderedDictionaryContractTests` 在两个运行时上分别校验：`net10` 跑基础库实现（基准），`net8` 跑补位实现；两组断言一致才算通过。
- `ReadOnlySet<T>` 依赖已从核心移除（两处构造改为直接传递实现 `IReadOnlySet<T>` 的 `HashSet<T>`），两个目标写法一致。
- 明确不支持：Unity（`netstandard2.1`）与更低版本宿主。

含宿主的完整构建仍是：

```text
dotnet build engine-free-rpg.csproj -v q --nologo
```

### 2.2 存储端口（`IUserDirectory`，2026-12-01）

五个本地存储（存档槽/自动存档、profile、用户设置、在线设置、在线身份）与 `UserSettingsRecord` / `OnlineSettingsRecord` 位于 `src/Game.Infrastructure/Persistence/`，不依赖任何引擎。它们只依赖三样东西：`IUserDirectory`（逻辑路径 → 绝对路径）、注入的 `Func<SaveGame>` / `Func<GameProfileRecord>`、`IDiagnosticLogger`。不持有 `GameSession`。

- 默认实现 `FileSystemUserDirectory(rootDirectory)`：拒绝逃出根目录的逻辑路径（绝对路径、`..` 段）。
- Godot 适配器 `src/Game.Godot/Persistence/GodotUserDirectory.cs`：`ProjectSettings.GlobalizePath("user://" + 逻辑路径)`。宿主内所有存储统一经 `HostStores` 工厂构造（注入延迟日志器 `DeferredGameLogger`），节点字段初始化器不得直接取 `Game.Logger`（守卫 H12）。
- 接入新引擎：实现一个 `IUserDirectory`（通常 3–5 行），存储代码零改动。
- 写入统一经 `AtomicFileWriter`（守卫 H9）；`JsonContentLoader` 不再直接读盘，整包 JSON 用零 IO 的 `LoadFromJson`（守卫 I7）。
- 测试：`test/Game.Tests/Persistence/`；用例矩阵、边界规格、中断矩阵与待补充池见 [`docs/test-cases/persistence-port-test-matrix.md`](test-cases/persistence-port-test-matrix.md)。

已知限制（2026-12-02 更新）：Windows 上 `File.Replace` 换名瞬间目标文件名短暂不存在。同一进程内已用按存档路径的读写锁消除该窗口：写方在 `AtomicFileWriter` 的换名段持写锁，`LocalSaveStore.TryReadEnvelope` 在「`File.Exists` + 读文本」段持读锁（锁按规范化绝对路径进程级共享），并发读档不再收到瞬态 `MissingFile`，写方也不再因读者句柄撞上共享冲突。**跨进程（两个游戏实例同时运行）尚未覆盖**：该场景仍依赖 `TryReadEnvelope` 的异常映射兜底（共享冲突有上限重试、IO → `MissingFile`、解析失败 → `InvalidFormat`）。把存档写入放到后台线程的障碍已从同进程缩小到跨进程。

存档语义校验覆盖（2026-12-03 更新）：`SaveGameValidation.TryValidate/EnsureValid` 在 `LocalSaveStore.TryReadEnvelope`（升级后）与 `SaveGameService.LoadSave` 两处共用，除顶层货币/回合/时钟/背包/角色/任务/功能状态外，现已覆盖五块深层状态——战斗记录（`BattleHistory` 的条目、结算、投影、会话摘要、单位快照、事件与命令轨迹）、战斗结算账（`BattleSettlementLedger` 的条目生命周期与奖励账）、情缘（`RomanceState` 的亲密度/信任/嫉妒、阶段、标记与目标 ID）、宅邸（`Home` 的等级 1–5、建筑等级 0–5、灵气值）、卡牌对决（`CardDuel` 的牌组/手牌/相位/结果/事件）。校验拒绝负数、越界枚举、未配对坐标、null 或超长集合、空白必填字符串与 `DateTimeKind.Local` 时间戳；深层集合的 100000 条上限仅防类型/内存极端值，不代表游戏平衡上限。**仍未做完整性校验**：本地存档没有签名/HMAC，正数篡改照样被原样接受；跨进程并发读写与非 Windows 平台均未实测。

## 3. 判定与守卫

规则组 I（见 [architecture/architecture-guards.md](architecture/architecture-guards.md)）把这条约束固化成测试：

- **I1** 十一个核心/模块 `.csproj` 禁止出现 `Godot.NET.Sdk`、`GodotSharp`、`Game.Godot`、`engine-free-rpg.csproj`。
  测试：`EngineIndependenceGuardTests.CoreProjects_DoNotDeclareEngineSdkOrReferenceEngineHost`。
- **I2** `engine-free-core.sln` 必须存在，且不含 `engine-free-rpg.csproj` / `Game.Godot` / `Godot` 字样，并包含十一个核心/模块项目。
  测试：`EngineIndependenceGuardTests.EngineFreeCoreSolution_ExistsAndExcludesEngineHost`。
- **负例** 临时构造一个同时声明引擎 SDK、引用引擎程序集与宿主工程的项目文件，断言四类标记全部被报告。
  测试：`ArchitectureGuardNegativeTests.EngineIndependenceScanner_DetectsInjectedGodotProjectFile`。
- **I3 / I4 / I5**（2026-12-01 新增）：核心必须多目标 `net8.0;net10.0`、不得引入白名单外的包、无头宿主的调用必须显式指定框架。
- **I6 / I7**（2026-12-01 新增）：本地存储归属基础设施层并经 `IUserDirectory` 端口访问文件，核心无引擎路径协议字面量；内容装载不直接读盘。
  测试：`PortabilityGuardTests`；编辑器插件入口并入 `ArchitectureSourceBoundaryGuardTests.EditorToolsEntry_ExecutesOnlyRegisteredValidators`。

守卫只读项目文件与解决方案文本，**不读取引擎构建产物**。相应地，`ArchitectureGuardPaths` 的仓库根定位改为 `Directory.Build.props` + `src/Game.Core/Game.Core.csproj` 两个标记，不再依赖 `engine-free-rpg.sln`；只检出核心子树时守卫照样运行，找不到根则显式失败而不是静默跳过。

## 4. 验证证据（2026-11-29）

| 实验 | 操作 | 结果 |
|---|---|---|
| 无引擎解决方案构建 | `dotnet build engine-free-core.sln` | 0 警告 0 错误 |
| 无引擎解决方案测试 | `dotnet test engine-free-core.sln` | Game.Tests 962/962、StoryDsl.Runtime.Tests 9/9、StoryDsl.DetectiveConsumer.Tests 2/2 |
| 移除宿主产物 | 将 `.godot/mono/temp/bin/Debug/engine-free-rpg.dll` 改名为 `.bak` 后重跑核心解决方案 | 962 / 9 / 2 全部通过 |
| 移除 SDK pin | 将 `global.json` 改名为 `.bak` 后 `dotnet build engine-free-core.sln` | 0 错误（核心项目没有解析 Godot SDK） |
| 宿主未受影响 | 恢复产物与 `global.json` 后 `dotnet build engine-free-rpg.csproj` | 0 警告 0 错误 |

四个实验都在同一工作树内完成，产物与 `global.json` 已恢复原状。

### 4.1 多目标框架验证证据（2026-12-01）

| 实验 | 操作 | 结果 |
|---|---|---|
| 双目标构建 | `dotnet build engine-free-core.sln` | 0 错误（仅 `CharacterTests` 原有 2 条 CS8625 警告） |
| 默认运行时测试 | `dotnet test engine-free-core.sln` | Game.Tests 1022/1022、StoryDsl.Runtime.Tests 9/9、StoryDsl.DetectiveConsumer.Tests 2/2 |
| 真实 .NET 8 运行时测试 | 原宿主仓库外部脚本 `Invoke-Net8RuntimeValidation.ps1 -DotnetRoot <含 8.0.34 的独立目录>` | 同一组测试 1022 / 9 / 2 全部通过；对照组（不提供 .NET 8 运行时）测试宿主启动失败 |
| 真实 .NET 8 运行时无头就绪 | 同上 | `frameworkReady=true`，32/32，0 issue，saveVersion 46 |
| 契约对照 | `OrderedDictionaryContractTests` | `net10`（基础库实现）14/14，`net8`（补位实现）14/14 |
| 宿主不受影响 | `dotnet build engine-free-rpg.csproj` | 0 错误；宿主解析到的是各核心项目的 `net10.0` 产物 |
| 编辑器入口 | Godot 4.7.2 `--check-only` 解析 `jyxr_tools_plugin.gd`（最小临时工程副本） | 退出码 0；注入语法错误的副本退出码 1 |
| 守卫回归先行 | 临时破坏 I3 / I4 / I5 / 扩展禁入名单各一次 | 四个守卫均报红；恢复后生产文件逐字节一致 |

### 4.2 存储端口验证证据（2026-12-01）

| 验证项 | 结果 |
| --- | --- |
| `engine-free-core.sln` 双目标构建 | 0 错误（仅 `CharacterTests.cs` 原有 2 条 `CS8625`） |
| `Game.Tests`（net10 运行时） | 1268/1268（较 1022 新增 246：存储层 206 + `LoadFromJson` 5 + 守卫 35） |
| 真实 .NET 8 运行时（8.0.34） | 同一组 1268/9/2 全过；Headless 32/32 |
| 架构守卫 | 102/102；H9 / H12 / I6 / I7 各破坏一次均报红，恢复后哈希一致 |
| Godot 4.7.2 宿主构建 | 0 错误（1 条原有 `CS8603`，`ApiGeneratedAssets.cs`） |
| Godot 实机 `scripts/run-framework-smoke.ps1` | 通过；日志可见 `online-identity.json` 经 `user://` 落在隔离根 |
| Godot 实机 `--dev-action=persistence-acceptance` | `PERSISTENCE_ACCEPTANCE_OK`；槽 1、自动存档、profile、在线身份四个文件落在隔离 `user://` 根 |
| `scripts/validate-godot-script-uids.ps1` | 0 错误（新增 `.cs` 的 `.uid` 由 Godot 无头导入生成） |

## 5. 边界说明

“引擎无关”指**核心不需要引擎**，不等于“核心包含引擎能力”：

- 渲染、输入、音频、场景树、`user://`/`res://` 路径、编辑器工具都在 `src/Game.Godot`，核心不做这些事；本地存储（`Local*Store`）在 `Game.Infrastructure`，经 `IUserDirectory` 端口访问文件，`user://` 只出现在宿主适配器 `GodotUserDirectory`。
- 时钟与随机数是端口（`IClock`、`IRandomService`），核心只消费接口；生产默认实现是 `SystemClock` / `SystemRandomService`，测试可注入确定实现。
- 宿主设施（例如控制台诊断日志 `ConsoleDiagnosticLogger`）属于 `Game.Headless`，不放核心程序集。
- `Game.Content` 内的示例数据与内容包不依赖引擎资源格式；无头宿主直接从文件系统读取并输出诊断。
- 核心目录下可能残留编辑器生成的 `.godot/` 缓存目录，它们不参与核心构建，也不被核心项目引用；是否清理由工作树整洁度决定，不影响本约束。

## 6. 相关文档

- [architecture/architecture-guards.md](architecture/architecture-guards.md) — 规则组 A（程序集依赖）、I（引擎独立性）与运行命令。
- [architecture-boundaries-and-migration.md](architecture-boundaries-and-migration.md) — 分层、依赖、状态归属和内容端口的唯一规范来源。
- [architecture/current-baseline.md](architecture/current-baseline.md) — 各层职责与当前基线。
- [framework-completion-checklist.md](framework-completion-checklist.md) — 封口清单与验证命令。