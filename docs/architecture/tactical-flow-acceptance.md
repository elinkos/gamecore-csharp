# 战棋全流程验收报告：部署 → 行动/AI → 终局 → 结算 → 写回 → 返回世界（2026-11）

> 性质：战棋全流程有限验收事实记录（只读，不承载新行为规范；行为规范见 [current-baseline.md](current-baseline.md) §3.4 的 2026-11-12/14 更新段，正确性收口见 [tactical-correctness-acceptance.md](tactical-correctness-acceptance.md)）。状态历程：**调查阶段 passed=false**（宿主层四条链路仅有源码证据、验收报告缺位）→ **四批执行**（复用隔离 Godot harness `--dev-action=battle-host-acceptance`，每批先红后绿）→ **独立复核 approved**（每轮独立重跑 build/聚焦/宿主/冒烟）→ 编排侧全量回归四轮 968→970→970→970 全部通过。本报告只记录实际执行过的命令与输出；未执行项明确标注"未验"。

## 0. 证据层级定义（贯穿全文）

| 层级 | 含义 | 边界 |
|---|---|---|
| **E1 引擎/应用级** | 无头单元/集成测试（Game.Tests，不引用 Game.Godot） | 不涉及 Godot 运行时与宿主 UI |
| **E2 宿主信号级** | headless Godot 场景树内以 `EmitSignal`/构造 `InputEventMouseButton`（经 `BattleBoardView._GuiInput`）触发**生产 handler**；反射仅只读面板私有状态做诊断与选择测试输入 | **不等价真实鼠标事件投递、焦点与画面目检**；不直接改战斗状态、不直接调用 `CompleteBattle`（结算只经生产路径） |
| **E3 真实点击/目检** | 真实鼠标事件投递、焦点、渲染观检 | **未做**——官方 computer-use 能力缺失（node_repl 无 agent 全局、可用 skill 仅面向 web 的 browser-use），属事实约束 |

所有 Godot 运行均经临时根隔离（APPDATA/XDG_DATA_HOME/IML_DEV_USER_ROOT 同指临时目录，脚本内 `user://` marker StartsWith 校验通过），真实用户目录零读写。

## 1. 项级状态总表（证据层级 × 完成/未验/阻断）

| # | 项 | E1 引擎/应用级 | E2 宿主信号级 | E3 真实点击 | 状态 |
|---|---|---|---|---|---|
| 1 | 新战斗部署 | ✓（Deployment/Flow/Completion 套件） | ✓（D1 真实出战面板：必选预选/禁选拒绝/槽位上限/确认返回/面板释放） | 未验 | 完成（E3 未验） |
| 2 | 棋盘选择/六角命中 | ✓（BattleGridTopologyTests 六角拓扑） | ✓（A1 构造 InputEventMouseButton 经 `_GuiInput`→`TryGetCellAt` 多边形命中→编排层移动；内部点→(4,1)+恰一次 CellPressed+棋盘外负例） | 未验 | 完成（E3 未验） |
| 3 | 移动/普通撤销/不可逆后拒绝 | ✓（RollbackMove 族：无触发可撤销、触发器副作用后拒绝） | 部分（A1 经真实 move 按钮+点击提交移动；**宿主撤回按钮路径与撤回日志提示为源码核对**） | 未验 | 完成（撤销宿主按钮路径源码核对） |
| 4 | 技能预览/提交/取消 | ✓（CastSkill 族 20+） | ✓（A2 预览不改引擎状态/取消清空/重开预览/提交格==预览格/事件产出） | 未验 | 完成（E3 未验） |
| 5 | 物品 | ✓（BattleItemUseServiceTests 4） | ✓（A3 真实 BattleItemPanel 两段式，经生产 use_item 命令恰扣一件 2→1） | 未验 | 完成（E3 未验） |
| 6 | AI 连续回合 | ✓（BattleAiTests 决策质量 + 时间轴推进） | ✓（B 自动推进 serial 1→3 + 取消→Cancelled 终态+serial 冻结+零结算；C 引擎 MaxActionCount=5 timeout 先于宿主守卫） | 未验 | 完成（E3 未验） |
| 7 | 死亡收束 | ✓（行动开始/施法中/移动途中/交互/物品/休息致死、死者资源守卫、复活禁用——战术验收报告 §2.2-§2.7 全套件） | ✗（harness 不专门构造致死场景） | 未验 | 完成（仅 E1；宿主致死场景未专门驱动） |
| 8 | 胜/负/超时/投降 | ✓（Surrender/Timeout/Win/Lose 套件 + 未知 outcome 归一 lose） | 部分（A4 投降 lose、C timeout 经生产结算面板恰一次；**宿主屏幕 win 路径未专门驱动**——win 结算由 E1 套件与框架冒烟生产 activity 路径覆盖） | 未验 | 完成（win 宿主屏幕路径未驱动，如实注记） |
| 9 | 结算恰好一次 | ✓（BattleSettlementIdempotencyTests 11） | ✓（A4/D2/E 各段 ledger 单条 completed + 历史按 kind 断言；框架冒烟 entry=1 同 RunId 重放/存档后重放不重复发奖） | 未验 | 完成 |
| 10 | 返回世界 | — | ✓（D2 生产地图入口→模态入口→投降→结算→outcome 返回调用方+模态清空+地图存活+战后 RefreshCurrentMap；E 写回→结果宿主交接） | 未验 | 完成（路由薄壳与剧情层续接执行为源码核对，见 §2.10） |
| 11 | 结算存读档 | ✓（BattleSettlementRecoveryTests 10 + SaveGameTests v46 round-trip，CurrentVersion=46） | ✓（框架冒烟存档→恢复→重放段：history/ledger/outbox 各恰 1） | 未验 | 完成 |
| 12 | 回放基础操作 | ✓（BattleReplayStateRebuilderTests 7 + BattleReplayPlaybackServiceTests 3） | ✓（replay smoke 8/8：真实场景树实例化 battle_report_panel.tscn 驱动生产 handler；重建口径限定为位置/朝向/HP/MP(MpDamage/Rest)/存活） | 未验 | 完成（E3 未验） |
| 13 | 施法 MP 回放重建限制 | ✗ | ✗ | ✗ | **未实施（缓议，声明边界）**——MP 消耗增量不在已存储帧内（`BattleSessionSummaryBuilder.cs:71-83` 只落 Damage/Rest），闭合须扩持久化回放格式，违反现行约束；无修复声明 |

阻断项：**无**。三项历史缺陷均已先红后绿收口并经独立复核证实（§3）；仅存源码核对段（§2.10）与 E3 缺口（§5）。

## 2. 逐项证据明细（本会话实跑；E2 全部经 `scripts/run-battle-host-acceptance.ps1`，Godot 4.7.2 console 绝对路径，SDK pin 4.7.2）

### 2.1 新战斗部署（#1）— E1 + E2(D1)

- E1：`dotnet test --filter "FullyQualifiedName~BattleEncounterDeployment|FullyQualifiedName~BattleEncounterFlow|FullyQualifiedName~BattleCompletionTests"` 等聚焦过滤实测通过（如复核轮 110/110、终态 398/398 内含）。
- E2（D1）：fixture 经生产 `PartyService.Join`（剧情 join 命令同路径）入队两名成员后，经生产入口 `UIRoot.ShowCombatantSelectPanelAsync(battle, forbidden, required)` 打开真实 `CombatantSelectPanel`：必选主角预选；禁选成员卡片 `Disabled`+`OnPressed` 双守卫拒绝；唯一部署位槽位上限拒绝；确认返回恰 `[主角]`；面板从模态层释放。全 PASS（run9 起稳定）。

### 2.2 棋盘选择/六角命中（#2）— E1 + E2(A1)

- E1：六角拓扑几何套件（HexPointy/HexFlat 邻接与距离、SkillTargeting 用拓扑求施法目标、默认 HexPointy）实测通过。
- E2（A1）：构造 `InputEventMouseButton`（非真实鼠标投递）经 `BattleBoardView._GuiInput` → `PressCellAt` → `BattleBoardLayout.TryGetCellAt` 六边形点内多边形 → `CellPressed` → `OnCellPressed` → `BattleInputController.HandleCell` → 编排层移动。实测：六边形内部偏移点 (747,214.8) 解析到 `GridPosition(4,1)` 且英雄移动到位、恰一次 CellPressed；棋盘外点零 CellPressed 且不移动（负例）。

### 2.3 移动/普通撤销/不可逆后拒绝（#3）— E1 + E2(移动)；撤销按钮路径源码核对

- E1：`RollbackMove_RestoresStartPositionAndMovePower`、`RollbackMove_FailsAfterMoveAppliedBattlefieldTriggerEffects`（触发器副作用后拒绝）、`RollbackMove_StillSucceeds_WhenMoveTriggeredNoEffects`、`DefeatedActingUnit_IsRejectedForMoveRollbackCastRestAndEndAction`、`MoveTo_DoesNotChargeZoneCost_WhenTraitIgnoresZoneOfControl` 全过。
- E2：A1 经真实 move 按钮（SelectingMove）+ 点击提交移动到可达格。**未驱动**：宿主"撤回移动"按钮与撤回成功日志提示（`BattleScreen.cs` 撤回仅成功时输出）——源码核对层级，与战术验收报告 §2.1 契约一致（无触发可撤销、有副作用拒绝）。

### 2.4 技能预览/提交/取消（#4）— E1 + E2(A2)

- E1：CastSkill 族（资源/buff/暴击/legend/友伤/MP 钩子等）全过。
- E2（A2）：技能按钮→技能列表→技能框→目标格：首次点击仅预览（引擎零事件、HP 不变）；技能按钮再按取消（清空预览与选中、零提交）；重开后预览恢复；再次点击同格提交且 `cast@TargetPosition == 预览格(5,1)`、引擎事件 15→21。预览/提交由 `BattleInputController.ResolveTargetDecision`（首点 PreviewTargetCell、同格 CommitSkillTarget）承载，实测一致。

### 2.5 物品（#5）— E1 + E2(A3)

- E1：Use 恰扣一件/无适用效果不扣不变形/非本会话库存拒绝/行动前致死保物品 全过。
- E2（A3）：fixture 经生产 `InventoryService.AddItem("玄尘止血草", 2)`（剧情 item 命令同路径）发放；真实 `BattleItemPanel`→物品目标模式→首点预览→再点同格经生产 `use_item` 命令提交，背包恰扣 2→1。

### 2.6 AI 连续回合（#6）— E1 + E2(B/C)

- E1：`BattleAiTests`（Decide_ 技能选择质量 5 + ExecuteTurn_ 服务编排 7）+ 引擎时间轴推进（最高计量条优先、跨回合毒伤）全过。
- E2：B 阶段真实自动战斗按钮 → `ContinueBattleFlowAsync` → PlanAiTurn/ExecuteAiMove/ExecuteAiMainAction 经活动命令桥真实执行（serial 1→3）；取消 `AwaitBattleOutcomeAsync` → 活动 Cancelled 终态 + 推进冻结（serial 3→3）+ 零结算/零历史 + 屏幕释放 + OperationCanceledException 透传。C 阶段：引擎 `MaxActionCount=5`（宿主预算不设防）→ timeout 结局经生产结算恰好一次——引擎上限先于宿主守卫。异常/取消清理：`BattleScreen.CancelRunningBattleActivity`（取消注册回调 + `_ExitTree`）+ `BattleFlowOrchestrator.ContinueBattleFlowAsync` 循环顶 `_activity.CanAcceptCommands` 守卫（`BattleScreen.cs:359-410`、`BattleFlowOrchestrator.cs:375-380`）。

### 2.7 死亡收束（#7）— E1

- 行动开始致死收束、施法途中死亡中止目标循环、复活禁用、移动途中致死中断、交互致死收束、UseItem/Rest 行动内死亡收口、死者怒气/MP/计量条守卫、致死触发器中断——全部在 E1 套件内实测（398 filter 内含）。**宿主 harness 不专门构造致死场景**（E2 缺口如实申报）；死亡契约现行态见战术验收报告 §2 与 current-baseline §3.4。

### 2.8 胜/负/超时/投降（#8）— E1 + E2(A4/C)

- E1：`Surrender_EndsBattleExactlyOnce`、`Complete_AfterSurrender_SettlesLoseWithoutVictorySettlement`、超时族（引擎 timeout 结局 + 无 win 结算）、胜负套件、未知 outcome 归一 lose 并拒绝无结局推断（`BattleScreen` FinishBattle 守卫）全过。
- E2：A4 真实投降按钮 → 生产终局路径 → 结算面板（真实用户闸门）→ 确认 → outcome='lose' 返回 → 活动 Completed 恰一次 + history +1 + ledger 单条 completed + 屏幕释放；C 阶段 timeout 同链路。**宿主屏幕 win 路径未专门驱动**（四段战斗均以投降/超时收束）——win 结算证据为 E1 套件与框架冒烟的生产 activity 路径（`CompleteSmokeBattle` 经 `BattleEngineFactory.CreateActivity` + `activity.Complete()`，不直调结算服务），如实注记。

### 2.9 结算恰好一次（#9）— E1 + E2

- E1：`BattleSettlementIdempotencyTests` 11 用例（同 RunId 同 outcome 只结算一次/部分失败后读档重试不重复/不同 outcome 冲突拒绝/经验、掉落、outbox、历史各自不重复）全过。
- E2：宿主三段各断言 ledger 单条 completed（A4/D2/E）；E 阶段实测生产链对一次遭遇战写两条历史——`completion`（战斗结算，`BattleHistoryService.cs` RecordCompletion）+ `encounter_projection`（遭遇投影，`RecordProjection:125-149` 既定独立条目），按 kind 断言；框架冒烟 `BATTLE_SETTLEMENT_SMOKE_OK entry=1`（同 RunId 生产 activity 重放不重复发奖、存档→恢复→重放后 history/ledger/outbox 各恰 1）。

### 2.10 返回世界（#10）— E2(D2/E) + 源码核对段

- E2（D2）：生产地图入口 `World.ShowMap(mapId)` 确认地图在场 → 生产模态入口 `UIRoot.ShowBattleScreenForOutcomeAsync`（地图/剧情 battle 动作同层入口）→ 投降 → 生产结算 → 面板确认 → outcome 返回调用方；模态清空、`World.CurrentScene`（MapScreen）存活、战后生产 `RefreshCurrentMap` 可重建。
- E2（E）：生产分发链 `Game.BattleEncounterFlowService.RunProjectedBattleAndHandleActionAsync(UIRoot.Instance, 记录适配器, BattleEncounterService.Resolve("smoke_hex_pointy_demo"))`（`GodotActionResultHandler.OpenBattleAsync:281-285` 同入口）——部署服务→真实出战面板→模态战斗→生产结算→`ApplyWriteback`（completion+encounter_projection 双历史 + journal 失利日志 + 无 flow 遭遇 0 条续接 ActionResult）→ 结果宿主交接（记录适配器镜像生产 `ActionResultHostAdapter`，只记录不执行续接）。
- **源码核对段（如实分层）**：`GodotActionResultHandler` 的 action-kind 路由薄壳（`OpenBattleAsync` 分发本体）与续接动作在剧情层内的实际执行——记录适配器按生产缝隙只记录，剧情层续接执行属剧情层证据范围。

### 2.11 结算存读档（#11）— E1 + E2

- E1：`SaveGameService_LoadSave_AutoResumesPendingSettlementWithoutBattleState`、`ContextMissingPendingLedger_Rejects`、`RejectsV45SaveInsteadOfGuessingMissingSettlementContext`、`ResumeFailureThenRetry_CompletesWithoutDuplicates` 等 10 用例 + `SaveGameTests` v46 round-trip（`CurrentVersion=46=BattleSettlementLedgerSaveSlotVersion`）全过。
- E2：框架冒烟 `BATTLE_SETTLEMENT_SMOKE_OK` 存档→`RestoreState`→重放段实测。

### 2.12 回放基础操作（#12）— E1 + E2

- E1：重建器/播放服务 10 用例全过；重建口径如实限定为帧数据可表达的位置/朝向/HP/MP(MpDamage/Rest)/存活。
- E2：replay smoke 8/8——ShowReplay 首帧、'>' 下一帧、'<' 上一帧、伤害帧只扣一次（200→170）、重复选帧幂等、回退恢复初值（170→200）、播完重启回 #1 且无漂移；E3 未验。

### 2.13 施法 MP 回放重建限制（#13）— 未实施（缓议）

- 硬证据：MP 消耗增量不入已存储帧（`BattleSessionSummaryBuilder.ToHistoryEventTrace` 只落 `Damage`/`Rest?.Hp`/`Rest?.Mp`，`battleEvent.Resource` 被丢弃）；闭合只能扩持久化回放格式（违反"不扩新回放格式"约束）。维持展示层边界，无修复声明；同清单尸体 buff 类效果为声明边界（战术验收报告 §2.8/§2.9）。

## 3. 先红后绿收口记录（三处，全部经独立复核证实）

| 缺陷 | 先红（实测反例） | 收口 | 后绿 |
|---|---|---|---|
| F1 取消战斗等待后活动滞留 Running、令牌持续有效 | 宿主验收 B 阶段：`cancellation transitions ... (got Running)`，Godot exit 1（checks=30 fails=2 首跑） | `BattleScreen.CancelRunningBattleActivity`（取消注册回调 + `_ExitTree`，Running/Paused→Cancelled 终态，取消零结算）+ `BattleFlowOrchestrator` 循环顶终态守卫 | run2 起 B 阶段 `(got Cancelled)`，serial 冻结、零结算 |
| F2 `PartyService.Join`→`RebuildSnapshot` 对 shipped 玄岳心法 null skillId 抛 ArgumentNullException（生产 join 路径可达） | run8：`SnapshotBuilder.cs:29`←`GetOrEmpty:96` 崩溃，Godot exit 1 | `AffixResolver.ResolveSkillAffixes` 新增 owningSkillId 参数，null/空 SkillId 的 skill-scoped affix 以拥有者技能 id 补全 self 作用域（同文件 纯阳无极功→纯阳无极功 显式自引用为语义依据）；data 未改 | `CharacterTests` 2 新用例 + run9 起禁选/槽位断言真实执行；聚焦 413/413 |
| F3 中途取消在 `StartBattle` async-void catch 记误导文案 "Battle screen startup failed." | 独立复核源码级发现（多次宿主 run 未触发该窗口，守卫干净返回——非运行时复现，如实标注） | catch 按 `_activity.Phase == Cancelled` 区分文案，其余异常保留原文案；TrySetException 为 no-op，控制流不变 | 源码核实关闭（`BattleScreen.cs:469-488`） |

## 4. 验证命令与结果（真实执行记录）

```text
# 全量回归（编排侧四轮，本会话引用未重跑；每轮 build 0 警告 0 错误）
#   round1: Game.Tests 957 + StoryDsl.Runtime 9 + DetectiveConsumer 2 = 968，0 失败
#   round2-4: 959 + 9 + 2 = 970，0 失败（957→959 为 affix self 作用域 2 新用例）

# 构建（实现/复核侧多轮实测）
dotnet build engine-free-rpg.sln -v q --nologo -p:GodotSdkVersion=4.7.2          # 0 警告 0 错误

# 聚焦回归（实现侧实测；复核侧另以同口径 filter 独立重跑）
dotnet test test/Game.Tests/Game.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~Battle"                     # 373/373
dotnet test ... --filter "FullyQualifiedName~Battle|FullyQualifiedName~CharacterTests|FullyQualifiedName~AffixFormatterTests"  # 398/398（终态）
dotnet test ... --filter "FullyQualifiedName~BattleEncounterDeployment|BattleEncounterFlow|BattleAiTests|BattleSettlementIdempotency|..."  # 复核轮 110/110、79/79
dotnet test ... --filter "FullyQualifiedName~ResolvesNullSkillIdScope|FullyQualifiedName~KeepsExplicitSkillIdAndFillsOnlyNullScope"        # 2/2

# 宿主隔离验收（run 序号为本会话实跑序；隔离根均为临时目录，marker 校验通过）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/run-battle-host-acceptance.ps1 -GodotPath <4.7.2 console>
#   run1:  exit 1  checks=30 fails=2   ← 先红（F1 取消滞留 Running + harness 等待竞态）
#   run2:  exit 0  checks=42 fails=0   ← F1 收口 + harness 竞态修正
#   run3:  exit 1  checks=49 fails=1   ← A3 物品提交判定瞬态误用（fixture 口径修正）
#   run4:  exit 0  checks=49 fails=0
#   run5:  exit 0  checks=63 fails=0   ← D 阶段首跑（D2 玩家回合等待 60s 超时：自动战斗设置跨战斗持久化）
#   run6:  exit 0  checks=63 fails=0   ← 持久化竞态修正（D1 缺第二成员，禁选/槽位断言未执行）
#   run7:  exit 1                      ← 构建失败后误用陈旧二进制，未计为有效证据
#   run8:  exit 1                     ← 先红（F2 join 崩溃 ArgumentNullException）
#   run9:  exit 0  checks=66 fails=0   ← F2 收口 + D1/D2 全绿
#   run10: exit 1  checks=73 fails=1   ← E 阶段历史条目按 +1 误断（核实双条目既定设计）
#   run11: exit 0  checks=73 fails=0   ← 按 kind 断言（completion + encounter_projection）
#   run12: exit 0  checks=73 fails=0   ← 终态复核（隔离根 iml-host-acceptance-9d3bb2c8…）

# 宿主冒烟（隔离临时根，exit 0）
scripts/run-battle-report-replay-smoke.ps1   # PASS×8 + BATTLE_REPORT_REPLAY_SMOKE_OK run=battle_run_00000001 frames=12
scripts/run-framework-smoke.ps1              # BATTLE_SETTLEMENT_SMOKE_OK entry=1 + FRAMEWORK_SMOKE_OK readiness=32/32 + FRAMEWORK_DIAGNOSTICS_OK pending=0
```

## 5. 限制与未验证项（如实声明）

- **E3 真实点击/目检未做**：全部宿主证据为 E2 信号级（`EmitSignal`/构造 `InputEventMouseButton` 经生产 handler）+ 反射只读诊断；真实鼠标事件投递、焦点、渲染观感与画面目检完全未做（官方 computer-use 能力缺失属事实约束）。**不得由本报告宣称战棋全体验完成**。
- **源码核对段**：`GodotActionResultHandler` 的 action-kind 路由薄壳（`OpenBattleAsync` 分发本体）与续接动作在剧情层内的实际执行（E 阶段记录适配器按生产缝隙只记录不执行续接）；宿主"撤回移动"按钮路径与撤回日志提示；宿主屏幕 win 路径（§2.8 注记）。
- **宿主致死场景未专门驱动**（#7 为 E1-only）；死亡契约的现行态以引擎/活动桥套件与战术验收报告为准。
- **全量回归由编排侧执行**（四轮 968→970→970→970）；本链只跑聚焦过滤与冒烟，未重跑全量与 StoryDsl 两套件。
- **未执行项**：`-race`、发布导出、在线 server、MySQL/PG（框架验收报告 §8 范围外）。
- **既有噪声**：Godot 退出期 `ObjectDB instance leaked` 警告（0~5 条浮动，host acceptance/冒烟各记录过）——framework-acceptance-report §4 已记录，仓库无 git 基线不判回归。
- **隔离合规**：全部 Godot 运行临时根隔离，真实用户目录零读写；未提交/未推送/未发布导出；生产代码改动仅三处缺陷收口（§3，均已先红后绿并有回归用例锁定），无任何新增战斗中存档/AI 特性。

## 6. 文档导航

- 行为规范（现行态）：[current-baseline.md](current-baseline.md) §3.4（2026-11-12/14 更新段）
- 正确性收口（移动撤销/致死/回放三缺陷 + MP 缓议）：[tactical-correctness-acceptance.md](tactical-correctness-acceptance.md)
- 实施明细（四批先红后绿 + E 阶段）：[../dev-logs/2026-11-battle-host-acceptance-cancellation-cleanup.md](../dev-logs/2026-11-battle-host-acceptance-cancellation-cleanup.md)
- 框架级验收（G1–G8）：[framework-acceptance-report.md](framework-acceptance-report.md)
- 验收 harness：`scripts/run-battle-host-acceptance.ps1` + `src/Game.Godot/Dev/BattleHostAcceptanceDevAction.cs`（A 坐标/技能/物品/终局、B 取消清理、C 引擎步数上限、D 生产入口/返回世界、E 写回分发链）
