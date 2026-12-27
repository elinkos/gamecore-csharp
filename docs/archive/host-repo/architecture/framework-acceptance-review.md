# 独立复核意见：框架 v1 最终验收报告（2026-11-10）

> 性质：独立封口复核（第二个验收人视角），不重复全套测试，只核对前一位验收（`framework-acceptance-report.md`）的关键结论是否与本仓库现状一致，并运行聚焦反例。本复核未修改任何生产代码。
> 复核对象：[framework-acceptance-report.md](framework-acceptance-report.md) 及其引用的代码/测试/文档路径。
> 复核日期：2026-11-10。
> **当前结论（2026-11-10 第二轮，B1/B2 修复后）：approved=true，见 §5。§1–§4 为第一轮（修复前）历史记录，按原样保留，其 blocked 判定已被 §5 取代。**

## 1. 本复核实际执行的检查（与报告声明的对照）

| # | 检查 | 我的命令（本会话实跑） | 结果 | 与报告一致性 |
|---|---|---|---|---|
| R1 | gmtool claim 聚焦测试 | `GOROOT=…/gotc-dl/go go test -count=1 -run 'TestClaimTaskReward\|TestActivityClaimEndpointLegacyContract\|TestSQLiteDSNWithImmediateTxlock\|TestSQLiteTxlockImmediateBlocksSecondWriter' ./internal/service ./internal/handler ./internal/pkg/database`（在 `gmtool/gmtool/`，隔离 GOMODCACHE/GOCACHE=`.tools/go/*`） | `ok gmtool/internal/service / handler / pkg/database`（3 包全 ok） | 与报告 §5/G8 声明一致 |
| R2 | MaxStack 截断既有测试 | `go test -count=1 -v -run 'TestClaimTaskReward_MaxStackClampKeepsInvariant' ./internal/service` | `--- PASS`（activity_claim_test.go:560-570，实读确认断言 max_stack=3、奖励 5 → 实得 3，ledger 1 条） | 与报告 B2 引用一致 |
| R3 | **B1 独立反例探针**（临时测试，跑后已删除） | 注入 `category='once'`、`max_progress=3` 任务 + `TriggerEvent(login)` × 3，断言 1 行/进度 3 | **FAIL，按预期复现缺陷：3 行重复 progress，进度停在 1** | 报告 B1 成立，且「MaxProgress>1 永不可完成」独立证实（我探针用 max_progress=3 而非报告的 1，额外覆盖进度累计路径） |
| R4 | 全量 .NET 测试 | `dotnet test engine-free-rpg.sln --no-build --nologo` | Game.Tests 915/915、StoryDsl.Runtime 9/9、DetectiveConsumer 2/2 = 926/926，0 失败 | 与报告 §3 一致 |
| R5 | Headless xianwu | `dotnet run --project src/Game.Headless --no-build -- --data data --game xianwu --json --export <file>` exit=0 | `frameworkReady=True`，`frameworkReadinessCheckCount=32 / PassedCount=32`，framework/content issue 0、warning 0、`saveVersion=46`、`loadedSourceCount=84` | 与报告 G2 一致 |
| R6 | Headless cardduel | `--data src/Game.Content/SampleData/cardduel --game cardduel --json` exit=0 | `startPhase=Running, openingHandCount=2, activeClearedAfterLoad=true, restoredHandCount=2, staleTokenRejected=true, completionPhase=Completed` | 与报告 G2/G3 一致 |
| R7 | 真实用户目录隔离 | `find "$APPDATA_GODOT/照夜天涯" -newermt "2026-11-09 00:00"`（实际路径 `%APPDATA%\Roaming\Godot\app_userdata\照夜天涯`） | 零命中；`online-identity.json`（2026-11-08 10:21, 166 B）/`settings.json`（2026-10-07, 153 B）mtime 未动；无 `saves/`、无 marker | 与报告 §4 红线一致（注意：报告写 `%APPDATA%/Godot/`，实际完整路径为 `Roaming/Godot/app_userdata/`，语义相同） |
| R8 | 真实 gmtool DB 零触碰 | `ls -la gmtool.db*`（复核结束态） | `gmtool.db` 2026-06-07 / `-wal` 2026-06-10 / `-shm` 2026-07-02 mtime 均未变 | 与报告 §5 一致 |

**未复跑（如实声明）**：`dotnet build`（复用 `--no-build` 产物，构建本身未在本复核执行）、`run-framework-validation.ps1` / `run-ui-fault-smoke.ps1` / `persistence-acceptance`（Godot 实机脚本未复跑，仅确认脚本文件存在与 checklist 当前状态块的自述一致）、`go build/vet`、`-race`（平台无 cgo，与报告限制一致）。这些项本复核按「报告自述 + 周边证据」对待，未独立执行，不构成复核通过依据。

## 2. 静态核对（读码验证）

- **B1 代码链**：`task_engine.go:48,57`（`getCycleKey` 对 once/achievement 返回 `""`）、`task_engine.go:188-190`（`nullStrPtr` 对 `""` 返回 `Valid:false` → NULL 落库）、`repository/activity.go:90-99`（`GetPlayerProgress` 用 `cycle_key = ''`，永不匹配 NULL）、`migrations/schema_sqlite.sql:347`（`UNIQUE(player_id,task_id,cycle_key)` 不去重 NULL）——全部与报告引用一致，且 R3 探针实证。
- **B2 代码链**：`item.go:57-59`（合并截断无错误）、`item.go:79-81`（新建行截断）、`item.go:65,86`（item_logs 记截断前 `req.Count`）、`activity.go:184-189`（ledger 落完整 `rewards_json`）、`parseRewardsJSON`（`item.go:231-253`）仅校验类型/编码/正数——与报告一致。补充事实：schema 默认 `max_stack=999`（schema_sqlite.sql:44），故 B2 触发需要显式低 MaxStack 配置，非所有配置都命中；报告未提此默认值，不影响结论但收窄了实际暴露面。
- **B3 范围**：`cmd/server/main.go:177-182` 确认 `/activities/tasks`、`/activities/tasks/progress`、`/activities/event/trigger`、`/activities/list`、`/activities/participate` 等端点存在且未被测试覆盖；`GmtoolTaskClient.cs`（`src/Game.Infrastructure/Online/`）claim 契约为 `{task_id, cycle_key}`，无端到端联调——报告的「不支持整个在线后端」口径诚实。
- **Checklist 一致性**：`docs/framework-completion-checklist.md:60-67,85` 当前状态块已如实记录 926/926、G1–G7 通过、B1/B2 阻断、`-race` 未跑；历史快照（`:45`「仅作为历史验收证据」）保留——与报告口径一致，无篡改历史。

## 3. 复核发现（前报告未覆盖或需修正之处）

1. **B1 探针扩展**：我用 `max_progress=3` 复现，证明缺陷不止影响 MaxProgress=1 的完成判定，而是**任何** once/achievement 任务进度永远无法累计——报告已陈述此影响，但报告探针仅用 max_progress=1，我的探针补齐了累计路径证据。
2. **B2 补充事实**：SQLite schema 默认 `max_stack=999`，B2 仅在配置显式设置低 MaxStack（或堆叠接近上限）时触发。报告定性「确定性数据错误」仍成立（给定配置即必现），但实际暴露面依赖内容配置，建议在修复优先级评估时知悉。
3. **路径细节**：报告 §4 写 `%APPDATA%/Godot/app_userdata/照夜天涯`，实际为 `%APPDATA%\Roaming\Godot\app_userdata\照夜天涯`；不影响结论（我按完整路径复验通过）。
4. **R5 提示**：`--export` 参数需为**文件路径**而非目录，传目录会 `UnauthorizedAccessException` 退出（`Program.cs:459`）。报告未记录此用法约束；前一位验收能通过说明其用了文件路径，属于文档级小缺口，不是判定问题。

## 4. 复核判定

- **离线共享框架 v1（G1–G7）**：本复核独立证实 926/926、两条 headless 真实路径、用户目录/真实 DB 零触碰。**接受**。
- **G8 / 在线任务领取**：claim 事务聚焦测试独立复跑通过，但 B1 经我的独立反例**确证成立**（非复述），B2 代码链确证成立。**维持 blocked**，与前一位判定一致。
- **范围诚实性**：报告对「支持/不支持」「限制（-race、MySQL/PG 迁移）」「范围标签」的声明经静态核对均如实，无以范围掩盖真实回归的情况；本批 DBTX/AddItem 改动文件与 B1/B2 缺陷文件无交集（B1 在 task_engine/repository/activity，B2 在 item.go 的既有截断语义），非本批回归的定性我无 git 基线可二分验证，但代码现状与「既有」定性无矛盾。
- **整体判定：blocked**（阻断范围与前报告相同：仅在线任务领奖端到端承诺；不推翻离线框架 v1 的 G1–G7）。

### 精确阻断（维持）
- **B1**：NULL cycle_key → once/achievement 任务重复 progress 行 + 进度永不累计（R3 独立复现，max_progress=3）。证据：`task_engine.go:48,57,188-190`、`repository/activity.go:90-99`、`migrations/schema_sqlite.sql:347`。
- **B2**：MaxStack 静默截断 + ledger/item_log 记满额（R2 既有测试断言截断为预期 + 代码链核对）。证据：`item.go:57-59,65,79-81,86,231-253`、`activity.go:184-189`、`activity_claim_test.go:560-570`。
- **B3**（范围，非缺陷）：仅 claim 事务受支持，`server/` 其余端点与在线后端整体不在验收范围。

### 可选限制
- R5 的 `--export` 用法约束建议记录到 headless 文档。
- B2 暴露面受 schema 默认 `max_stack=999` 收窄，修复优先级评估可参考。
- 报告 `%APPDATA%/Godot` 路径写法建议补全为 `Roaming/Godot`。
- `-race`（无 cgo/gcc）、MySQL/PostgreSQL ledger 迁移、Godot 4.8 beta 轨、ObjectDB 泄漏根因（需 git 基线）——均维持前报告的可选项定位。

## 5. 第二轮独立复核（B1/B2 修复后，2026-11-10）—— approved

> 本轮针对修复后的代码独立执行，隔离副本全部落在 `/c/Users/Admin/AppData/Local/Temp/review_round2` 内的 `t.TempDir` 文件库或 `:memory:`，不复用执行者测试，不触碰生产目录写路径。

**F1. B1 复验通过（独立探针）**：once 任务 `max_progress=3` 连续 3 次 `TriggerEvent` 后恰为 1 行 `progress=3`、`status=completed`、`cycle_key=''`（非 NULL），第 4 次事件不再增长。代码依据：`internal/service/task_engine.go:95`（CycleKey 落 `''` 非 NULL）、`task_engine.go:64-139`（applyProgress 每任务单事务 get-or-create）、`internal/repository/activity.go:98-109`（`GetPlayerProgress` 用 `COALESCE(cycle_key,'')` 等值 + `ORDER BY id LIMIT 1`）、`activity.go:115`（`IncrementPlayerProgress` 原子 `current_progress+1`，`activity.go:157-190`）。探针命令 `cd /c/Users/Admin/AppData/Local/Temp/review_round2 && go test ./internal/service/ -count=1 -v -run 'TestProbe'` → 11 项全部 `--- PASS`，0 失败。

**F2. B1 并发复验通过**：文件型 SQLite（`t.TempDir` 独立文件，非 `:memory:`），两个独立 sqlx 连接池（模拟双进程，各 `MaxOpenConns=2`），4 个并发事件落在 `max_progress=4` 任务 → 单行 `progress=4`、`completed`，无丢增量。依赖 DSN `_txlock=immediate`（`internal/pkg/database/database.go:92-100`）串行化写者。

**F3. B2 复验通过（原 B2 反例重跑）**：reward count=5、sword `max_stack=3` 时 `ClaimTaskReward` 整笔拒绝，HTTP 409（`internal/service/activity.go:83-89` claimGrantError → ErrConflict；`internal/pkg/response/response.go:61-64`，HTTP 契约不变）；拒绝后零写入：`player_items=0`、`reward_claim_ledger=0`、`item_logs=0`、状态仍 `completed` 可再领。`max_stack=5` 后重领恰好一次成功：库存=5（不截断）、`item_logs('task_claim')` 合计=5、ledger=1 行；同 key 重试 `Replay=true` 且库存/ledger 不再增长。发放路径为 `GrantRewardsExact`/`GrantItemExact`（`internal/service/item.go:312-340,510-520`），容量不足 `CapacityShortError` 整笔拒绝；shop/mail 仍走 `GrantRewardsFromJSON`（`item.go:487-504`）保持 AddItem 截断契约。

**F4. B2 边界探针全部通过**：近满栈（有 2/max3，reward 2 → 拒绝且库存不动；reward 1 → 恰好 3）；同物品多条奖励合并（`[2,2]` 对 max3 按 4>3 整笔拒绝而非两条各在界内漏过；`[1,2]` 对 max5 合并为单行 count=3、日志合计=3，`item.go:386-412` mergeDuplicateItemRewards + `maxRewardCount` 上界）；混合奖励第二项失败零写入（sword2+claymore1，claymore 满仓 → sword 库存/日志/ledger 均为 0，状态未 claimed）；ledger UNIQUE 冲突整笔回滚（预插 derived key 后 claim 失败，库存 0、状态仍 completed）。

**F5. 双连接池并发重复 claim**：两池并发领取同一任务，恰 1 次 grant、ledger 恰 1 行、库存恰 1；另一路为 Replay 或 409，无双发。

**F6. B1 旧 NULL 重复数据迁移复验通过**（schema-only 库先注入旧重复行再迁移）：NULL 双行 + `''` 行去重为 1 行并规范化为 `''`；claimed 行优先保留且 `reward_claim_ledger` 不动、幂等二次运行通过；同组两 claimed 行显式拒绝（错误含 `refused`）且数据字节不变；唯一索引 `uq_player_task_progress_cycle (player_id,task_id,COALESCE(cycle_key,''))` 生效——迁移后对同组再插 `''` 或 NULL 行均被 UNIQUE 拒绝，NULL 旁路封死（`internal/pkg/database/migrate_task_progress.go:78-93`，`database.go:128` 在 autoMigrateSQLite 内 schema 之后执行）。

**F7. 命令证据（生产目录只读执行）**：`cd gmtool/gmtool && go build ./...` → 通过（BUILD_OK）；`go vet ./...` → 通过（VET_OK）；`go test ./... -count=1` → handler/database/repository/service 四包 ok、无 FAIL；聚焦命令 `go test -count=1 -v -run 'TestClaimTaskReward|TestActivityClaimEndpointLegacyContract|TestTaskEngine_|TestMigrateTaskProgressCycleKeys|TestSQLite' ./...` → 30 项 `--- PASS`、0 `--- FAIL`（输出留存 Temp/focused_round2.log）。

**F8. `-race` 声明属实**：`CGO_ENABLED=1 go test -race -count=1 ./internal/service/ -run 'Concurrent'` → 失败于 `cgo: C compiler "gcc" not found`（构建失败，非代码失败），为环境原因。并发正确性由 `BEGIN IMMEDIATE` 串行化 + 双池并发探针证明，**不等于 race 检测**；残余限制（MySQL/PostgreSQL 旧数据迁移仅覆盖 SQLite，仓库运行配置 `driver: sqlite`，`configs/config.yaml:20`）与执行者声明一致，属环境/范围限制，不阻断 B1/B2 关闭。

**F9. 零写入确认**：探针全部运行于隔离副本；真实库 `gmtool/gmtool/gmtool.db`（含 `-wal`/`-shm`）前后 md5 完全一致（`8d95968c8f641a5eae80b1e2cfd8fdee` / `40ba614608c4b308f4700849044c0a7e` / `61d954b2a860c7d2b09767d46ea9cce2`）。未启动 server、未改剧情/Godot、未提交推送。

**F10. 轻微观察（范围外，不阻断，与上轮一致）**：`parseRewardsJSON` 对单条（非合并）超大 count 无 `maxRewardCount` 上界（仅合并路径有）；`MaxStack<=0` 物品无上限校验属既有契约；`RemoveItem`/`UseItem` 忽略 `LogItemChange` 错误为既有范围外问题。均不改 shop/mail 共享契约，维持「只修 B1/B2 及必要范围」边界。

### 第二轮判定

- **离线共享框架 v1（G1–G7）**：维持第一轮接受结论（本轮为历史实测引用，未重跑 .NET/Godot）。
- **G8 / 在线任务领取（SQLite 任务链）**：B1/B2 修复经独立探针复验成立，阻断解除，**pass**。
- **范围口径**：仅支持已实测的 SQLite 任务链（进度单行累加、旧数据迁移、claim 端到端、精确发放）；不宣称整套在线后端、`server/` 其余端点（B3，属在线支持范围限制，非缺陷）、PG/MySQL 或 `-race` 通过。
- **整体判定：approved=true**（取代 §4 的 blocked；阻断范围仅限在线任务领奖端到端，现已关闭）。
