# 战棋正确性验收报告：移动撤销 / 行动致死 / 战报回放（2026-11）

> 性质：验收事实记录（只读，不承载新行为规范）。状态历程：**调查阶段 passed=false**（只读核查证实三项候选缺陷为真）→ **四批修复**（每批先失败回归再修复）→ **独立复核 approved**（双探针 + 聚焦测试 + 宿主冒烟）→ 编排侧全量四轮 944→949→953→957 全部通过。现行行为规范见 [current-baseline.md](current-baseline.md) §3.4 的四条 2026-11-12 更新段；各批实施明细见 dev-logs 四篇（下文逐项链接）。本报告不重写任何历史数字。

## 1. 项级状态总表

状态分类：**原先推断** = 只读静态源码分析的候选；**已复现** = 真实引擎/宿主上实际执行的反例（非推断）；**已修复** = 代码收口 + 先红后绿回归测试 + 独立复核证实；**未证实/未实施** = 在现行约束下不可闭合或明确不在范围内，如实保留。

| # | 项 | 原先推断 | 已复现（反例证据） | 已修复（收口点） | 状态 |
|---|---|---|---|---|---|
| 1 | 移动撤销不完整回滚（候选1） | ✓ | ✓ | ✓ | 已修复 |
| 2 | 行动开始致死后续行未校验存活（候选2） | ✓ | ✓ | ✓ | 已修复 |
| 3 | 战报回放帧跳转/重复应用增量（候选3） | ✓ | ✓ | ✓ | 已修复 |
| 4 | 相邻发现：BattleEnded 帧 UnitId 为空致面板崩溃 | — | ✓（Godot 冒烟首跑实测抛 ArgumentException） | ✓ | 已修复 |
| 5 | 残留1：施法中死亡不中止目标循环（死者续打） | — | ✓ | ✓ | 已修复 |
| 6 | 残留2：死者被自身 ActionEnd 治疗触发器复活 | — | ✓ | ✓ | 已修复 |
| 7 | 残留3：交互致死且不消耗主行动时 CurrentAction 卡死 | — | ✓ | ✓ | 已修复 |
| 8 | 后续收口①：UseItem/Rest 行动内死亡仍走 ActionEnd 阶段（触发器被无效果消耗） | ✓ | ✓ | ✓ | 已修复 |
| 9 | 后续收口①附属：行动前钩子致死时背包物品被误扣 | — | ✓ | ✓ | 已修复 |
| 10 | 后续收口②：施法 MP 消耗帧不参与回放重建 | ✓ | ✓（帧内无数据通道实证） | — | 未实施（缓议，见 §4） |
| 11 | 统一收口：死者受怒气/MP 效果 | ✓ | ✓ | ✓ | 已修复 |
| 12 | 统一收口：死者受计量条效果 | ✓ | ✓ | ✓ | 已修复 |
| 13 | 统一收口：致死触发器不中断同位置后续触发器 | ✓ | ✓ | ✓ | 已修复 |
| 14 | 已声明边缘：同效果列表内对尸体施加 buff 类效果 | ✓ | —（未复现/未改） | — | 未实施（声明边界，见 §5） |

## 2. 逐项明细（状态判定依据）

### 2.1 移动撤销不完整回滚（项1）— 原先推断 → 已复现 → 已修复

- **原先推断**：只读核查指出 `RollbackMove` 只恢复位置/朝向/移动力/移动痕迹，不回滚 OnEnter 触发器效果与一次性机关消耗。
- **已复现**：探针候选1（真实引擎）：hero 40/100 HP、0 怒气踩 singleUse `on_enter`（add_hp 20 + add_rage 1）→ `Hp=60 Rage=1 triggerConsumed=True`；`RollbackMove success=True` 且状态不回滚、事件不截断。
- **已修复**：`BattleActionContext.HasIrreversibleEffects`（`src/Game.Core/Battle/BattleActionContext.cs:37,86`）；`MoveTo` 以事件窗口判定不可逆副作用（`src/Game.Core/Battle/Engine/BattleEngine.Movement.cs:99-105` + `HasIrreversibleSideEffects:132-143`）；`RollbackMove` 置位时 Failed `"Battlefield trigger effects applied during this action cannot be rolled back."`（`BattleEngine.Movement.cs:170-174`）。无触发命中的撤销行为不变。Godot 侧撤回失败不再误报成功（`src/Game.Godot/UI/Battle/BattleScreen.cs:1197-1199` 仅成功输出"已撤回移动"；`src/Game.Godot/UI/Battle/Flow/BattleFlowOrchestrator.cs:74` 返回结果）。
- **证据**：`RollbackMove_FailsAfterMoveAppliedBattlefieldTriggerEffects` / `RollbackMove_StillSucceeds_WhenMoveTriggeredNoEffects` 先红后绿；既有 `MoveTo_AppliesOnEnterBattleFieldTriggersAndReplays` 命令重放用例持续通过；探针候选1 段 6 项断言 PASS。

### 2.2 行动开始致死后续行（项2）— 原先推断 → 已复现 → 已修复

- **原先推断**：`BeginAction` 钩子/触发器致死无复查、`ValidateActingUnit` 无存活校验、编排层无终局复查。
- **已复现**：探针候选2：`action_start` damage 200 → 死者 `MoveTo/CastSkill success=True`（死者击杀敌人）。
- **已修复**：`ValidateActingUnit` 存活校验 `"The acting unit has been defeated."`（`src/Game.Core/Battle/Engine/BattleEngine.cs:104-109`，一处覆盖全部行动入口）；`BeginAction` 致死经 `CollapseDefeatedActingUnit` 收束（`src/Game.Core/Battle/Engine/BattleEngine.Timeline.cs:42-47` → `BattleEngine.cs:124-141`）；`AdvanceUntilNextAction` 跳过死亡当选单位（`BattleEngine.Timeline.cs:73-84`，终局已定才返回死者交调用方收尾）；`MoveTo` 逐步触发器途中死亡中断（`BattleEngine.Movement.cs:90` break + `:109` 收束）；编排层 null/死亡行动者重入循环（`BattleFlowOrchestrator.cs:385` + `AdvanceTimelineToNextAction:417` 允许 null）+ 移动后死亡不展示行动菜单（`:438`）。预览共享合法性：`GetReachableMovementOptions` 死亡单位返回空集（`BattleEngine.Movement.cs:16-22`）。
- **证据**：`ActionStartTriggerDeath_*` 2 用例、`DefeatedActingUnit_IsRejectedForMoveRollbackCastRestAndEndAction`、活动桥接 `AdvanceTimeline_AfterActionStartDeath_*` 2 用例先红后绿；探针候选2 段 8 项 PASS；独立复核探针 S2 死者 10 入口全拒。

### 2.3 战报回放帧跳转/重复应用（项3）— 原先推断 → 已复现 → 已修复

- **原先推断**：面板按"当前状态+单帧增量"应用，倒退不恢复、重复选同一伤害帧重复扣血。
- **已复现**：探针候选3：正向播放末帧 HP=40 → 倒退仍 40 → 重选伤害帧 40→10→0（旧算法漂移；独立复核另以同一数据做阴性对照重现）。
- **已修复**：帧→状态算法抽出为纯函数 `BattleReplayStateRebuilder`（`src/Game.Application/BattleReplayStateRebuilder.cs:15-17`，只用 `InitialUnits + frames[0..index]`，不伪造未记录历史）；面板 `SelectReplayFrame` 每次整体重建（`src/Game.Godot/UI/Battle/BattleReportPanel.cs:418`）——倒退恢复真值（40→70）、重复选帧幂等、任意跳帧/播完重启/换战报幂等；64 事件存储上限与 partial 告警不变。
- **证据**：`BattleReplayStateRebuilderTests` 7 用例先红（编译红）后绿；探针候选3 段 6 项 PASS；Godot 宿主冒烟 `--dev-action=battle-report-replay-smoke` 信号级驱动四入口 8/8 PASS。

### 2.4 相邻发现：BattleEnded 帧 UnitId 为空（项4）— 已复现 → 已修复

- **已复现**：批1 宿主冒烟首跑实测：选中 BattleEnded 帧（`BattleState.cs:264` 记 `UnitId: string.Empty`）→ `PlayFloatText("")` 抛 `ArgumentException`（修复前后均可达）。
- **已修复**：`PlayReplayFrameFeedback` 对空 UnitId 跳过单位定位反馈（`BattleReportPanel.cs`）。
- **证据**：冒烟复跑无异常且 8/8 PASS。

### 2.5 施法中死亡续打（项5）/ 死者复活（项6）/ 交互致死卡死（项7）— 已复现 → 已修复

- **已复现**（独立复核探针 S4/S5，实现侧等效自定义内容）：反应反杀后死者继续命中剩余目标；死者被 `action_end` 治疗触发器复活至 Hp=100；致死+`ConsumeMainAction=false` 对象把 `CurrentAction` 卡在死者（批2 存活校验后从"可 EndAction 逃生"恶化为无法逃生）。
- **已修复**：`CastSkill` 目标循环 `!unit.IsAlive → break` + 死者跳过 AfterSkillCast/ActionEnd 阶段改走收束（`src/Game.Core/Battle/Engine/BattleEngine.Actions.cs:129-132,177`）；`ApplyHealing` 对死亡目标 no-op（`src/Game.Core/Battle/Engine/BattleEngine.Resources.cs:85`）；`InteractBattleObject` 对象效果致死即收束（`BattleEngine.Actions.cs:563-567`）。
- **证据**：`CastSkill_StopsRemainingTargets_WhenCasterDiesFromReaction` / `CastSkill_DoesNotReviveDefeatedCaster_ViaActionEndHealTrigger` / `MoveTo_StopsRemainingStepTriggersAndCollapsesAction_WhenActorDiesMidPath` / `InteractBattleObject_CollapsesAction_WhenObjectEffectDefeatsActor` + 活动桥接先红后绿；独立复核区分性断言（修复前 e2 335/400 → 修复后 400/400；复活 → 保持死亡）。

### 2.6 UseItem/Rest 行动内死亡收口 + 物品保留门控（项8/9）— 已复现 → 已修复

- **已复现**：`BeforeRest`/`BeforeItemUse` 钩子致死 → 死者走 `EndActionCore` 的 ActionEnd 阶段并**无效果消耗** singleUse 触发器；服务层在 Success 时扣包（物品未使用也被扣）。
- **已修复**：`Rest`/`UseItem` 行动前/行动后钩子致死经 `CollapseDefeatedActingUnitWithCommand` 收束（`BattleEngine.Actions.cs:239-243,265-268,369-373,392-395` + 助手 `:595`）——死者不进 ActionEnd 阶段，触发器不被无效果消耗；结果 Success、命令照记（重放不变量）。`BattleItemUseService.Use` 扣包改为 `Success && 含 ItemUsed 事件`（`src/Game.Application/BattleItemUseService.cs:41-44`）——物品未使用不扣。
- **证据**：`Rest_PrePhaseDeath_SkipsRestAndDoesNotConsumeActionEndTriggers` / `Rest_AfterRestHookDeath_CollapsesInsteadOfRunningActionEndPhase` / `UseItem_PrePhaseDeath_CollapsesWithoutUsingItem` / `Use_PreservesItem_WhenActorDefeatedDuringBeforeItemUse` 先红后绿（红：触发器被消耗、背包 2→1）。

### 2.7 死者资源/计量条效果 + 致死触发器中断（项11/12/13）— 已复现 → 已修复

- **已复现**：同一效果列表内先杀伤后施加 → 尸体 Rage=2/Mp=20/计量条=50；同位置两个 singleUse 触发器，致死触发器后第二个仍被消耗并有事件。
- **已修复**：`ChangeRage`/`SetRage`/`ChangeMp` 死亡 no-op（`BattleEngine.Resources.cs:117,135,156`，钩子路径经 `context.Engine` 同源覆盖）；`SetActionGauge` 两处施加点 IsAlive 门控（`BattleEngine.Effects.cs:507` + `BattleHookExecutor.cs:192`）；`ApplyBattleFieldTriggers` 致死后 break（`BattleEngine.Effects.cs:447-452`）。
- **证据**：4 用例先红后绿；独立复核区分性断言（Gauge=0 vs 修复前收束扣减后 150——区分"守卫生效"与"收束扣减恰巧掩盖"）；探针统一收口段 8 项 PASS。

### 2.8 施法 MP 消耗帧参与回放重建（项10）— 原先推断 → 已复现（数据不可得）→ **未实施（缓议）**

- **原先推断/已复现**：`mpCost=5` 施法 → 引擎 `hero.Mp 30→25`，回放重建 MP 停在 30。
- **未实施**（硬证据）：MP 消耗增量**不在已存储帧内**——`BattleSessionSummaryBuilder.ToHistoryEventTrace`（`src/Game.Core/Battle/BattleSessionSummaryBuilder.cs:71-83`）只落 `Damage`/`Rest?.Hp`/`Rest?.Mp`，`battleEvent.Resource` 被丢弃；`BattleHistoryEventTrace` 无 Resource 字段且三数值非负校验（`src/Game.Core/Model/BattleHistoryState.cs:435-446`）；回放帧 `Amount=null`。闭合只能扩持久化回放格式（违反"不扩新回放格式"）或按技能表反推（违反"只用现有帧不伪造历史"，且 `ModifyMpCost` 钩子可改实际消耗）。属展示层口径、非行为缺陷（审查自评），按约束缓议；恢复重建口径如实限定为位置/朝向/HP/MP(MpDamage/Rest 帧)/存活。
- **状态：未证实（未实施）**——不存在修复声明；证据已记录于 [current-baseline.md](current-baseline.md) §3.4 第三条与 [2026-11-battle-inaction-death-collapse-and-mp-replay-boundary.md](../dev-logs/2026-11-battle-inaction-death-collapse-and-mp-replay-boundary.md)。

### 2.9 已声明未收口边缘：同效果列表内对尸体施加 buff 类效果（项14）— 原先推断，未复现/未改

- 技能/触发器效果列表内先杀伤目标再对 `target` 选择器施加 buff 时，尸体获得 buff——**未复现专门反例、未改**；不影响存活判定/时间轴/复活（治疗有守卫、死者无法行动、buff 自然过期）。如需收口：按同一守卫模式在 `ApplyUnitTargetedBattleEffect` 顶部统一死亡 no-op。
- **状态：未证实（声明边界）**。

## 3. 现行使用语义（收口后契约）

- **移动撤销**：无触发命中的移动照旧可撤销（位置/朝向/移动力/痕迹回滚）；移动期间命中战场触发器/钩子产生任何副作用（治疗/伤害/怒气/MP/buff/机关消耗/死亡）后，本次行动的撤销被拒绝——不做半吊子回滚。
- **死亡契约（最终态）**：行动者死亡的每条路径（行动开始 `BeginAction`、移动途中 `MoveTo`、施法途中 `CastSkill`、交互 `InteractBattleObject`、用物品/休息 `UseItem`/`Rest`）统一 Collapse 收束——死者不能行动（入口存活校验 `"The acting unit has been defeated."`）、不能被复活（`ApplyHealing`/`ChangeRage`/`SetRage`/`ChangeMp`/`SetActionGauge` 死亡 no-op）、不触发/不消耗后续机关（致死触发器中断）、结果 Success、命令照记（重放一致）；时间轴自动跳过死者推进到下一个存活单位；一方全灭经 `EvaluateCompletion` 正确终局；不引入自动复活。
- **物品**：行动前钩子致死时物品不使用且背包不扣；物品真实使用（含行动后致死）照常扣包并进冷却。
- **战报回放**：任意选择（顺序播放/重复选帧/倒退/任意跳帧/播完重启/换战报）经确定性重建（初态+已存储帧），状态恒等于该帧真值；重建维度如实限定为位置/朝向/HP/MP(MpDamage/Rest)/存活——施法 MP 消耗与怒气/buff 帧不改变重建状态（§2.8/§2.9 边界）。

## 4. 验收对照（对照本批验收文本）

| 验收条目 | 结果 |
|---|---|
| 候选1：触发器效果后 `RollbackMove` Failed；无触发可撤销；既有命令重放用例通过 | 达成（探针 `RollbackMove success=False` + 消息；`MoveTo_AppliesOnEnterBattleFieldTriggersAndReplays` 通过） |
| 候选2：死者 MoveTo/CastSkill/RollbackMove 拒绝带明确消息；收束+timeline 推进+全灭终局；不自动复活 | 达成（探针 `success=False`；`CurrentAction=null`；全灭 `IsEnded=True Outcome=lose`；无复活机制引入） |
| 候选3：重建后任意选择 HP 恒等真值（伤害帧恒 40）；四入口幂等；64 上限与 partial 告警不变；算法可无头测试 | 达成（探针 40/70；宿主冒烟四入口 8/8；`DefaultEventTraceLimit=64` 未动；`BattleReplayStateRebuilderTests` 无头断言） |
| 回归底线：全解决方案零错误；三个测试文件全量通过；仓库改动可核对 | 达成（编排侧四轮 build 0 警告 0 错误、944→949→953→957 全过；改动范围每批经 mtime 核对） |

## 5. 验证命令与结果（真实执行记录）

本会话（实现+复核全链）实际执行过的代表性命令（全部真实运行，非推断）：

```text
# 反例探针（仓库外 D:/proj/iml/_sdkprobe/rollback_probe，引用仓库 csproj 只读构建）
dotnet run -c Debug --project D:/proj/iml/_sdkprobe/rollback_probe/iml_probe.csproj
# 调查基线：三缺陷全复现；修复后逐批扩至 41 项断言 → PROBE_OK all fixed-behavior assertions passed

# 失败回归（每批先红后绿，红/绿输出均实测）
dotnet test test/Game.Tests/Game.Tests.csproj --filter "FullyQualifiedName~<该批新增用例名>"
# 各批红：8/9 失败、5/5 失败、4/4 失败、4/4 失败（含候选3 编译红 CS0103）；修复后全绿

# 聚焦回归
dotnet test test/Game.Tests/Game.Tests.csproj --filter "FullyQualifiedName~Battle"
# 本会话末次实测：已通过! - 失败: 0，通过: 373（360+5+4+4）

# 构建
dotnet build src/Game.Core/Game.Core.csproj / src/Game.Application/Game.Application.csproj / engine-free-rpg.csproj -v q --nologo
# 全部 0 警告 / 0 错误（本会话多次实测）

# 宿主隔离验证（临时 APPDATA + IML_DEV_USER_ROOT，信号级驱动非点击目检）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/run-battle-report-replay-smoke.ps1 -GodotPath "D:/Godot_v4.7.2_mono_win64/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
# BATTLE_REPORT_REPLAY_SMOKE PASS×8 + _OK run=battle_run_00000001 frames=12，exit 0

powershell scripts/validate-godot-script-uids.ps1
# 793 scripts / 792 uid / 0 error 0 warning
```

编排侧全量 build/test（本会话未重跑，数据来自编排侧记录）：round1 build 0/0、Game.Tests **944** 通过 → round2 **949** → round3 **953** → round4 **957** 通过（StoryDsl.Runtime.Tests 9 + StoryDsl.DetectiveConsumer.Tests 2 各轮恒通过）；每轮 +4/+5 与各批新增用例数一致。独立复核另以仓库外 `_reviewprobe` 探针（S1–S10，含区分性断言）交叉证实。

## 6. 限制与未验证项（如实声明）

- **真实 GUI 点击目检未验证**：宿主验证为 Godot headless 场景树内的信号级驱动（`EmitSignal` 触发面板生产 handler）+ 反射只读面板私有状态断言；未做真实鼠标点击与画面目检。HP 断言与渲染同源（`_replayUnits` 即 `RenderUnits` 输入），但点击/焦点/动画观感未验证。
- **Godot 正常战斗全流程未执行**：冒烟覆盖 report 面板四入口与结算冒烟路径；战斗 UI 全流程（玩家回合循环）未在 Godot 运行时跑通，收束后的编排层行为以引擎级探针 + 活动桥接测试证实。
- **全量套件由编排侧执行**：本链各批只跑聚焦范围；957 用例全量通过来自编排侧四轮记录，实现/复核会话未重跑全量。
- **未实施两项**（§2.8/§2.9）：MP 回放重建（格式约束缓议）、尸体 buff 类效果（声明边界）——均不影响存活判定/时间轴/复活，已记录证据与收口路径。
- **探针位置**：仓库外 `D:/proj/iml/_sdkprobe/rollback_probe`（实现侧）与 `D:/proj/iml/_reviewprobe/review_probe`（复核侧），仓库文件零污染；真实用户存档未触碰（宿主验证全程临时 APPDATA 隔离根）。

## 7. 文档导航

- 全流程验收（部署→行动/AI→终局→结算→写回→返回世界，逐项证据层级与真实点击/信号级区分）：[tactical-flow-acceptance.md](tactical-flow-acceptance.md)
- 现行行为规范：[current-baseline.md](current-baseline.md) §3.4（四条 2026-11-12 更新段）
- 批1：[2026-11-battle-rollback-death-replay-hardening.md](../dev-logs/2026-11-battle-rollback-death-replay-hardening.md)（候选1/2/3 + BattleEnded 空帧）
- 批2：[2026-11-battle-midcast-death-and-heal-guard-hardening.md](../dev-logs/2026-11-battle-midcast-death-and-heal-guard-hardening.md)（残留1/2/3）
- 批3：[2026-11-battle-inaction-death-collapse-and-mp-replay-boundary.md](../dev-logs/2026-11-battle-inaction-death-collapse-and-mp-replay-boundary.md)（UseItem/Rest 收口 + 物品门控 + ②缓议证据）
- 批4：[2026-11-battle-corpse-resource-guard-and-trigger-loop-break.md](../dev-logs/2026-11-battle-corpse-resource-guard-and-trigger-loop-break.md)（统一收口）
