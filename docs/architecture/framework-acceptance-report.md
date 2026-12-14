# 框架 v1 最终验收报告（2026-11-10）

> 性质：本批有边界的最终验收事实记录。判定口径：**总体 accepted 只指明确范围的共享框架 v1（离线核心），不等于任意游戏全功能引擎完成，也不等于整个在线后端完成。**
> 批次口径（2026-11-10 同日两轮）：**前轮**完成离线 .NET/Godot 验收（G1–G7，§1–§4 数字为该轮实测，本轮仅引用、未重跑 .NET/Godot）；**本批（后轮）**仅执行 Go/gmtool 侧 B1/B2 修复与实测（§5–§7、§10 复验命令），并通过第二轮独立复核（[framework-acceptance-review.md](framework-acceptance-review.md) §5，approved）。两类证据单列，不伪称本轮重跑 .NET。
> 架构依据：[../game-framework-overview.md](../game-framework-overview.md)、[current-baseline.md](current-baseline.md)、[architecture-guards.md](architecture-guards.md)、[../framework-completion-checklist.md](../framework-completion-checklist.md)。
> 本报告只记录本次会话实际执行的命令与输出；未执行的项目明确标注"未运行"。

## 0. 范围

- 只验收共享框架 v1 的有限门槛：无 Godot 规则边界、两个玩法/包真实路径、生命周期异常/旧令牌、存档 JSON 恢复与幂等结算、事件异常不吞关键业务、真实磁盘存档与安全退出、离线可用、可选在线任务领取单事务。
- 剧情/美术/正式内容不在范围；不做 4.8 beta、不做发布导出、不改代码、不提交推送。
- 真实 DB（`gmtool/gmtool/gmtool.db`）与真实用户存档零触碰（证据见 §4/§5）。

## 1. 工具链核实（本会话实跑）

| 工具 | 命令 | 结果 |
|---|---|---|
| Godot CLI | `D:/Godot_v4.7.2_mono_win64/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe --version` | `4.7.2.stable.mono.official.ed1daf0bf` |
| Go | `C:/Users/Admin/AppData/Local/Temp/gotc-dl/go/bin/go.exe version` | `go version go1.27.3 windows/amd64` |
| dotnet | `dotnet --version` | `10.0.401` |

- 稳定基线已收敛：`global.json` 固定 `msbuild-sdks["Godot.NET.Sdk"]="4.7.2"`，`engine-free-rpg.csproj:1` 使用 `Sdk="Godot.NET.Sdk/$(GodotSdkVersion)"` 参数化。本批全部宿主构建均以 4.7.2 pin 执行；4.8 beta 仅作为历史记录保留，不参与本批判定。

## 2. 门槛判定总表

| # | 门槛 | 判定 | 证据（前轮 2026-11-10 实跑，本轮引用未重跑） |
|---|---|---|---|
| G1 | 无 Godot 规则边界 | 通过 | `dotnet build engine-free-rpg.sln -v q --nologo -p:GodotSdkVersion=4.7.2` → 0 警告 0 错误；全量测试含架构守卫（规则组 A–H），Game.Tests 915/915。 |
| G2 | 两个玩法/包真实路径 | 通过 | Headless xianwu：`dotnet run --project src/Game.Headless --no-build -- --data data --game xianwu --json --export <tmp>` exit=0，`frameworkReady=true`、readiness 32/32、framework/content issue 0、warning 0、`saveVersion 46`、loadedSourceCount 84、worldview `western_divine_demon`。Headless cardduel：`--data src/Game.Content/SampleData/cardduel --game cardduel --json` exit=0，输出 `gameId=cardduel, startPhase=Running, openingHand=2, activeClearedAfterLoad=true, restoredHand=2, staleTokenRejected=true, completionPhase=Completed`。 |
| G3 | 生命周期异常/旧令牌 | 通过 | 全量套件内 `GameplayActivityLifecycleFailureTests`（Failed 终态、旧令牌 stale）；cardduel smoke `staleTokenRejected=true`（G2 实测）；聚焦验收组 93/93（见 §3）。 |
| G4 | 存档 JSON 恢复与幂等结算 | 通过 | 全量套件内 `BattleSettlementIdempotencyTests` + `BattleSettlementRecoveryTests`（v46 `RewardsFinalized`/`Source`、读档自动恢复、`SettledByHistory`、上下文缺失拒绝）；`SaveGameTests` v46 round-trip；Headless `saveVersion 46`。 |
| G5 | 事件异常不吞关键业务 | 通过 | 全量套件内 `SessionDeferralStrictnessTests`/`SessionEventDeliveryMatrixTests`/`QuestRewardPrevalidationTests`/`UiSubscriberFailureIsolationTests`；Godot UI fault smoke 实测输出 `[session_event_subscriber_failed] ItemAcquiredEvent subscriber ... UI_FAULT_SMOKE_INJECTED_ITEM_UI_FAILURE` 且 smoke 通过。 |
| G6 | 真实磁盘存档与安全退出 | 通过 | `--dev-action=persistence-acceptance`（独立临时根）exit=0，输出 `PERSISTENCE_ACCEPTANCE_OK deaths=2 slot=1+auto round=1`；日志序列含成功→失败可见（`Exit persistence failed; exit aborted`）→恢复成功；磁盘回读 `profile.json` `Version=5, DeathCount=2`、`save-slot-1.json`/`autosave.json` 各 7367 B、marker 指向临时根。 |
| G7 | 离线可用 | 通过 | framework smoke 日志 `Online service disabled. Using offline mode.` 且 `FRAMEWORK_SMOKE_OK readiness=32/32`；Headless 两个包均无在线依赖运行成功。 |
| G8 | 可选在线任务领取单事务 | **通过（仅 SQLite 任务链）** | claim 事务：聚焦用例 30 项 PASS / 0 FAIL（原子回滚、同 key replay、异 key 409、中断重开、并发同/异键、once/achievement 单行累加、旧重复数据迁移、空/满/临界堆叠、多条同物品合并、混合奖励零写入）；B1/B2 修复后经第二轮独立复核 `approved=true`（§6、[review](framework-acceptance-review.md) §5）。B3 为在线支持范围限制，非缺陷。 |

## 3. 完整构建与测试（前轮 2026-11-10 实测，本轮引用；本批未重跑 .NET）

```text
dotnet build engine-free-rpg.sln -v q --nologo -p:GodotSdkVersion=4.7.2
# 已成功生成 0 警告 0 错误（含 Godot 宿主 engine-free-rpg）

dotnet test engine-free-rpg.sln --no-build --nologo
# Game.Tests 915/915、StoryDsl.Runtime.Tests 9/9、StoryDsl.DetectiveConsumer.Tests 2/2，合计 926/926，0 失败

dotnet test test/Game.Tests/Game.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~BattleSettlementIdempotencyTests|FullyQualifiedName~BattleSettlementRecoveryTests|FullyQualifiedName~GameplayActivityLifecycleFailureTests|FullyQualifiedName~CardDuelPackageSessionTests|FullyQualifiedName~SessionDeferralStrictnessTests|FullyQualifiedName~QuestRewardPrevalidationTests|FullyQualifiedName~SessionEventDeliveryMatrixTests|FullyQualifiedName~SessionFlowRuntimeStateTests|FullyQualifiedName~UiSubscriberFailureIsolationTests"
# 93/93 通过
```

## 4. Godot 稳定基线（前轮实测，本轮引用未重跑；全部临时用户目录）

```text
powershell -File scripts/run-framework-validation.ps1 -GodotPath <4.7.2 console>   # exit=0；core/readiness/smoke 全 PASSED（见下）
powershell -File scripts/check-export-readiness.ps1 -GodotPath <4.7.2 console>   # exit=0；清缓存→restore→build 0/0；manifest/assets 均记录 GodotSharp/4.7.2
powershell -File scripts/run-framework-smoke.ps1  -GodotPath <4.7.2 console>     # exit=0；FRAMEWORK_SMOKE_OK readiness=32/32 + BATTLE_SETTLEMENT_SMOKE_OK；user:// 落于临时根
powershell -File scripts/run-ui-fault-smoke.ps1   -GodotPath <4.7.2 console>     # exit=0；UI_FAULT_SMOKE_OK（注入 UI 异常被隔离记录、Collect 推进不中断）
--dev-action=persistence-acceptance（IML_DEV_USER_ROOT 指向独立临时根）          # exit=0；PERSISTENCE_ACCEPTANCE_OK
```

统一验收入口完整输出（本会话实跑，退出码 0）：

```text
=== Framework core validation ===
Stage 'Application build' PASSED / Stage 'Headless build' PASSED / Stage 'Game.Tests build' PASSED
Headless readiness: 32/32; game=xianwu; sources=84; saveVersion=46   (frameworkIssues=0, contentIssues=0, warnings=0)
CardDuel: Running; hand=3; deck=15; events=5; restoredHand=3
Stage 'Game.Tests excluding host-binary probe' PASSED
Stage 'Architecture guards excluding host-binary probe' PASSED
=== Godot framework validation ===
Stage 'readiness' PASSED / Stage 'smoke' PASSED
=== Summary ===
  sdk pin:     4.7.2
  cli:         4.7.2.stable.mono.official.ed1daf0bf
  core:        PASSED
  readiness:  PASSED
  smoke:      PASSED
  result:     PASSED
```

隔离红线证明：全部 Godot 运行前后对比 `%APPDATA%/Godot/app_userdata/照夜天涯/`，`online-identity.json`（2026-11-08 10:21）与 `settings.json`（2026-10-07）mtime/大小不变，`find -newermt "2026-11-09 00:00"` 零命中，无 `saves/`、无 marker 产生。

既有噪声（非本批引入，如实记录）：framework/UI fault smoke 退出期各出现 `1 ObjectDB instance was leaked at exit` 警告；与 dev-log 2026-11-persistence-exit-coordination §4.5 记录的既有退出路径噪声一致，仓库无 git 基线无法二分，不判为本批回归。

## 5. gmtool（Go，隔离执行；本批实测）

本批（2026-11-10 后轮）在修复后重新实测，命令与结果如下（workdir `gmtool/gmtool`，隔离 `GOROOT`/`GOCACHE`/`GOMODCACHE`，`GOPROXY=off`）：

环境：`GOROOT=C:/Users/Admin/AppData/Local/Temp/gotc-dl/go`，`GOMODCACHE/GOCACHE` 指向仓库 `.tools/go/{pkg/mod,build-cache}`（与 `tools/Verify-Gmtool.ps1` 约定一致），`GOPROXY=https://goproxy.cn,direct`；`go.mod`（`go 1.26`）未改动，未拉新模块。

```text
go build ./...   → exit=0（0 输出）
go vet ./...     → exit=0（0 输出）
go test -count=1 ./... → exit=0（handler/repository/service/pkg.database ok，其余无测试文件）
```

隔离红线证明：测试库全部 `:memory:` 或 `t.TempDir()`（`activity_claim_test.go:25-52`）；`grep -rln "gmtool.db" internal --include="*_test.go"` 零命中；运行前后 `gmtool.db`(2026-06-07)/`-wal`(2026-06-10)/`-shm`(2026-07-02) mtime 不变。

**限制（如实声明，不伪造通过）**：

- `go test -race ./internal/service` → exit=2：`-race requires cgo`；本机无 gcc/cc（Git Bash mingw、LLVM、mingw64/msys64 均无）。并发正确性证据仅为 `BEGIN IMMEDIATE` 串行化 + 既有并发用例（含 20 轮压力历史记录），**不能称为等价 race 检测**。
- go1.27.3 来自阿里云镜像（未提供 sha256 清单），对 `go.mod` 的 `go 1.26` 向前兼容。
- MySQL/PostgreSQL 端 ledger SQL 文件未在真实实例执行。

## 6. 已识别问题（B1/B2 已修复并经独立复核；B3 为范围澄清，非缺陷）

> 下列「事实链/影响/定性」保留修复前的原始证据，作为缺陷记录；「修复状态」记录 2026-11-10 后续批次的收敛结果与复验证据。本报告维护轮只改文档，未改代码。

### B1（阻断「任务级恰好一次奖励」端到端承诺）：NULL cycle_key 造成 once/achievement 任务重复 progress 行 — **已修复（2026-11-10 后续批次）**

- 事实链：`task_engine.go:48-58` 对 once/achievement 任务 `getCycleKey` 返回 `""`，经 `nullStrPtr("")`（`task_engine.go:239`）存为 **NULL**；而进度查找 `GetPlayerProgress` 用 `cycle_key = ''`（`repository/activity.go:90-99`），SQL 中 NULL ≠ ''，永不命中；SQLite `UNIQUE(player_id, task_id, cycle_key)`（`migrations/schema_sqlite.sql:347`）对 NULL 不去重 → 每次事件新建一行。
- 隔离探针（临时测试文件，运行后已删除，仓库无残留）：向 `:memory:` 库注入 once 任务（max_progress=1）后连续 3 次 `TriggerEvent(login)`，`player_task_progress` 出现 **3 行**；随后以 `key-a`/`key-b` 两次 claim：`key-a` 发放成功、`key-b` 返回 409（当前 SQLite rowid 顺序恰好先返回已 claim 行）。
- 影响：
  1. MaxProgress>1 的 once/achievement 任务进度永不累计（每行停在 1），任务永远无法完成——**奖励不可达**；
  2. `GetPlayerProgressForClaim`（`repository/activity.go:133-145`）无 `ORDER BY`，`QueryRowx` 取任意一行，claim 语义依赖未规定的行序；ledger `UNIQUE(player_id, task_id, cycle_key, idempotency_key)` 含 idempotency_key，异 key 重复 claim 结构上不被 ledger 拦截，「一次任务一生一次奖励」只靠单行假设维持。
- 定性：确定性数据错误（非随机、非竞态），**不得降级为 optional**。属既有缺陷（task_engine 未在本批 DBTX/AddItem 改动文件内），非本批回归；但本批 claim 收口承诺的「任务奖励恰好一次」在端到端意义上被其削弱，故列为阻断。
- **修复状态（已收敛）**：
  - 存储规范统一：`TriggerEvent` 每任务在单事务内 get-or-create，once/achievement 的 cycle_key 以 `''` 落库（`sql.NullString{String:"", Valid:true}`），NULL 不再产生；`GetPlayerProgress`/`GetPlayerProgressForClaim` 统一 `COALESCE(cycle_key,'')` 并 `ORDER BY id LIMIT 1`（`repository/activity.go`）。
  - 进度原子累加：`IncrementPlayerProgress` 在事务内 `UPDATE ... SET current_progress = current_progress + 1` 条件更新（`status='in_progress'` 且未达上限），防并发丢失更新；行数由 `CountPlayerProgressRows` 校验，>1 视为数据错误。
  - 唯一约束覆盖 NULL：`MigrateTaskProgressCycleKeys`（`internal/pkg/database/migrate_task_progress.go`）在一个事务内折叠 NULL/'' 重复行（保留 progress 最大、claimed 行优先，不虚构累加；同一组多 claimed 行无法无损判定 → 显式拒绝并回滚），随后建 `CREATE UNIQUE INDEX ... (player_id, task_id, COALESCE(cycle_key,''))`——表达式索引同时封死 NULL 旁路；`autoMigrateSQLite` 在 schema 之后自动执行。
  - 证据：`TestTaskEngine_OnceTaskAccumulatesSingleRow`（3 事件 → 1 行 progress=3 completed）、`TestTaskEngine_AchievementTaskAccumulatesSingleRow`、`TestTaskEngine_ConcurrentEventsSingleRow`（双连接池 4 并发事件 → 1 行 progress=4）、`TestTaskEngine_ClaimedTaskSkipsFurtherEvents`、`TestMigrateTaskProgressCycleKeys_*`（去重/合并/保留 claimed+ledger/拒绝歧义/唯一索引强制/幂等）全部 PASS。
  - 第二独立复核（[framework-acceptance-review.md](framework-acceptance-review.md) §5）：复核人用隔离副本（`t.TempDir`/`:memory:`）独立探针复验，非复用执行者测试——once 任务 `max_progress=3` 三次事件后恰 1 行 `progress=3`、`completed`、`cycle_key=''`（非 NULL），第 4 次事件不再增长；文件型 SQLite + 两个独立连接池 4 并发事件 → 单行 `progress=4`；旧 NULL/'' 重复行迁移后 `''` 规范化、claimed 行优先且 ledger 不动、同组双 claimed 行显式拒绝并回滚、`UNIQUE INDEX (player_id,task_id,COALESCE(cycle_key,''))` 拒绝同组 ''/NULL 复插，NULL 旁路封死。结论 `approved=true`。
- 代码依据：`internal/service/task_engine.go:95`（cycle_key 落 `''` 非 NULL）、`task_engine.go:64-139`（每任务单事务 get-or-create）、`internal/repository/activity.go:98-109`（`COALESCE(cycle_key,'')` + `ORDER BY id LIMIT 1`）、`activity.go:115,157-190`（原子 `current_progress+1`）、`internal/pkg/database/migrate_task_progress.go:78-93`、`database.go:128`（schema 后执行迁移）。

### B2（阻断「承诺奖励按配置足额交付」）：MaxStack 静默截断 + 审计链记录满额 — **已修复（2026-11-10 后续批次）**

- 事实链：`AddItem` 合并行 `newCount=min(existing+count, MaxStack)`（`item.go:57-59`）、新建行同样截断（`item.go:79-81`），均**不返回错误**；而 `item_logs` 记录的是截断前 `req.Count`（`item.go:65,86`），claim ledger 落库的是完整 `rewards_json`（`service/activity.go:184-189`）。奖励预校验 `parseRewardsJSON`（`item.go:231-253`）只校验类型/item_code/count>0，**不校验 MaxStack/现有堆叠**。
- 既有测试断言截断为预期行为：`TestClaimTaskReward_MaxStackClampKeepsInvariant`（`activity_claim_test.go:560-570`，sword MaxStack=3、奖励 5 → 实得 3，仍记 1 条 ledger，claim 成功）。
- 影响：凡奖励配置 count 超过 MaxStack（或现有堆叠接近上限），玩家**静默少领**，claim 已完成、ledger 已插入、无重试路径 → 短缺永久化；同时 ledger/item_log 与实际库存不一致（审计失真）。
- 定性：确定性数据错误（给定配置即触发），**不得降级为 optional**。非本批回归（本批反而修复了新建行可超上限的旧溢出）。
- **修复状态（已收敛）**：
  - 领奖专用精确发放路径 `GrantRewardsExact`（`service/item.go`）：物品奖励走 `GrantItemExact`（事务内容量校验，不足即错，无截断）；同一 item 的重复条目先合并（`mergeDuplicateItemRewards`，合计计数并设 `maxRewardCount` 上界防溢出/防负数），合并后总需求一次性做 MaxStack 校验；shop/mail 继续走 `GrantRewardsFromJSON`（保持 AddItem 截断契约），**shop/mail 契约零变更**。
  - 事务内预检：`PrecheckRewardsCapacity` 在 claim 事务（BEGIN 之后）按同一快照校验全量容量，写入零；并发下预检后的堆叠变化仍会在发放时失败并整体回滚。
  - 审计一致：发放日志记录实际交付数（合并条目记合并后总数），库存增量 = 日志合计 = ledger 配置合计；容量不足/日志失败/ledger 失败均使 claim 整体回滚，任务保持 completed 可重试。
  - 证据：`TestClaimTaskReward_OverCapacityRefusesWholeClaim`（MaxStack 3 vs 奖励 5 → 409、零写入、可重试）、`TestClaimTaskReward_MergedDuplicateRewardsCapacity`（2+2 合并校验）、`TestClaimTaskReward_StackBoundaryExactFit`（空/满/临界）、`TestClaimTaskReward_MixedRewardsCapacityFailureZeroWrites`、`TestClaimTaskReward_ItemLogFailureRollsBack`、`TestClaimTaskReward_LedgerFailureRollsBack`、`TestClaimTaskReward_CrashBeforeCommitRollsBackOnReopen` 全部 PASS；`TestActivityClaimEndpointLegacyContract` 确认 HTTP 契约不变。
  - 第二独立复核（[framework-acceptance-review.md](framework-acceptance-review.md) §5，原 B2 反例重跑）：count=5 vs sword `max_stack=3` → 整笔拒绝、HTTP 409（`internal/service/activity.go:83-89` claimGrantError → ErrConflict；`internal/pkg/response/response.go:61-64`）、拒绝后零写入且状态仍可领；`max_stack=5` 后重领恰一次成功，库存=5（不截断）、`item_logs('task_claim')` 合计=5、ledger=1 行、同 key 重试 `Replay=true`；双池并发重复 claim 恰 1 次发放；近满栈/满栈/空栈、`[2,2]` 合并拒绝与 `[1,2]` 合并单行、混合奖励第二项失败零写入、ledger UNIQUE 冲突整笔回滚均通过。发放路径 `GrantRewardsExact`/`GrantItemExact`（`internal/service/item.go:312-340,510-520`），shop/mail 仍走 `GrantRewardsFromJSON`（`item.go:487-504`）契约不变。

### B3（范围澄清，非缺陷）：不能据任务领取测试宣称整个在线后端完成

- 本次仅验证了 claim 事务及其直接测试；`server/` 未启动、`GmtoolTaskClient`（`src/Game.Infrastructure/Online/GmtoolTaskClient.cs:88`，契约仅 `{task_id, cycle_key}`）无端到端联调，`GET /activities/tasks`、`GET /activities/tasks/progress`、`POST /activities/event/trigger`、`GET /activities/list`（`cmd/server/main.go:177-181`）等端点**不属于本次支持能力**，未验证。shop 下单发放（`shop.go:41-78`）与 mail 附件领取（`mail.go:67-81`）的非原子发放维持现状，为登记在案的后续项，不在本批验收内。

## 7. DBTX/AddItem 共享改动对 shop/mail 的回归审查

- `repository/dbtx.go` 仅新增接口与 `*sqlx.DB`/`*sqlx.Tx` 的编译期满足证明；`ActivityRepo`/`ItemRepo` 持接口并新增 `WithTX`（方法体零改动）。`ShopService`（`shop.go:15-78`）与 `MailService`（`mail.go`）不经 `WithTX`，构造链 `cmd/server/main.go:79-83` 不变。
- 共享行为变化仅一处：`AddItem` 新建行按 `MaxStack` 截断（`item.go:79-81`）。对 shop `GrantRewardsFromJSON`（`item.go:271-288`）表现为新建行不再超上限——与合并行既有语义一致，属修复而非回归；mail 的 `ClaimAttachment` 不发放物品（`mail.go:67-81`），零影响。
- 结论：**本批对 shop/mail 无回归**；两者的非原子发放是既有登记项（B3）。

## 8. 支持与不支持能力

**本次验收支持（有实测证据）**：离线共享框架 v1（Core/Content/Application/Infrastructure/Headless/Godot 分层与守卫）、统一 action/flow、xianwu 与 cardduel 两个包的真实 CLI 路径、GameplayActivity 生命周期（含 Failed 终态与旧令牌拒绝）、v46 存档身份/JSON 恢复/战斗 RunId 幂等结算与读档自动恢复、SessionEvents 严格 deferral 与 UI 订阅隔离、真实磁盘存档/安全退出/启动前用户根隔离、离线可用（以上为前轮 .NET/Godot 实测）、gmtool 在线任务链（进度单行累加、旧数据迁移、claim 单事务/幂等/并发/中断重开、奖励精确发放），**仅 SQLite 驱动**。

**明确不支持/未验证（不得外推）**：整套在线后端或 `server/` 整体；gmtool 除任务链以外的端点（B3，属在线支持范围限制，非缺陷）；MySQL/PostgreSQL 实例上的迁移与 ledger 行为；`-race` 检测（平台无 cgo/gcc，未执行，非等价替代）；任意游戏全功能引擎完成；22 章主线、正式美术与移动端；Godot 4.8 beta（历史记录保留）；发布导出（本批未执行 `-Export`）；Android 导出；真实云存档/账号/排行榜/邮件/公告。

## 9. 可选扩展（不阻塞本判定）

- ObjectDB 退出泄漏警告的根因定位（需 git 基线二分）。
- B1 修复（已完成）：cycle_key 统一以 `''` 落库，读写统一 `COALESCE(cycle_key,'')`；唯一索引 `(player_id, task_id, COALESCE(cycle_key,''))`；进度改为事务内原子自增；旧 NULL/'' 重复行由 `MigrateTaskProgressCycleKeys` 确定性迁移（claimed/ledger 保留，歧义拒绝）。
- B2 修复（已完成）：claim 专用精确发放路径 `GrantRewardsExact`/`PrecheckRewardsCapacity`，容量不足整笔拒绝并回滚、任务保持可领取；重复奖励条目合并计数并防溢出；shop/mail 契约不变。
- shop/mail 发放事务化（沿用 DBTX/WithTX 模式）。
- Go `-race` 需 cgo 工具链后补跑。

## 10. 判定

- **共享框架 v1（离线核心）**：G1–G7 全部通过，判定通过；Godot 稳定基线（4.7.2）宿主构建、readiness、framework/UI fault/persistence 验收均已收敛并复验。
- **可选在线任务领取**：claim 单事务（G8 窄口径）通过；B1/B2 两个确定性数据错误已于 2026-11-10 后续批次修复并有测试证据（见 §6），且经第二轮独立复核（隔离探针复验，非复用执行者测试）判定 `approved=true`，阻断解除。判定更新为 **pass（仅限已实测的 SQLite 任务链：进度累加/迁移/领奖端到端；B3 为在线支持范围澄清，不宣称整个在线后端、PG/MySQL 或 `-race` 通过）**。`-race` 仍因平台无 cgo/gcc 未执行，并发正确性依赖 `BEGIN IMMEDIATE` 串行化 + 双池并发用例/探针，不等于 race 检测。

### 复验命令（2026-11-10，workdir `gmtool/gmtool`）

```bash
export GOROOT=/c/Users/Admin/AppData/Local/Temp/gotc-dl/go
export PATH=$GOROOT/bin:$PATH
export GOCACHE=D:/proj/iml/iml/.tools/go/build-cache
export GOMODCACHE=D:/proj/iml/iml/.tools/go/pkg/mod
export GOPROXY=off
go build ./... && go vet ./... && go test ./... -count=1
go test -count=1 -v -run 'TestClaimTaskReward|TestActivityClaimEndpointLegacyContract|TestTaskEngine_|TestMigrateTaskProgressCycleKeys|TestSQLite' ./...
```

结果：`build`/`vet` 无输出（通过）；`go test ./...` 全包 ok；聚焦用例 30 项全部 PASS（含 once/achievement 单行累加、并发事件、旧重复数据迁移、已领取保护、同 key 重试、空/满/临界堆叠、多条同物品/混合奖励零写入、日志失败/ledger 失败全回滚）。`go test -race` 仍失败于 `cgo: C compiler "gcc" not found`（如实声明，非等价替代）。

报告维护轮（2026-11-10，仅写文档）按同一命令复跑核对：`go build`/`go vet` 通过（BUILD_OK/VET_OK）、`go test ./... -count=1` 四包 ok、聚焦用例实测 30 `--- PASS` / 0 `--- FAIL`、`CGO_ENABLED=1 go test -race ./internal/service/ -run 'Concurrent'` 失败于 `cgo: C compiler "gcc" not found`（复证属实）；真实库 `gmtool.db`/`-wal`/`-shm` md5 前后一致（`8d95968c8f641a5eae80b1e2cfd8fdee` / `40ba614608c4b308f4700849044c0a7e` / `61d954b2a860c7d2b09767d46ea9cce2`），与第二轮复核记录一致。
- 本判定不对 `TODO.md`/dev-logs 历史数字做追溯修改；当前状态以本报告与 [../framework-completion-checklist.md](../framework-completion-checklist.md) 的当前状态块为准。
