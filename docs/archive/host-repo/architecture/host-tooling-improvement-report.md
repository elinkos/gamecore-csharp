# 宿主工具改进事实报告：原子存档写入、只读诊断面板、编辑器检查入口

> 日期：2026-11-10
> 性质：事实汇总报告。汇总同日完成的三批宿主工具改进（原子持久化写入、运行时只读诊断面板、编辑器检查入口）的使用入口、支持范围、测试证据与未完成项。本文不新增规范；架构纪律以 [architecture-guards.md](architecture-guards.md) 为准，逐批实现细节以三篇开发日志为准（见 §0 表格与各节链接）。
> 证据口径：文中"测试证据"均引自任务提供的逐阶段验证记录——三阶段每阶段由脚本执行全量构建/测试并全部通过（build=0、test=0）；撰写本报告的会话只做了文件存在性与源码定位复核（§5），**未重跑任何测试**，不以本会话名义宣称测试结果。
> 路径口径：本文所有仓库路径一律带 `iml/` 前缀（相对工作区 `D:\proj\iml`）；引用的验证命令原文以项目根（`iml/`）为工作目录执行，路径按本文口径改写为 `iml/` 前缀。`user://`、`res://` 为 Godot 引擎虚拟路径，`%APPDATA%` 为 OS 绝对路径，不适用该前缀。

## 0. 三批改进一览

| 批次 | 核心交付物 | 使用入口 | 守卫 | 开发日志 |
|---|---|---|---|---|
| 原子存档写入 | `iml/src/Game.Infrastructure/Persistence/AtomicFileWriter.cs` + 五个 Local*Store 写入点接入 | 自动生效（无用户操作）；验收入口 `--dev-action=persistence-acceptance` | H9 | [iml/docs/dev-logs/2026-11-atomic-persistence-writes.md](../dev-logs/2026-11-atomic-persistence-writes.md) |
| 只读诊断面板 | `iml/src/Game.Godot/Diagnostics/RuntimeDiagnosticsSnapshot.cs` + SystemPanel 第五个诊断按钮 | 运行时系统面板「Framework diagnostics」按钮；CLI 同口径 `--dev-action=framework-smoke` | H10 | [iml/docs/dev-logs/2026-11-runtime-diagnostics-panel.md](../dev-logs/2026-11-runtime-diagnostics-panel.md) |
| 编辑器检查入口 | `iml/addons/jyxr_tools/jyxr_tools_plugin.gd` 两个固定命令按钮 | Godot 编辑器工具栏「内容检查」「美术清单校验」；CLI 等价两条命令 | H11 | [iml/docs/dev-logs/2026-11-editor-check-entry.md](../dev-logs/2026-11-editor-check-entry.md) |

## 1. 原子存档写入（切片 1）

### 1.1 使用入口

- **无用户操作入口，自动生效**：运行时全部本地 JSON 用户数据写入统一经 `iml/src/Game.Infrastructure/Persistence/AtomicFileWriter.cs`（本会话定位确认五个调用点：`iml/src/Game.Godot/Persistence/LocalSaveStore.cs:54`、`iml/src/Game.Godot/Persistence/LocalProfileStore.cs:35`、`iml/src/Game.Godot/Persistence/LocalOnlineIdentityStore.cs:50`、`iml/src/Game.Godot/Persistence/LocalOnlineSettingsStore.cs:40`、`iml/src/Game.Godot/Persistence/LocalUserSettingsStore.cs:35`，均为 `AtomicFileWriter.WriteAllText(absolutePath, json)`）。
- **工具 API**：`AtomicFileWriter.WriteAllText(path, contents[, encoding])` 与 `Write(path, Action<Stream>)`（`iml/src/Game.Infrastructure/Persistence/AtomicFileWriter.cs:24-72`）。写入流程：同目录临时文件 `{目标名}.tmp-{Guid:N}` → `Flush(flushToDisk: true)` → 目标已存在 `File.Replace` / 首次写入 `File.Move`；失败路径先尽力删除本次临时文件再原样抛出，目标旧文件保全。
- **落盘文件**：`user://saves/save-slot-{1..4}.json`、`user://saves/autosave.json`、`user://saves/profile.json`、`user://online-identity.json`、`user://online-settings.json`、`user://settings.json`。
- **验收/诊断入口**：
  - `--dev-action=persistence-acceptance`（`iml/src/Game.Godot/Dev/DevTestScene.cs:327`）：隔离临时用户根内跑真实退出持久化 + 设计内失败路径，输出 `PERSISTENCE_ACCEPTANCE_OK`。
  - `iml/scripts/run-framework-smoke.ps1`：框架 smoke（user:// 重定向一次性临时根）。
- **恢复策略**：未采用 `.bak` 备份（`File.Replace` 备份参数为 null）；替换失败时目标保持原内容即恢复策略，无额外恢复流程需验证。

### 1.2 支持范围

- **在范围内**：运行时用户数据 = 仅五个 `Local*Store`（上列六个落盘文件）。
- **明确排除**：`iml/src/Game.Headless/Program.cs` 的 `--export`（CLI 诊断输出）、`AssetPreviewPanel` 的用户主动导出（user:// JSON/PNG 资源预览）、`DevTestScene` 的 user:// marker（一次性验收 Harness 产物）。
- **原子性边界（如实声明）**：尽力而为——未 fsync 父目录、Windows `File.Replace` 与 POSIX rename 语义有跨平台差异、极端崩溃窗口可能残留 `*.tmp-*`（由下次写入或人工清理）、不创建目标目录；类注释（`iml/src/Game.Infrastructure/Persistence/AtomicFileWriter.cs`）如实记录，不宣称数据库级持久性。

### 1.3 测试证据（引自任务提供的验证记录；本会话未重跑）

- **回归先行**：实现前 `dotnet test iml/test/Game.Tests/Game.Tests.csproj --nologo --filter "FullyQualifiedName~AtomicFileWriter"` → `error CS0234`（命名空间 Game.Infrastructure 不存在 Persistence），失败回归已固化。
- **实现后同过滤**：通过 10/10、0 失败、132 ms（真实磁盘临时目录）；合并过滤 `FullyQualifiedName~AtomicFileWriter|FullyQualifiedName~GodotPersistence_StoresWriteThroughAtomicFileWriter` → 11/11。用例覆盖：首写/覆盖读回/序列化失败×2/写临时中途失败/替换失败/原档保全/临时清理/目录缺失/Godot `GlobalizePath` 正斜杠 + Unicode 路径。
- **守卫负例（实跑）**：临时在 `iml/src/Game.Godot/Persistence/LocalProfileStore.cs` 植入 `File.WriteAllText` → H9 守卫失败；恢复后 `cmp` 字节一致，守卫 1/1 通过。
- **架构守卫**：`dotnet test --filter "FullyQualifiedName~Architecture"` → 47/47（上批基线 46 + H9），0 失败，34 s。
- **宿主构建**：`dotnet build iml/engine-free-rpg.csproj -v q --nologo` → 0 警告 0 错误（6.68 s）。
- **隔离 Godot 验收**：`iml/scripts/run-framework-smoke.ps1` → exit=0（`FRAMEWORK_SMOKE_OK readiness=32/32`、`BATTLE_SETTLEMENT_SMOKE_OK`，user:// 落于一次性临时根）；`--dev-action=persistence-acceptance` → exit=0，`PERSISTENCE_ACCEPTANCE_OK deaths=2 slot=1+auto round=1`，日志含 2×`Exit persistence succeeded` + 设计内失败路径 `reason=persistence-acceptance-failure-path`；临时根内 `profile.json`(199 B)/`save-slot-1.json`(7368 B)/`autosave.json`(7368 B)/`online-identity.json` 全部落盘，`find *.tmp-*` 零命中。
- **真实用户目录零写入**：两次 Godot 运行前后 `%APPDATA%/Godot/app_userdata/照夜天涯/` 的 `ls -l` 逐行 diff 一致，且仍无 `saves/` 目录。
- **脚本全量**：build=0（0 警告 0 错误）；test=0——Game.Tests 926 + StoryDsl.Runtime.Tests 9 + StoryDsl.DetectiveConsumer.Tests 2，全部通过 0 失败。

### 1.4 未完成项 / 限制

- 原子语义的剩余风险（父目录 fsync、备份轮转、temp 残留窗口）按 §1.2 如实声明，未计划在本工具内解决。
- `Game.Tests` 不引用 `Game.Godot`：五个 Store 的写入路径无单元测试；真实落盘由 `--dev-action=persistence-acceptance` 宿主验收覆盖。
- 发布导出未做（不在本批范围）。

## 2. 运行时只读诊断面板（切片 2）

### 2.1 使用入口

- **面板按钮**：系统面板第五个诊断按钮 `%FrameworkDiagnosticsButton`——节点定义 `iml/scenes/ui/system_panel/system_panel.tscn:460`，绑定 `iml/src/Game.Godot/UI/System/SystemPanel.cs:84`，事件接线 `iml/src/Game.Godot/UI/System/SystemPanel.cs:124`，handler `OnFrameworkDiagnosticsPressed` `iml/src/Game.Godot/UI/System/SystemPanel.cs:419`。每次点击重新 `Capture()` 即刷新。
- **渲染方式**：诊断块作为**单条**控制台历史条目内部逐行渲染（`AppendConsoleLines`，`iml/src/Game.Godot/UI/System/SystemPanel.cs:875`），避免 `MaxConsoleLineCount=8` 驱逐 readiness 头部。
- **release 门禁（三重）**：`iml/data/game-config.json:20` `consoleEnabled=false` 时——`ApplyConsoleConfig` 使整行随 `ConsoleVBox` 隐藏、按钮 `Disabled`、handler 首行 `ConsoleEnabled` 门禁直接 return。
- **CLI 同口径**：`--dev-action=framework-smoke`（`iml/src/Game.Godot/Dev/DevTestScene.cs:319`）在 `FRAMEWORK_SMOKE_OK` 之后调用同一聚合器，断言 readiness 段与本次 `Scan()` 一致、settlement pending 段与状态计数一致，输出 `FRAMEWORK_DIAGNOSTICS_OK readiness=x/32 pending=n`。
- **脚本接线**：`iml/scripts/run-framework-smoke.ps1:73` 的 marker 断言数组为 3 项：`FRAMEWORK_SMOKE_OK`、`BATTLE_SETTLEMENT_SMOKE_OK`、`FRAMEWORK_DIAGNOSTICS_OK`（总方案原文"四 marker"未指名第四个 marker，按显式接线如实记为 3 项）。

### 2.2 支持范围

- **八段只读查询**（`iml/src/Game.Godot/Diagnostics/RuntimeDiagnosticsSnapshot.cs:29-39` `Capture()`）：loop、readiness、settlement pending、activities（只读字段，**不调用** `EnsurePeriodReset`）、content world + story、saves 四槽 + 自动存档（CanLoad/FailureReason）、assets。
- **只读纪律**：零 GameState 写入（B4-B6 `HostStateMutationScanner` 守卫持续强制）；只输出计数/状态/内容 id。
- **敏感信息禁入**：不出现访客身份标识与战报签名密钥（H10 守卫 + 负例验证）。
- **降级语义**：八个查询段各自独立 try/catch，失败降级为单行 `{段} unavailable: 异常类型: 消息`（`iml/src/Game.Godot/Diagnostics/RuntimeDiagnosticsSnapshot.cs:45-54`）；`Capture()` 结构上不抛出，按钮 handler 另有 try/catch 兜底——单段失败不影响游戏。
- **段内问题条目**按 `MaxIssueLines=5` 截断并提示 "run Headless --json for the full list"。

### 2.3 测试证据（引自任务提供的验证记录；本会话未重跑）

- **回归先行**：实现前 `dotnet test ... --filter "FullyQualifiedName~RuntimeDiagnosticsSnapshot_ExposesNoIdentitySecrets"` → 失败 1（`RuntimeDiagnosticsSnapshot.cs` 不存在，`File.Exists` 断言）。
- **守卫严格性（实跑发现）**：H10 实现后首次运行捕获聚合器类注释中的被禁标识符字面量（注释同样受约束），改为中文描述后通过 1/1。
- **守卫负例（实跑）**：临时在 settlement 行植入 `Game.OnlineIdentity.GuestId` → 守卫 1 失败并定位 `RuntimeDiagnosticsSnapshot.cs:98`；从备份恢复后 `cmp` 字节一致，复跑 1/1 通过。
- **架构守卫**：`--filter "FullyQualifiedName~Architecture"` → 48/48（46 + H9 + H10），0 失败，37 s（含 B4-B6 零 GameState 写入与会话公开面基线守卫）。
- **宿主构建**：`dotnet build iml/engine-free-rpg.csproj -v q --nologo` → 0 警告 0 错误（10.02 s）。
- **宿主 smoke**：`iml/scripts/run-framework-smoke.ps1` → exit=0，三 marker 齐全（`FRAMEWORK_DIAGNOSTICS_OK readiness=32/32 pending=0`）；聚合器与 Scan/状态计数的一致性断言在 dev-action 内通过（面板与 CLI 共用查询代码的行为级验证）；真实用户目录前后 `ls -l` 逐行 diff 一致。
- **脚本全量**：build=0；test=0——Game.Tests 927 + StoryDsl 9 + 2，全部通过 0 失败。

### 2.4 未完成项 / 限制

- **GUI 手动验收未执行**：面板实际渲染文本（就绪 32/32、pending=0、四槽摘要、资产条数、无身份/密钥字样）未人工目检；源码级约束由 H10 强制。
- **release 实机观察未执行**：`consoleEnabled=false` 下按钮不可见未实际启动验证（代码路径三重门禁已实现）。
- **降级路径未做故障注入演练**：`{段} unavailable: ...` 分支为每段独立 try/catch 的结构保证，未注入真实故障实机验证。
- 聚合器无单元测试（`Game.Tests` 不引用 `Game.Godot`），行为由 `--dev-action=framework-smoke` 宿主验收覆盖。
- 点击按钮有可感知耗时（`GetSnapshot()`/`BuildReport()` 为全量只读投影），仅在面板按钮点击时调用，不在帧循环内。

## 3. 编辑器检查入口（切片 3）

### 3.1 使用入口

- **编辑器工具栏两按钮**（`iml/addons/jyxr_tools/jyxr_tools_plugin.gd:81-89` 构建，`iml/addons/jyxr_tools/jyxr_tools_plugin.gd:168`/`:215` handler）：
  - **「内容检查」**：`dotnet run --project iml/src/Game.Headless/Game.Headless.csproj -- --data <project>/data --json --export <project>/.tools/content-diagnostics.json`，与 `iml/tools/Export-ContentDiagnostics.ps1` 完全同参（该脚本仅是同一 `dotnet run` 的封装）。
  - **「美术清单校验」**：`powershell -NoProfile -ExecutionPolicy Bypass -File iml/scripts/validate-zhaoye-art.ps1`。
- **退出码驱动状态文本**（按钮不自行判定成功）：
  - 内容检查 exit=0 → `内容检查通过 readiness=x/32（exit=0）` + 问题定位行；非 0 → `内容检查失败 exit=N，诊断见 .tools/content-diagnostics.json`（`iml/addons/jyxr_tools/jyxr_tools_plugin.gd:186-209`）。
  - 美术校验 → exit=N + `N asset(s), E error(s), W warning(s)` 汇总 + 前 6 条 ERROR/WARNING 行（`iml/addons/jyxr_tools/jyxr_tools_plugin.gd:228` 起）。
- **四类问题定位**（与实测导出 JSON 键一一对应）：`smoke.storyInvocationIssues`（sourceId@jsonPointer + code + message）、`smoke.battleResultProjectionIssues`（encounterId (battleId) [status] + detail）、`smoke.frameworkReadinessIssues`（[severity] code area: message）、`worldInteractionDiagnostics.issues`（[severity] code ownerId: message）。注：总方案所引 `smoke.frameworkReadiness` 实为顶层 `frameworkReadiness`，按钮按实测结构取数。
- **CLI 等价命令文档**：`iml/docs/local-development-environment.md:145`「Editor Tool Entry (jyxr_tools)」小节（两按钮 + CLI 等价命令 + 当前美术基线）。
- **完整诊断列表**：状态标签截断为前 6 条；完整列表以 `iml/.tools/content-diagnostics.json` 为准。

### 3.2 支持范围

- **仅两条固定命令**：程序名与参数全部为脚本头部常量（`CONTENT_CHECK_PROGRAM/PROJECT/DATA/EXPORT`、`ART_VALIDATION_PROGRAM/SCRIPT`），全文仅 2 处 `OS.execute`（H11 白名单）；不读文件、不拼用户输入、不遍历 res://、不执行任意资源脚本。
- **阻塞式执行**：编辑器在命令期间无响应属预期（内容检查约 20-60 s、美术校验约 60 s）；未做异步进程轮询（Godot 无跨进程 stdout 流式读取的便捷 API，保持阻塞模式）。点击后先渲染"运行中…"两帧再阻塞。
- **退出码语义**（headless 探针实测）：裸程序名经 PATH 解析（`dotnet --version` → exit=0）；非零退出码如实传播（powershell `exit 3` → 3）；程序缺失 → -1（有专门分支提示）。
- 显式不做"动态节点缺失"类场景绑定校验——mapEntries 引用缺失在内容装载期即失败，Headless 诊断 JSON 已覆盖。

### 3.3 测试证据（引自任务提供的验证记录；本会话未重跑）

- **回归先行**：实现前 `dotnet test ... --filter "FullyQualifiedName~EditorToolsEntry_ExecutesOnlyRegisteredValidators"` → `Assert.Contains() Failure`（按钮文案"内容检查"缺失），失败 1。
- **OS.execute 语义探针（临时 GDScript，已删）**：`dotnet --version` → `DOTNET_EXIT=0` 捕获 `10.0.401`；`powershell -Command 'exit 3'` → `PS_EXIT=3`；缺失程序 → `MISSING_EXIT=-1`。
- **GDScript 与编辑器加载**：`--headless --check-only --script res://addons/jyxr_tools/jyxr_tools_plugin.gd` → exit=0 无解析错误；`--headless --editor --quit --path` 加载插件 → exit=0，临时探针命中 `JYXR_PLUGIN_LOAD_PROBE_OK` 1 次（`_enter_tree`/`_build_toolbar` 在真实编辑器二进制内执行），恢复后 `cmp` 字节一致。
- **导出 JSON 实测结构**：`python -I` 解析 `iml/.tools/content-diagnostics.json`——顶层 `frameworkReadiness`（passedCount=32/checkCount=32/issues=0）、`worldInteractionDiagnostics`、`battleResultProjectionCoverage`、`smoke.storyInvocationIssues`/`battleResultProjectionIssues` 确认；首 4 字节无 BOM，`JSON.parse_string` 可直接解析。
- **守卫**：H11 实现后 1/1；`--filter "FullyQualifiedName~Architecture"` → 49/49（48 + H11），0 失败，35 s。
- **CLI 等价验收**：`iml/tools/Export-ContentDiagnostics.ps1` → exit=0，`iml/.tools/content-diagnostics.json` mtime 1794324700→1794325083（已更新）；`iml/scripts/validate-zhaoye-art.ps1` → **exit=1（既有基线，非本批引入）**：`151 asset(s), 3 error(s), 4 warning(s)`——ERROR 为 ui.zhaoye.button/dialogue/panel 的 SHA256_MISMATCH，4 条 WARNING FILE_MISSING_INVENTORY；按钮将如实呈现该失败。
- **脚本全量**：build=0（0 警告 0 错误，10.68 s）；test=0——Game.Tests 928 + StoryDsl 9 + 2，全部通过 0 失败。

### 3.4 未完成项 / 限制

- **编辑器 GUI 手动点击未执行**：按钮 A 显示 exit=0 + readiness 32/32、按钮 B 显示 `151 asset(s), 3 error(s)` 的状态标签渲染需人工目检（本会话以编辑器加载探针 + CLI 等价命令替代）。
- **编辑器内负例未实操**：临时改坏 data JSON → 按钮非零退出码（退出码语义已由 Headless `--game badgame` exit=1 与 powershell exit-3 探针间接证实，未在编辑器内实操）。
- **美术校验 3 个 SHA256_MISMATCH 为既有基线**：本切片只如实呈现，未修改 manifest 哈希；修复与否留给后续内容批次决策。
- 阻塞式执行冻结编辑器 UI 属已知取舍（§3.2）。

## 4. 守卫登记（规则组 H 扩充，2026-11-10）

三批各新增一条源码守卫，登记于 [architecture-guards.md](architecture-guards.md) 规则组 H（`iml/docs/architecture/architecture-guards.md:120-122`），全部按负例先行验证（植入违规 → 守卫失败 → 恢复字节一致 → 通过）：

| ID | 规则要点 | 测试 | 建立时基线 |
|---|---|---|---|
| H9 | `iml/src/Game.Godot/Persistence/` 禁直接文件写入；五个 Local*Store 必须含 `AtomicFileWriter.` 调用 | `GodotPersistence_StoresWriteThroughAtomicFileWriter` | 0 命中；负例实跑验证 |
| H10 | `iml/src/Game.Godot/Diagnostics/` 禁访客身份标识/战报签名密钥/token 字段名；SystemPanel 必含 `FrameworkDiagnosticsButton` + ConsoleEnabled 禁用行；tscn 必含同名节点 | `RuntimeDiagnosticsSnapshot_ExposesNoIdentitySecretsAndStaysBehindConsoleGate` | 0 命中；负例实跑验证（守卫连注释中的字面量也捕获） |
| H11 | `iml/addons/jyxr_tools/jyxr_tools_plugin.gd` 只允许两条固定 `OS.execute`（与 CLI 同参同实现）；按钮文案/handler/`exit=` 驱动状态文本；新增执行点必须显式登记（只收紧） | `EditorToolsEntry_ExecutesOnlyRegisteredValidators` | 2 处 OS.execute；回归先行失败于按钮文案缺失 |

架构守卫总计 49/49 通过（上批基线 46 + H9 + H10 + H11）。

## 5. 本报告会话实际执行的复核

本报告撰写会话未重跑任何构建/测试/Godot 运行；实际执行的只有文件与源码定位复核（2026-11-10，工作目录 `D:\proj\iml\iml`）：

1. 报告目标文件 `iml/docs/architecture/host-tooling-improvement-report.md` 此前不存在（`test -f` → NOT EXISTS），本会话创建。
2. 引用文件存在性检查 8/8 OK（`test -f` 逐一确认）：`iml/src/Game.Infrastructure/Persistence/AtomicFileWriter.cs`、`iml/src/Game.Godot/Diagnostics/RuntimeDiagnosticsSnapshot.cs`、`iml/addons/jyxr_tools/jyxr_tools_plugin.gd`、`iml/scripts/run-framework-smoke.ps1`、`iml/tools/Export-ContentDiagnostics.ps1`、`iml/scripts/validate-zhaoye-art.ps1`、`iml/scenes/ui/system_panel/system_panel.tscn`、`iml/test/Game.Tests/Persistence/AtomicFileWriterTests.cs`。
3. 源码定位复核（`grep -n`）：五个 Store 的 `AtomicFileWriter.WriteAllText` 调用点行号（54/35/50/40/35，与任务提供记录一致）、`iml/data/game-config.json:20` `consoleEnabled: false`、SystemPanel/tscn/DevTestScene/plugin/smoke 脚本各行号（见 §1-§3 引用）。
4. 文档读取：三篇开发日志、`iml/docs/architecture/architecture-guards.md`（H9-H11 于 :120-122）、`iml/docs/architecture/current-baseline.md`（§3.1 2026-11-10 原子写入注记于 :243，顶部"最新更新"含该日期）、`iml/docs/README.md`、`iml/docs/local-development-environment.md`（:145 Editor Tool Entry 小节）。
5. §0-§4 的构建/测试/宿主验收数字全部引自任务提供的逐阶段验证记录，本会话未复跑——报告如实标注证据来源，不以本会话名义宣称测试通过。

## 6. 总体未完成项汇总

| 项 | 归属 | 状态 |
|---|---|---|
| 诊断面板 GUI 手动目检（渲染文本、刷新、敏感信息检索） | 切片 2 | 人工步骤，未执行 |
| release `consoleEnabled=false` 实机观察 | 切片 2 | 代码路径已实现，未实机启动验证 |
| 聚合器降级路径故障注入演练 | 切片 2 | 未执行（结构上每段独立 try/catch、`Capture()` 不抛） |
| 编辑器两按钮 GUI 手动点击目检 | 切片 3 | 人工步骤，未执行 |
| 编辑器内负例（改坏 data JSON → 非零退出码） | 切片 3 | 未实操（退出码语义已由探针间接证实） |
| 美术清单 3 个 SHA256_MISMATCH 基线修复 | 内容批次 | 既有基线，本批只如实呈现，未决策 |
| 发布导出 | 全局 | 未做 |
| 全量测试套件 | 脚本 | 三阶段每阶段由脚本执行并通过（build=0、test=0：Game.Tests 926→927→928、StoryDsl 9+2）；开发会话未单独重跑 |

## 7. 文档导航

- 架构纪律与守卫清单：[architecture-guards.md](architecture-guards.md)
- 持久化当前事实基线（含 §3.1 2026-11-10 原子写入注记）：[current-baseline.md](current-baseline.md)
- 本地开发环境（含 Editor Tool Entry 小节）：[../local-development-environment.md](../local-development-environment.md)
- 逐批事实日志：[iml/docs/dev-logs/2026-11-atomic-persistence-writes.md](../dev-logs/2026-11-atomic-persistence-writes.md)、[iml/docs/dev-logs/2026-11-runtime-diagnostics-panel.md](../dev-logs/2026-11-runtime-diagnostics-panel.md)、[iml/docs/dev-logs/2026-11-editor-check-entry.md](../dev-logs/2026-11-editor-check-entry.md)
