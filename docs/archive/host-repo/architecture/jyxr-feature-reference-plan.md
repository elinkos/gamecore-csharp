# jyxr 参考核查与宿主工具借鉴方案（2026-11-12）

> 性质：调查与实施方案（事实记录 + 有限借鉴切片提案）。本轮不修改生产代码。
> 参考仓库口径：用户指定参考为 https://github.com/jyx-remake/jyxr （不是 nuoyanruoshui/GodotGameFramework，也不是桌面春秋）。
> 固定 commit：jyxr 默认分支 `main` HEAD `b7ceb6cf47a0ab626171d9b24bf80c934b6c0124`（2026-11-09T11:29:11Z，`feat(android): import mod ZIP archives from system file picker`），GPL-3.0（GitHub API `repos/jyx-remake/jyxr` 实查：default_branch=main、license.spdx_id=GPL-3.0、pushed_at=2026-11-09T11:30:10Z）。本文全部 GitHub 链接固定在该 commit。
> 获取方式：本环境直连 `github.com:443` 失败（`git clone` 两次超时），改用 GitHub API tarball `repos/jyx-remake/jyxr/tarball/main`（597 KB，995 项，tar 目录名 `jyx-remake-jyxr-b7ceb6c` 与 commit 一致），解压到新建临时目录只读查阅；未执行 jyxr 的任何 build/install/script。
> 本地辅助副本核对：`D:/refs/jyxr` 存在，`git remote -v` origin=`https://github.com/jyx-remake/jyxr.git`，HEAD=`50865c7d`（2026-09-29），**落后于 GitHub main HEAD**（2026-11-09），本文引用一律不取自该副本。
> 证据口径：jyxr 行号均指 `b7ceb6cf` 提交源码；iml 行号带 `iml/` 前缀（相对工作区 `D:\proj\iml`，与 [host-tooling-improvement-report.md](host-tooling-improvement-report.md) 口径一致）。凡"未运行验证"均如实标注；本会话对 iml 侧只做源码定位复核与孤儿 `.uid` 扫描（Python `-I`，脚本置于独立临时脚本目录），未重跑构建/测试/Godot。
> 修订记录：2026-11-12 第二轮——按独立审查意见逐项复核后修订：修正切片 1 动机（退出路径已有 H6 收口，不以退出丢数据为卖点）与 jyxr 侧机制分工（DeferredPersistence 仅用于 settings，profile 为协调器手工去重）、滑条连续写证据（SystemPanel 而非 BattleScreen）、jyxr 测试文件计数（58 个 `*Tests.cs`，非 47/61）、运行诊断 grep 措辞（战斗域 BeforeActionReadiness 命中除外）、若干行号漂移（ConsolePanel.cs:24-28、Game.cs:142-158/:153-157）；切片 2 增加"第 0 步清理 19 个现存孤儿 .uid"与扫描范围扩至 `iml/src` 全部子层，并标注其优先级高于切片 1。A2/A3 计数为静态盘点（AtomicFileWriterTests 10 个用例定义 + ArchitectureSourceBoundaryGuardTests.cs:462 守卫 1 个 = 11；Architecture 目录 39 [Fact] + 2 [Theory]×10 [InlineData] = 49），执行后数字可能因 Theory 展开变化。

## 0. 结论摘要

- jyxr 是 iml 的上游同源工程（同为 .NET + Godot C# 分层），**模块边界、自动测试纪律与 iml 同构**；其存档槽写入**非原子**（`LocalSaveStore.cs:101` 直接 `File.WriteAllText`），而 iml 已通过 H9 守卫全量原子化——**存档可靠写入一项 iml 严格更优，无需借鉴其写档实现**。
- jyxr **没有** readiness 体系、运行时诊断面板、dev-action 验收入口、编辑器插件与 CI（无 `.github`）；iml 的三批宿主工具在 jyxr 中无对应物或严格更弱。相关验收缺口（GUI 目检、release 门禁实机观察、降级故障注入、编辑器负例）**jyxr 无可借鉴实现**，见 §5。
- 值得借鉴且范围有限的是两件（§3、§4）：
  1. **DeferredPersistence 合并写 + 快照去重**（jyxr `src/Game.Application/DeferredPersistence.cs:4-31`，纯 .NET、有单测）——profile 主路径收益=相同快照去重免写 + 写入合并逻辑纯 .NET 可单测（补报告 §1.4"写入路径无单元测试"）；"失败保留重试"在 profile 同步 `Update→Flush` 接线下的增量≈0（与现状"等下一次触发"等价），其真实价值在设置类写入路径的可选合并接线（§3.3 第 4 项）；
  2. **`.cs/.gd` ↔ `.uid` 配对校验**（jyxr `tools/ValidateGodotScriptUids.ps1:1-43`，43 行，AGENTS.md:50 登记为例行验证）——iml 完全没有该检查，且**本会话实测 iml 工作树现存 19 个孤儿 `.uid`**（引用为零、可安全删除，见 §4.1），切片 2 因此兼为真实缺陷修复，**优先级高于切片 1**。接入既有编辑器检查入口（H11 允许显式登记新执行点）。
- 其余 jyxr 实现（Mod 系统/启动器/ZIP 导入、ExportGame 发布导出、Game.Presentation 表现层、移动端生命周期持久化、20 槽+快速存档）与 iml 宿主工具目标不匹配或属架构级/产品级改动，明确**不纳入**（§6）。

## 1. jyxr 逐领域核查矩阵

标注口径：已实现且有接线 = 源码 + 调用点/测试均实读；部分实现 = 有实现但覆盖不全；仅文档 = 只有文档无实现；未运行验证 = 本会话未执行该测试/构建（jyxr 侧一律未执行，符合"不执行远程脚本"约束）。

| 领域 | 结论 | 证据（jyxr@b7ceb6cf） |
|---|---|---|
| 模块边界 | 已实现且有接线 | `src/Game.Presentation/Game.Presentation.csproj` 仅引用 Game.Core；`src/Game.Godot/engine-free-rpg.csproj:18-21` 引用 Content/Application/Expressions/Presentation；`tests/Game.Tests/Game.Tests.csproj` 只引用 Application/Core/Content/Expressions/Presentation，不引用 Godot 宿主 |
| 战斗表现/流程 | 已实现且有接线（未运行验证） | `src/Game.Presentation/Battle/BattleFlowStateMachine.cs`（Godot 无关交互状态机 + BattleUiIntent）；测试 `tests/Game.Tests/Battle/BattleFlowStateMachineTests.cs`、`BattleCommandFailurePresenterTests.cs` 实存；战斗规则在 `src/Game.Core/Battle/`（Engine/Hooks/Damage/AI 等） |
| UI | 已实现且有接线（未运行验证） | `src/Game.Godot/UI/Console/ConsolePanel.cs:24-28`：`Game.Config.ConsoleEnabled` 为假时 `_Ready` 内 `QueueFree()`（:26）整面板移除；`src/Game.Godot/UI/System/SystemPanel.cs:36/:61-64`：按钮可见性 + handler 双门禁；`src/Game.Core/Model/GameConfig.cs:14` `ConsoleEnabled` 默认 `true`（iml 默认 `false`，iml/data/game-config.json:20） |
| 资源与编辑器工具 | 部分实现；无编辑器插件 | 全仓无 EditorPlugin、无 `.gd` 文件（grep 实证）；`AssetResolver` 统一资源加载（AGENTS.md 工程边界节）；发布导出管线 `tools/ExportGame.ps1` + `tools/ExportGame.example.psd1` + `docs/exporting.md`（Windows/Android/共享 PCK 三预设）实存，未运行验证；`.uid` 配对校验 `tools/ValidateGodotScriptUids.ps1:1-43`，AGENTS.md:50 登记为"新增或删除 Godot C# 文件后"例行验证 |
| 运行诊断 | 部分（仅日志抽象，无面板/无 readiness） | `IDiagnosticLogger`/`DiagnosticLogLevel`/`NullDiagnosticLogger`（Game.Application）+ `GodotDiagnosticLogger`（Bootstrap/GodotDiagnosticLogger.cs:5-35）+ `ConsoleDiagnosticLogger`；`tests/Game.Tests/DiagnosticLoggerTests.cs` 实存；无 readiness 体系、无诊断聚合面板（SystemPanel 共 7 个按钮，含返回按钮、业务 6 个；`grep -rni 'readiness|dev-action|devaction' src tests` 命中 10 处，全部为战斗域 `HookTiming.BeforeActionReadiness`/`IActionReadinessEffectContext`（Game.Core/Battle/*），无 readiness/dev-action 框架设施） |
| 存档可靠写入 | 部分实现（**弱于 iml**） | 原子工具 `src/Game.Application/AtomicTextFile.cs:5-27`（自带 `Directory.CreateDirectory`，`Flush(flushToDisk)`，`File.Move(overwrite:true)`，finally 清理临时文件）仅用于 profile/用户设置/启动器设置三处（`src/Game.Godot/Persistence/LocalProfileStore.cs:30`、`LocalUserSettingsStore.cs:31`、`src/Game.Application/Mods/LauncherSettingsRecord.cs:58`）；**存档槽/自动存档直接 `File.WriteAllText`**（`src/Game.Godot/Persistence/LocalSaveStore.cs:101`，删除亦裸 `File.Delete` :126）。增强面（两条机制不同，勿错配）：`DeferredPersistence<T>`（:4-31，1 秒合并 + 失败保留重试，`tests/Game.Tests/DeferredPersistenceTests.cs` 三用例含 ManualClock 故障重试）**仅由设置服务持有**（`src/Game.Godot/Settings/UserSettingsService.cs:8/:14/:20-21/:44`），由 `ProfilePersistenceCoordinator.cs:40/:51` 以 `Flush()`/`FlushIfDue()` 驱动；**profile 路径不走该类**，由协调器手工快照去重（`ProfilePersistenceCoordinator.cs:36` `if (snapshot == _savedSnapshot) return;`）+ :43-52 每 60 秒真实时间检查点 + :62-66 失败容忍；`PlayTimeCoordinator.cs:38-49` 移动端失焦/挂起立即落盘；`LocalSaveEnvelope`（信封版本 + SavedAtUtc + MOD 版本引用）与 `LocalSaveReadFailureReason` 读侧分类。原子性测试：`AtomicTextFileTests.cs:17-25` Windows 文件锁故障注入 + :25 临时文件零残留断言。文档 `docs/runtime-architecture.md:30-32` 与实现一致（60 秒检查点、快照去重、失败重试、"单个存档与 profile 不保证同步落盘"） |
| 内容制作/校验 | 已实现且有接线（未运行验证） | 装配期校验 `src/Game.Content/Loading/JsonContentLoader.Validation.cs:34` 起 `ValidateRepository` 调 ~15 个 Validate*（资源/媒体引用/角色/战斗/Hook affix/技能/物品/商店/世界触发/地图…）；测试 `ContentAndReplayTests.cs`（样例包装配 + 索引语义）、`ModSystemTests.cs`、`ModArchiveImporterTests.cs`（最新 commit 即 Android ZIP 导入）、`CanonicalDslCatalogTests.cs`。正式内容在 `mods/<modId>/data`，`mods/`、`launcher/`、`userdata/` 均 gitignore（.gitignore:44-46），仓库不含成品内容 |
| 自动测试 | 已实现且有接线（未运行验证） | 58 个 `*Tests.cs`（Game.Tests 55 + Game.Expressions.Tests 3；`tests/` 全部 .cs 60 个，`[Fact]/[Theory]` 标记 679 处，本会话 find/grep 实测），`dotnet test engine-free-rpg.slnx`（README）；测试不引用 Godot，节点/演出按 AGENTS.md"验证入口"留引擎内人工验证 |
| CI | 无（两仓共同现状） | 全仓无 `.github/`、无 yml/yaml workflow（find 实证）；iml 同样无 `iml/.github`（本会话实证）。无物可借鉴 |

jyxr `TODO.md` 为战斗规则/内容语义类待办，无宿主工具项。

## 2. 与 iml 宿主工具逐项对照：无需借鉴清单

| iml 现有工具（jyxr 对照点） | 结论 |
|---|---|
| 原子存档写入（AtomicFileWriter + 五 Store，H9） | **iml 更优，无需借鉴写档实现**：jyxr 存档槽非原子（LocalSaveStore.cs:101），iml 五个写入点全经 AtomicFileWriter（`iml/src/Game.Godot/Persistence/LocalSaveStore.cs:54`、`LocalProfileStore.cs:35`、`LocalOnlineIdentityStore.cs:50`、`LocalOnlineSettingsStore.cs:40`、`LocalUserSettingsStore.cs:35`，本会话 grep 逐一确认）。jyxr AtomicTextFile 自带建目录属实现差异——iml 各调用点已先 `Directory.CreateDirectory`（如 LocalProfileStore.cs:33）。**但 jyxr 的合并写/去重/重试层 iml 缺失 → 纳入切片 1** |
| 只读诊断面板 + readiness | **iml 更全，无需借鉴**：jyxr 无面板、无 readiness、无 H10 类敏感信息守卫；iml 八段只读快照 + 三重 release 门禁已超出对方。jyxr 控制台门禁（QueueFree + Visible + handler）与 iml 三重门禁等价，无增量 |
| 编辑器检查入口（jyxr_tools 两按钮，H11） | **jyxr 无编辑器插件，无对应可借鉴**；唯一相关小工具 `.uid` 配对校验 iml 缺失 → 纳入切片 2 |
| 存档信封/读失败分类 | iml 已有等价物（`iml/src/Game.Core/Persistence/SaveGame.cs:53-54` `CurrentVersion=46` + :42 `GameId` 字段做存档命名空间校验 + 诊断面板 saves 段 CanLoad/FailureReason），无需借鉴；20 槽 + 快速存档属产品决策（jyxr 自己的版本为 SaveGame.cs:28 `CurrentVersion=24`） |
| Mod 系统/启动器/ZIP 导入、移动端生命周期持久化 | iml 无 Mod 系统、当前桌面定位，不纳入 |
| 发布导出（ExportGame.ps1 + exporting.md） | iml"发布导出未做"是真实全局缺口，但不属三个宿主工具切片，本轮不纳入（§6 记为后续独立批次候选） |
| Game.Presentation 表现层 + BattleFlowStateMachine | iml 已有 `BattleUiStateMachine`（`iml/src/Game.Godot/UI/Battle/BattleScreen.cs:67`）但位于 Game.Godot 内无 .NET 单测；迁移属架构级重构，不做（§6） |
| CI | 两仓皆无，无物可借鉴 |

## 3. 切片 1：DeferredPersistence 合并写 + 快照去重（移植 jyxr；失败重试价值分级见 3.3）

### 3.1 解决的 iml 真实缺口

- `iml/src/Game.Godot/Bootstrap/Game.cs:142-158` `Game.PersistProfile()` 为唯一显式 profile 写入口（调用点：`iml/src/Game.Godot/Bootstrap/GameFlow.cs:16/:45/:52/:94`、`MapScreen.cs:96`、`SaveSlotSelectionPanel.cs:166`，本会话 grep 确认）。现状：每次触发都全量序列化 + 写盘，**即使 profile 快照与上次完全相同**（地图交互完成即触发，MapScreen.cs:96 在自动存档路径上）——去重免写是主收益之一。
- **退出路径不属缺口**：iml 已有 H6 收口——`iml/src/Game.Godot/Bootstrap/GameFlow.cs:89-107` `TryPersistProfileForExit` 对退出路径失败可见（:99-106 `UIRoot.ShowSuggestion` 提示并取消退出），守卫登记于 `iml/docs/architecture/architecture-guards.md:117`，验收记录 G6（`iml/docs/architecture/framework-acceptance-report.md:33`）已实测"成功→失败可见→恢复"序列。真实的失败静默窗口是**其余 fire-and-forget 调用点**（GameFlow.cs:16/:45/:52、MapScreen.cs:96、SaveSlotSelectionPanel.cs:166——写失败仅记日志返回 null，`Game.cs:153-157`，失败更新等下一次触发）与进程崩溃窗口；本切片不以"退出丢数据"为卖点。
- 报告 §1.4 自认缺口："五个 Store 的写入路径无单元测试"（Game.Tests 不引用 Game.Godot）。jyxr 的解法是把合并/去重/重试逻辑做成纯 .NET 类放应用/基础设施层——iml 的 `test/Game.Tests/Game.Tests.csproj:27` 已引用 Game.Infrastructure，移植类可直接单测（AtomicFileWriterTests 同款路径）。
- 设置类连续写：**滑条在 SystemPanel 而非 BattleScreen**——`iml/src/Game.Godot/UI/System/SystemPanel.cs:253-265` `OnBattleSpeedMultiplierChanged` 由 HSlider `ValueChanged`（:145）驱动，每跨一个整数步进（1-5）即 `SaveSettings` → :222 `_settingsStore.Save(...)`（:259-261 有同值早退，拖动跨档即多次写盘）；`iml/src/Game.Godot/UI/Battle/BattleScreen.cs` 仅有两个离散开关写盘点（:2504 `ToggleSpeedUp`、:2540 自动战斗开关，:2613 `SaveBattleSettings`），无滑条路径。

### 3.2 jyxr 参考实现（固定 commit 链接）

- 类本体：https://github.com/jyx-remake/jyxr/blob/b7ceb6cf47a0ab626171d9b24bf80c934b6c0124/src/Game.Application/DeferredPersistence.cs#L4-L31 （`Update` 记快照、`IsDirty` 相同即免写、`FlushIfDue` 1 秒限频、`Flush` 失败保留 dirty 自动重试）
- 测试：https://github.com/jyx-remake/jyxr/blob/b7ceb6cf47a0ab626171d9b24bf80c934b6c0124/tests/Game.Tests/DeferredPersistenceTests.cs#L7-L65 （突发合并、回退免写、ManualClock 故障重试三用例）
- 宿主接线参照：https://github.com/jyx-remake/jyxr/blob/b7ceb6cf47a0ab626171d9b24bf80c934b6c0124/src/Game.Godot/Persistence/ProfilePersistenceCoordinator.cs#L29-L66 （TryPersist 失败容忍）。**jyxr 侧机制分工（移植时勿错配）**：profile 路径在 jyxr 是协调器内手工快照去重（`ProfilePersistenceCoordinator.cs:36` `if (snapshot == _savedSnapshot) return;`），`DeferredPersistence` 类实际仅用于 settings（`UserSettingsService.cs:8/:14/:20-21/:44` 持有，由 `ProfilePersistenceCoordinator.cs:40/:51` 的 `Flush()`/`FlushIfDue()` 驱动）——非死代码，但两条路径机制不同。周期检查点 :43-52 为可选扩展，iml 初版不引入帧循环驱动，维持"显式边界触发"纪律（`iml/src/Game.Godot/Bootstrap/Game.cs:138-141` 文档约定）

### 3.3 最小文件范围

1. 新增 `iml/src/Game.Infrastructure/Persistence/DeferredPersistence.cs`（~35 行移植；.NET 10 内置 `TimeProvider`，`iml/engine-free-rpg.csproj:3` targets net10.0；类注释如实声明"限频重试、不承诺跨进程持久性"）。
2. 新增 `iml/test/Game.Tests/Persistence/DeferredPersistenceTests.cs`（移植 jyxr 三用例 + ManualClock）。
3. 修改 `iml/src/Game.Godot/Bootstrap/Game.cs`：静态 `DeferredPersistence<string>`；`PersistProfile()` 序列化快照 → `Update(json)` → `Flush()`（同步接线）。**该接线下 profile 主路径收益=相同快照去重免写**（Update 相同值 → `IsDirty=false`，Flush 为 no-op）**+ 去重/合并逻辑纯 .NET 可单测**；"失败保留重试"在此同步接线下的增量≈0——失败后下一次显式触发天然重写，与现状等价（退出路径失败已由 H6 收口可见，见 §3.1）。写委托仍调 `new LocalProfileStore().SaveCurrentProfile()`（二次序列化开销可忽略，profile 为 KB 级；如需避免，可给 LocalProfileStore 增加内部 `SaveJson(string)` 复用同一 AtomicFileWriter 路径）。**不放宽 H9**：写盘仍走 AtomicFileWriter，`src/Game.Godot/Persistence/` 禁直写不变（守卫 `iml/docs/architecture/architecture-guards.md:120`）。
4. （同切片可选拓展，可单独决策；"失败保留重试/1 秒限频"的真实价值所在）设置写盘点改经 `DeferredPersistence<UserSettingsRecord>`（写委托 `_settingsStore.Save`）：高频点为 `iml/src/Game.Godot/UI/System/SystemPanel.cs:253-265` 滑条 `OnBattleSpeedMultiplierChanged`（→ :222 `_settingsStore.Save`），离散开关为 `BattleScreen.cs:2504/:2540`（→ :2613 `SaveBattleSettings`）；接入后需提供 `FlushIfDue` 驱动（显式边界或后续周期检查点），失败写保留 dirty 自动重试。不引入则现状不变。

预计改动 ≤4 文件（必做项 3 个），无场景/tscn 改动。

### 3.4 验收矩阵

独立场景行为验证（命令行/自动）：

| # | 验证 | 命令/方法 | 通过标准 |
|---|---|---|---|
| A1 | 新类单测 | `dotnet test iml/test/Game.Tests/Game.Tests.csproj --nologo --filter "FullyQualifiedName~DeferredPersistence"` | 全绿（≥3 用例：突发合并、相同快照免写、失败保留重试） |
| A2 | 存档回归 | 同上 `--filter "FullyQualifiedName~AtomicFileWriter|FullyQualifiedName~GodotPersistence"` | 11/11 不回归（静态盘点：`iml/test/Game.Tests/Persistence/AtomicFileWriterTests.cs` 10 个 `[Fact]/[Theory]` + `ArchitectureSourceBoundaryGuardTests.cs:462` 守卫 1 个；执行后数字可能因 Theory 展开变化） |
| A3 | 架构守卫 | 同上 `--filter "FullyQualifiedName~Architecture"` | ≥49/49（H9-H11 不放宽） |
| A4 | 宿主构建 | `dotnet build iml/engine-free-rpg.csproj -v q --nologo` | 0 警告 0 错误 |
| A5 | 宿主验收 | `iml/scripts/run-framework-smoke.ps1`（:73 校验 3 个 marker：`FRAMEWORK_SMOKE_OK`/`BATTLE_SETTLEMENT_SMOKE_OK`/`FRAMEWORK_DIAGNOSTICS_OK`）；`--dev-action=persistence-acceptance` 单独直跑，由调用方直接断言 exit=0 与 `PERSISTENCE_ACCEPTANCE_OK`（DevTestScene.cs:680 输出）——该 marker **不在** smoke 脚本校验列表内 | smoke exit=0 三 marker 齐全；persistence-acceptance exit=0 + `PERSISTENCE_ACCEPTANCE_OK`；临时根无 `*.tmp-*` 残留；真实用户目录前后 `ls -l` 逐行 diff 一致（沿用报告 §1.3 方法） |
| A6 | 去重行为观察 | persistence-acceptance 临时根内连续两次 PersistProfile 后 `profile.json` mtime | 第二次相同快照不更新 mtime（或以单测断言等价语义） |

GUI 目检（人工，与 A 组分开执行）：

| # | 验证 | 通过标准 |
|---|---|---|
| G1 | 存/读档、自动存档、退出流程 | 行为无感知变化；读档数据正确 |
| G2 | 退出后检查真实用户目录 `saves/profile.json` | 内容与内存 profile 一致且 JSON 完整可解析（有 profile 变化时 mtime 更新；去重后相同快照 mtime 不更新属预期，避免假红） |

## 4. 切片 2：`.cs/.gd` ↔ `.uid` 配对校验接入编辑器检查入口（移植 jyxr；优先级高于切片 1——兼为现存缺陷修复）

### 4.1 解决的 iml 真实缺口（含本会话实测基线）

- iml 仓库大量 `.uid` 文件（Godot 4.6 侧 C#/GDScript 脚本身份文件，如 `iml/addons/jyxr_tools/jyxr_tools_plugin.gd.uid`）。删除/改名脚本文件会产生孤儿 `.uid` 或缺失 `.uid`，引擎重新生成 id 可能使场景/资源引用静默失效。iml 现有脚本/守卫均无该检查（grep `scripts/ tools/` 仅命中无关的临时目录命名与一个无关 .uid 文件；唯一 .uid 相关代码是 `addons/godot_dotnet_mcp/plugin/runtime/user_tool_maintenance_service.gd:357-358` 的备份/恢复，不构成校验能力）。
- **本会话实测（2026-11-12，Python 配对扫描 iml `src/` + `addons/`）**：孤儿 `.uid`（有 .uid 无对应脚本）**19 个**——`addons/godot_dotnet_mcp`×4（`tools/script_tools.gd.uid`、`tools/system/_test_diag.gd.uid`、`_test_impl_minimal.gd.uid`、`_test_impl_typed.gd.uid`）、`src/Game.Application`×3（ApplicationStoryRuntimeHost/NullRuntimeHost/WorldDataLoader）、`src/Game.Content/Loading`×1（DefinitionMaterializer）、`src/Game.Core`×9（Event/XianxiaEventPool + Story/×8）、`src/Game.Godot`×2（Bootstrap/GodotWorldDataInitializer、Story/GodotStoryRuntimeHost）；其中 Godot 宿主层之外 13 个。缺失侧（有脚本无 .uid）项目源码为 0（扫描唯一命中为 `.tools/node-portable/.../Find-VisualStudio.cs`，属工具自带 node_modules，不在项目范围）。
- **引用核查**：19 个孤儿 uid 值（`uid://38t0i0wimppm` 等）对 `.tscn/.tres/.cs/.gd/.cfg/.json/.md`（排除 `.uid`/`.git`/`.godot`/`bin`/`obj`/`.tools`/`legacy_scenes`）`grep -E` 全文检索**零命中**（exit 1），删除不破坏任何引用。
- jyxr 将其登记为例行验证步骤：https://github.com/jyx-remake/jyxr/blob/b7ceb6cf47a0ab626171d9b24bf80c934b6c0124/AGENTS.md#L50 （:49 为说明行"新增或删除 Godot C# 文件后检查配对的 .uid"；jyxr 原脚本默认只扫 `src/Game.Godot`，`tools/ValidateGodotScriptUids.ps1:3-6`，其实测配对干净）。
- 接入点与 iml 既有编辑器检查入口同构：H11 明文允许"新增执行点必须显式更新本守卫（只收紧）"（`iml/docs/architecture/architecture-guards.md:122`；H11 当前白名单 `executeCount == 2` 断言于 `iml/test/Game.Tests/Architecture/ArchitectureSourceBoundaryGuardTests.cs:569-571`）。

### 4.2 jyxr 参考实现

- https://github.com/jyx-remake/jyxr/blob/b7ceb6cf47a0ab626171d9b24bf80c934b6c0124/tools/ValidateGodotScriptUids.ps1#L1-L43 （43 行：递归 `.cs` 与 `.cs.uid` 双向集合差，孤儿/缺失分别 `Write-Error` 列出，exit 0/1；忽略 `.godot/bin/obj/android`）

### 4.3 最小文件范围

0. **前置清理（第 0 步，先于 A1 基线）**：删除 §4.1 实测的 **19 个现存孤儿 `.uid`** 并在本文档或开发日志记录清单（含各 uid 值）；删除前逐个确认引用为零（本会话已全量核实，见 §4.1 第三条）。不先清理则 4.4-A1 必红。注意其中 4 个位于 `addons/godot_dotnet_mcp`（MCP 工具插件目录），同样零引用，一并纳入（若该插件由外部工具更新，清理时单独记录来源）。
1. 新增 `iml/scripts/validate-godot-script-uids.ps1`（移植；**`$SourceRoots` 默认 `iml/src` 全部子层 + `iml/addons`**——仓库根即 Godot 工程根（iml AGENTS.md），非 Godot 宿主层（Game.Application/Core/Content）同样会生成 `.uid`，且实测其中已有 13 个孤儿，沿用 jyxr 原脚本默认只扫 `src/Game.Godot` 会把这 13 个漏在检查外；除 `.cs` 外同时校验 `.gd` ↔ `.gd.uid`；忽略 `.godot`、`bin`、`obj`、`.tools`）。
2. 修改 `iml/addons/jyxr_tools/jyxr_tools_plugin.gd`：新增第三个固定按钮「UID 配对校验」，`OS.execute` 调 `powershell -NoProfile -ExecutionPolicy Bypass -File <project>/scripts/validate-godot-script-uids.ps1`，状态文本 exit= 驱动（与现有两按钮同模式，脚本头常量登记）。
3. 修改 H11 守卫测试（`EditorToolsEntry_ExecutesOnlyRegisteredValidators`）：OS.execute 白名单 2→3，登记新命令全文；文案/handler 断言同步。
4. 修改 `iml/docs/local-development-environment.md`「Editor Tool Entry (jyxr_tools)」小节：登记第三按钮 + CLI 等价命令。
5. 修改 `iml/docs/architecture/architecture-guards.md` H11 行：登记第 3 处执行点（只收紧）。

预计改动 ≤5 文件 + 第 0 步删除 19 个 .uid。若希望本轮不动编辑器 GUI，可降级为仅脚本 + 文档登记（CLI 专用），H11 无需变更——作为备选记入 limitations。

### 4.4 验收矩阵

独立场景行为验证：

| # | 验证 | 命令/方法 | 通过标准 |
|---|---|---|---|
| A1 | 基线绿 | **第 0 步（删 19 个现存孤儿 .uid）执行后**运行 `powershell -NoProfile -ExecutionPolicy Bypass -File iml/scripts/validate-godot-script-uids.ps1` | exit 0，"complete and paired"（第 0 步未执行时本项必红：现存 19 孤儿） |
| A2 | 负例-孤儿 | 临时新建 `X.cs.uid` 无对应 `.cs` | exit 1 且列出 orphan 清单；恢复后 exit 0 |
| A3 | 负例-缺失 | 临时删除一个既有 `.cs.uid` | exit 1 且列出 missing 清单；恢复后 exit 0 |
| A4 | GDScript 加载 | `godot --headless --check-only --script res://addons/jyxr_tools/jyxr_tools_plugin.gd`（若纳入按钮改动） | exit 0 无解析错误（沿用报告 §3.3 探针方法） |
| A5 | H11 守卫 | `dotnet test ... --filter "FullyQualifiedName~EditorToolsEntry"` | 1/1 通过（3 处白名单） |
| A6 | CLI 等价 | 编辑器内命令与 A1 同参实跑 | 结果一致 |

GUI 目检（人工）：

| # | 验证 | 通过标准 |
|---|---|---|
| G1 | 编辑器工具栏第三按钮 | 可见，点击后状态文本显示 `exit=0` |
| G2 | 编辑器内负例 | A2 状态下按钮显示 `exit=1` + 前 6 条问题行（沿用报告 §3.4 的"编辑器内负例"缺口，本切片一并补流程） |

## 5. iml 既有宿主工具的遗留验收缺口：jyxr 无对应，需 iml 自行补（无需/不能借鉴）

host-tooling-improvement-report.md §6 中下列缺口，在 jyxr@b7ceb6cf 中均无对应实现（无自动化 UI 测试、无 release 门禁实机验证设施、无降级故障注入、无编辑器插件），明确**无需借鉴**，属 iml 侧自行执行项：

1. 诊断面板 GUI 手动目检（渲染文本、刷新、敏感信息检索）——人工步骤；jyxr 无面板。
2. release `consoleEnabled=false` 实机观察——jyxr 门禁代码路径与 iml 等价（jyxr ConsolePanel.cs:24-28 vs `iml/src/Game.Godot/UI/System/SystemPanel.cs:419` 门禁），无新参考价值；建议 iml 以 `--dev-action=framework-smoke`（隔离根）+ 一次 release 配置实机启动目检覆盖。
3. 聚合器降级路径故障注入演练——jyxr 仅有 TryPersist 式 catch（ProfilePersistenceCoordinator.cs:62-66），无面板分段降级对应物；iml 侧可在临时根注入坏 JSON 后跑 framework-smoke 观察单段降级输出。
4. 编辑器两按钮 GUI 手动点击目检与编辑器内负例——jyxr 无编辑器入口；切片 2 的 G2 提供了第三按钮的负例流程样板，两既有按钮仍需同法人工目检。

## 6. 明确不纳入范围

- GameSession/规则内核、战斗规则与 AI 改动（iml 战场系统另有重建计划）。
- jyxr Mod 系统、启动器、ZIP 导入（最新 commit 主题）、`mods/patches/PCK` 协议、移动端生命周期持久化、20 存档槽与快速存档。
- 发布导出管线（ExportGame.ps1/exporting.md）——记为后续独立批次候选，不与宿主工具切片混做。
- Game.Presentation 层迁移、剧情素材、SDK 版本矩阵、热更新、全仓重构。
- jyxr 源码本地副本：仅临时目录只读查阅，不入库、不执行其脚本。

## 7. 文档导航

- 宿主工具现状与缺口：[host-tooling-improvement-report.md](host-tooling-improvement-report.md)
- 守卫规则（H9/H10/H11 登记）：[architecture-guards.md](architecture-guards.md)
- 编辑器工具入口文档：[../local-development-environment.md](../local-development-environment.md)
- 持久化当前基线：[current-baseline.md](current-baseline.md)
