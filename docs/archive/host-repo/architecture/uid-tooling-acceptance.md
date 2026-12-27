# UID 工具切片交付验收记录（2026-11-12）

> 性质：本批交付验收文档（切片 2：`.cs/.gd` ↔ `.uid` 配对校验）。事实记录，不新增规范；守卫登记仍在 [architecture-guards.md](architecture-guards.md)。
> **通过状态：false** —— 唯一原因见 §1：编辑器 GUI 点击目检（方案 §4.4 G1/G2）在本环境无法执行。除此之外的全部可自动化验收项均为通过（见 §3-§5），无已知功能缺陷。
> 参考来源：[jyxr-feature-reference-plan.md](jyxr-feature-reference-plan.md) §4（jyxr@b7ceb6cf，GPL-3.0，仅学习设计，未复制代码，声明见 §7）。
> 过程记录：[../dev-logs/2026-11-script-uid-pairing.md](../dev-logs/2026-11-script-uid-pairing.md)。

## 1. 通过状态=false 的原因（未验项）

| # | 未验项 | 原因 | 已有证据边界 |
|---|---|---|---|
| 1 | 编辑器第三按钮「UID配对校验」真实点击目检（方案 §4.4 G1/G2：按钮可见、点击后状态文本显示 `exit=0`/`exit=1` + 问题行、WARNING 行上屏） | 本环境无 GUI 点击工具，不可验证 | R4 守卫单测（静态接线）、R5 解析、R6 插件加载（headless 编辑器实机）全绿；**不构成**点击验收 |

上述项完成后本状态方可改 true；改判时须在本文件追加人工目检记录，不改写本节历史。

## 2. 实际实现（交付清单）

切片 2（UID 配对校验）完成并连续两轮审查通过（approved）。核实宿主编译范围（仅根目录 engine-free-rpg.csproj 用 Godot.NET.Sdk 且只编译 src/Game.Godot，其余六层为 Microsoft.NET.Sdk 纯 .NET 库），实现只读校验脚本；逐一核对并删除 19 个现存孤儿 .uid（零功能引用，清单见 §6）；插件新增第三固定按钮并同步 H11 守卫（显式登记非放宽）；审查唯一非阻断观察（按钮状态栏不显示 WARNING 行）已按既有美术按钮 `_run_art_validation` :247 同款模式修复，审查方独立复跑 R1/R3/R4/R5/R6 全绿并核实修复与守卫收紧性。

交付文件：

- 新增 `iml/scripts/validate-godot-script-uids.ps1`（只读校验器，ASCII-only，PS 5.1 兼容）
- 新增 `iml/scripts/test-validate-godot-script-uids.ps1`（临时 fixture 测试，18 断言）
- 修改 `iml/addons/jyxr_tools/jyxr_tools_plugin.gd`（第三固定按钮 + `_run_uid_validation`）
- 修改 `iml/test/Game.Tests/Architecture/ArchitectureSourceBoundaryGuardTests.cs`（H11 白名单 2→3，显式登记命令全文/按钮/handler）
- 修改 `iml/docs/architecture/architecture-guards.md`（H11 行登记第 3 处执行点，保留 2026-11-10 建立记录）
- 修改 `iml/docs/local-development-environment.md`（Editor Tool Entry 第三按钮 + CLI 等价命令）
- 新增 `iml/docs/dev-logs/2026-11-script-uid-pairing.md`（过程记录，孤儿清单）
- 删除 19 个孤儿 `.uid`（§6 清单）

## 3. 实际命令与结果

| # | 验证 | 命令 | 结果 |
|---|---|---|---|
| R1 | 真实仓库 CLI | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/validate-godot-script-uids.ps1` | exit 0，`792 script(s), 792 uid file(s), 0 error(s), 0 warning(s)`（审查方多轮复跑一致） |
| R2 | 真实孤儿负例 | 校验器 `-ProjectRoot <仓库外临时副本>`（副本内按 dev-log §1 记录的 19 个 uid 值还原孤儿；仓库未动） | exit 1，恰 19 条 `ORPHAN_UID`、811 uid file(s)；审查方 robocopy 副本独立复现同结果 |
| R3 | fixture 套件 | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/test-validate-godot-script-uids.ps1` | exit 0，18 passed / 0 failed（合法配对、孤儿、宿主层缺失 `.uid`、`.gd` 缺失、纯 .NET 层放行、bin/obj/.godot/.tools 排除、shader sidecar 出范围、源根缺失、不存在根、空格+Unicode 路径、外部工作目录一致） |
| R4 | 聚焦守卫测试 | `dotnet test test/Game.Tests/Game.Tests.csproj --nologo --filter "FullyQualifiedName~EditorToolsEntry"` | exit 0，1/1 通过；守卫断言 `executeCount == 3`（ArchitectureSourceBoundaryGuardTests.cs:575）+ 第三按钮文案 :558 + 命令全文常量 :570 + `exit=` 驱动 :581 |
| R5 | 插件解析 | `D:/Godot_v4.7.2_mono_win64/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . --check-only --script res://addons/jyxr_tools/jyxr_tools_plugin.gd` | exit 0，无解析错误 |
| R6 | 插件加载 | 同一 CLI `--headless --editor --path . --quit` | exit 0、stderr 0 行、SCRIPT ERROR 计 0、first_scan_filesystem（含插件初始化）与 loading_editor_layout 均 DONE；跑后 `-newermt` 复核 0 个 `.uid` 变动、配对仍 792/792/0 |
| R7 | 隔离 framework smoke | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/run-framework-smoke.ps1 -GodotPath <上述控制台 CLI 绝对路径>` | exit 0；`FRAMEWORK_SMOKE_OK readiness=32/32` + `BATTLE_SETTLEMENT_SMOKE_OK` + `FRAMEWORK_DIAGNOSTICS_OK readiness=32/32 pending=0`；user:// 落隔离临时根 |
| R8 | 全量 build/test | 由既有脚本执行（本批验收会话未重复跑） | 见 §5 |

使用命令（日常入口，与编辑器按钮共享同一实现与退出码语义）：

```powershell
# UID 配对校验（只读；exit 0=配对完整，exit 1=存在缺失/孤儿）
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/validate-godot-script-uids.ps1
# fixture 测试（临时目录自建自清，仓库零写入）
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/test-validate-godot-script-uids.ps1
```

编辑器入口：jyxr_tools 工具栏第三按钮「UID配对校验」（执行与 R1 同参同实现的固定命令；状态文本由 `exit=` 驱动，每次点击重新执行，不读旧结果）。

## 4. 独立复核（审查结论，2026-11-12 第三轮）

三轮审查均 approved。末轮独立复核要点：

- **状态冻结核实**：关键文件 mtime+字节数逐比对与上轮一致（jyxr_tools_plugin.gd 13504B、validate-godot-script-uids.ps1 7335B、test-validate-godot-script-uids.ps1 12212B、ArchitectureSourceBoundaryGuardTests.cs 27645B 等）；`find addons/jyxr_tools scripts test/Game.Tests/Architecture docs/dev-logs -newermt '2026-11-12 02:30'` → 0 个文件。
- **本轮实跑复现**：R1 exit 0（792/792/0）；独立 Python -I 复扫 scripts=792/uids=792/orphans=0/missing=0；R3 18/18；R4 1/1；R5 exit 0；R6 exit 0、SCRIPT ERROR 0/0、跑前跑后 828 个 `.uid` 路径 diff 为空。
- **孤儿删除安全**：19 个孤儿路径逐一 Test 全部不存在；19 个 uid 值全仓 grep（排除 .git/.godot/bin/obj/.tools/node_modules 与 *.uid）非 .md 功能性命中为 0。
- **守卫未弱化**：H11 断言对当前插件源码继续成立（计数 3 + 文案 + 命令全文 + exit= 驱动），属显式登记非放宽。
- **R7 不重跑的覆盖论证**（源码核实成立）：`run-framework-smoke.ps1:55` 以 `--headless` 启动游戏场景、无 `--editor` 标志，`@tool` EditorPlugin 不在 smoke 执行路径，故 WARNING 过滤修复（仅编辑器状态栏行过滤）不影响 R7 覆盖。
- **结论（原文）**："扫描范围、.NET 库与 Godot 脚本区别、孤儿引用安全及实际删除清单、Unicode/空格/退出码负例、固定命令接线、H11 保护未弱化——全部在本轮以实跑+实读重新确认通过，R1/R3/R4/R5/R6 本轮全绿。无确定问题阻断，验收通过。"

## 5. 构建与测试（脚本执行，三轮）

数字取自既有构建/测试脚本输出（验收会话未重复执行；构建= `dotnet build` 全解决方案，测试= `dotnet test` 三测试套件）：

| 轮次 | build 退出码 | build 结果 | tests 退出码 | tests 结果 |
|---|---|---|---|---|
| round=1 | 0 | 0 个警告 0 个错误 | 0 | 939 通过 0 失败（Game.Tests 928、StoryDsl.Runtime.Tests 9、StoryDsl.DetectiveConsumer.Tests 2） |
| round=2 | 0 | 0 个警告 0 个错误 | 0 | 同上 939 通过 0 失败 |
| round=3 | 0 | 0 个警告 0 个错误 | 0 | 同上 939 通过 0 失败 |

聚焦守卫测试（R4）为验收会话实跑；全量数字不重写、不宣称由本会话产生。

## 6. 清理清单

已删除文件（删除前逐一核对：①脚本体不存在 ②UID 内容核读 ③全仓引用扫描零功能命中；唯一命中为方案文档记录性提及）：

| # | 孤儿文件（相对 `iml/`） | uid 值 |
|---|---|---|
| 1 | `addons/godot_dotnet_mcp/tools/script_tools.gd.uid` | `uid://38t0i0wimppm` |
| 2 | `addons/godot_dotnet_mcp/tools/system/_test_diag.gd.uid` | `uid://dw7mp6cudrcj7` |
| 3 | `addons/godot_dotnet_mcp/tools/system/_test_impl_minimal.gd.uid` | `uid://cebdxxm7mmy2o` |
| 4 | `addons/godot_dotnet_mcp/tools/system/_test_impl_typed.gd.uid` | `uid://7posuqrsr8sr` |
| 5 | `src/Game.Application/ApplicationStoryRuntimeHost.cs.uid` | `uid://cjvbkx2x0kmvh` |
| 6 | `src/Game.Application/NullRuntimeHost.cs.uid` | `uid://bit8ey1f504mv` |
| 7 | `src/Game.Application/WorldDataLoader.cs.uid` | `uid://dxylmhyln2ahi` |
| 8 | `src/Game.Content/Loading/DefinitionMaterializer.cs.uid` | `uid://dsjneebtke1ut` |
| 9 | `src/Game.Core/Event/XianxiaEventPool.cs.uid` | `uid://ct4b11xgone6c` |
| 10 | `src/Game.Core/Story/ExpressionEvaluator.cs.uid` | `uid://cknyg5yvjkc46` |
| 11 | `src/Game.Core/Story/IRuntimeHost.cs.uid` | `uid://brfl8ry6ku4a3` |
| 12 | `src/Game.Core/Story/StoryModels.cs.uid` | `uid://c1xph2vbouwex` |
| 13 | `src/Game.Core/Story/StoryRuntime.cs.uid` | `uid://bq4do0rq55hua` |
| 14 | `src/Game.Core/Story/StoryRuntimeException.cs.uid` | `uid://cmkrw2e1b6uif` |
| 15 | `src/Game.Core/Story/StoryRuntimeSession.cs.uid` | `uid://cwidnj7sfpjah` |
| 16 | `src/Game.Core/Story/StoryScriptJson.cs.uid` | `uid://bplejxmfg71j2` |
| 17 | `src/Game.Core/Story/StoryScriptJsonParser.cs.uid` | `uid://bx10cr5h3qbs3` |
| 18 | `src/Game.Godot/Bootstrap/GodotWorldDataInitializer.cs.uid` | `uid://c7uv6a0g1sndg` |
| 19 | `src/Game.Godot/Story/GodotStoryRuntimeHost.cs.uid` | `uid://bwbnu13hs63rf` |

来源备注：#1-4 位于 `godot_dotnet_mcp`（外部工具维护的插件，`project.godot:50` 未启用该插件），单独记录来源；其余 15 个为脚本删除/改名遗留。存活脚本 `.uid` 值零修改、零生成（多次 `-newermt` 复核 + 审查方 mtime 直方图/清单 diff）。

临时产物清理（本批自建自清，均实证不存在）：

- `D:/proj/iml/_tmp_uidscan/`（基线扫描与 R2 prestate 副本）——已删除，`ls -d` 确认不存在；
- fixture 套件临时根（`%TEMP%/iml-uid-fixture-*`，含空格+Unicode 目录名）与 `_validator-*.log`——由 `test-validate-godot-script-uids.ps1` 末尾自行删除（R3 exit 0 含清理步骤）；
- 本批 R7 smoke 临时根 `%TEMP%/iml-framework-smoke-7d7164dbce2a4596b1b492b87eff7360`——已删除。注意：`run-framework-smoke.ps1` 的 finally 只还原环境变量、不删临时根，本批按自建自清原则手动删除本批那一个；其余 `iml-framework-smoke-*` 目录为更早会话遗留（mtime 2026-11-10 等），**不属于本批，未动**。

## 7. 参考 GPL 代码未复制声明

- 参考对象：jyx-remake/jyxr 固定 commit `b7ceb6cf47a0ab626171d9b24bf80c934b6c0124`（GPL-3.0）的 `tools/ValidateGodotScriptUids.ps1`（43 行）与 AGENTS.md 例行登记做法。
- 本批仅学习其**设计思想**：脚本↔sidecar 双向集合差、孤儿/缺失分别列出、退出码 0/1、登记为例行验证步骤。`iml/scripts/validate-godot-script-uids.ps1` 与其 fixture 测试为**自行编写**（本项目特有规则：Godot 宿主层/纯 .NET 库区别对待、源根缺失计错、相对路径稳定输出、ASCII-only），未复制 jyxr 代码；未执行 jyxr 仓库的任何 build/script；未将 jyxr 源码入库。
- 与 jyxr 原脚本的实质差异（证明非移植）：扫描范围（iml 全部 src 层 + addons vs jyxr 仅 `src/Game.Godot`）、纯 .NET 层缺失放行规则、源根缺失负例、fixture 测试体系——均为 iml 侧核实后新增。

## 8. 未验证限制（持续有效）

1. **GUI 目检未执行**（通过状态=false 的原因，见 §1）。
2. R2 孤儿负例与 R7 smoke 在 WARNING 过滤修复后未重跑：前者校验器文件此后未变（审查方 mtime+关键行核对）；后者覆盖论证经源码核实（§4）。全量 build/test 本会话未重复执行，数字取自脚本输出。
3. 本仓非 git 仓库，无逐文件值级前后 diff；未篡改证据为零写操作 + `-newermt` 零命中 + 配对计数不变 + 审查方 mtime 直方图。
4. 校验器纯只读：无删除/生成模式。未来孤儿处置按 dev-log §1 三步流程人工执行（脚本不存在 → 引用扫描 → UID 内容核读，仅零引用才删除）；`godot_dotnet_mcp` 目录变更须单独核对来源。

## 9. 范围声明

- **切片 1（DeferredPersistence 合并写 + 快照去重）本批未实施**：grep src/addons/test/scripts 零命中（仅存在于方案文档与本批记录）。不得宣称完成；后续批次按 [jyxr-feature-reference-plan.md](jyxr-feature-reference-plan.md) §3 另行执行。
- 本批零生产代码行为变更：校验器只读、插件仅新增检查按钮、原子存档与运行诊断机制零改动、无版本矩阵。
