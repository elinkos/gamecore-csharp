# QA 评审用例对照矩阵（第 25~31、40~42 行）

- 源表：`D:\xtest\qa-review\建议新增用例.xlsx`（只读引用，未修改）
- 对照核心：`D:/proj/iml/engine-free-core.sln`
- 新测试目录：`test/Game.Tests/QaReview/`
- 判定口径：只把"核心中真实存在的攻击面/行为"落成测试；没有对应面的写清证据，不硬套。

| 原用例行号 | 功能模块 | 原测试目标（摘自原表） | 核心对应面（文件或类型） | 落地的测试方法全名 | 判定 | 说明或原因 |
|---|---|---|---|---|---|---|
| 25 | 客户端作弊 | 内存修改 | `SaveGameValidation`（`src/Game.Core/Persistence/SaveGameValidation.cs`）、`LocalSaveStore`（`src/Game.Infrastructure/Persistence/LocalSaveStore.cs`）、`SaveGameService.LoadSave`、`CurrencyState`（`src/Game.Core/Model/CurrencyState.cs`） | `Game.Tests.QaReview.QaReviewRow25_SaveTamperingTests.QaReviewRow25_SaveTampering_InflatedSilver_IsLoadedUnchanged_NoIntegrityCheck`<br>`...QaReviewRow25_SaveTampering_NegativeSilver_IsRejectedAsInvalidFormat`<br>`...QaReviewRow25_SaveTampering_MaxIntSilver_LoadsAndNextGainSaturates`<br>`Game.Tests.Persistence.SaveGameValidationTests.*`<br>`Game.Tests.Persistence.SaveGameDeepValidationTests.*`（5 块深层状态，28 条）<br>另引用 `Game.Tests.Persistence.LocalSaveStoreTests.B4_TruncatedJson_ReturnsInvalidFormat`、`B9_FieldTypeMismatch_ReturnsInvalidFormat`、`B10/B11/B12` | 部分落地（已修 3 项缺陷） | **已修（2026-12-02）**：新增核心层纯函数 `SaveGameValidation.TryValidate/EnsureValid`，在 `LocalSaveStore.TryReadEnvelope`（升级后）与 `SaveGameService.LoadSave` 两处执行同一校验。（1）负数银两现在 `TryLoad` 返回 false、原因为 `InvalidFormat`、`CanLoad == false`；绕过存储层直接 `LoadSave` 抛带错误列表的 `SaveGameValidationException`（继承 `InvalidOperationException`），不再是裸 `ArgumentOutOfRangeException`。（2）`int.MaxValue` 银两按货币上限（`int.MaxValue`，即类型上限；离线核心无服务端，饱和比崩溃安全）可加载，`AddSilver(1)` 饱和不再抛 `OverflowException`。仍**没有完整性校验**：正数篡改（999,999,999）照样被原样加载（离线核心没有服务端签名/HMAC，这是既定缺口）。**已修（2026-12-03）**：语义校验扩展到五块深层状态——战斗记录（条目/结算/投影/会话摘要/命令轨迹）、战斗结算账（条目生命周期与奖励账）、情缘（数值/阶段/标记）、宅邸（等级 1–5、建筑 0–5、灵气）、卡牌对决（牌组/手牌/相位/结果/事件）。负数、越界枚举、未配对坐标、null/超长集合、空白必填字符串都会被判为 `InvalidFormat`，不再等恢复层抛裸异常；证据 `SaveGameDeepValidationTests.*`（先红 22 条，再绿 28 条，反向恢复后重红/复绿见 `D:/proj/iml/.backup/20261203-deep-save-validation/evidence.log`）。服务端拦截/回滚/风控不在核心。 |
| 26 | 客户端作弊 | 加速器与变速 | `IClock`（`src/Game.Core/Abstractions/IClock.cs`）、`ActivityService`（`src/Game.Application/ActivityService.cs:28,52`） | `Game.Tests.QaReview.QaReviewRow26_SpeedHackTests.QaReviewRow26_ClockAcceleratedForward_DailyRewardClaimedEveryJump_NoThrottle` | 部分落地 | 时钟可注入、时间相关规则可复现（已测：连续把注入时钟前拨 10 天，每日签到 10 次全部成功，核心无速率/合理性检测）。"服务端以服务器时间判定"不在核心；默认 `SystemClock` 仍读设备时间。 |
| 27 | 协议安全 | 抓包改包 | `HttpOnlineService.AddSignatureHeaders/CreateSignature`（`src/Game.Infrastructure/Online/HttpOnlineService.cs:574-601`，HMAC-SHA256 覆盖 guestId+timestamp+body 哈希）、`OnlineCloudSaveService.DownloadAndLoadAsync`（`src/Game.Application/Online/OnlineFeatureServices.cs:112-152`） | 未新增；引用 `Game.Tests.HttpOnlineServiceTests.SubmitBattleReportAsync_AddsSignatureWhenSecretIsConfigured`、`...SubmitBattleReportAsync_ReturnsRejectedOnInvalidSignature`、`Game.Tests.OnlineFrameworkServiceTests.CloudSaveService_DownloadAndLoad_DoesNotSilentlyOverwriteDivergentLocalProgress` | 部分落地 | 客户端确有 HMAC 签名（配置 secret 时）；云端存档内容哈希不一致时返回 `Conflict` 且不覆盖本地。但"充值金额/道具 ID/奖励数量"的服务端二次校验、日志留存不在核心；secret 为空时签名头直接不发（`HttpOnlineService.cs:579-583`）。 |
| 28 | 协议安全 | 协议重放 | `ActivityService.SignIn`（`ActivityService.cs:50`）、`ActivityState.TrySignIn`（`src/Game.Core/Activity/ActivityDefinitions.cs:104-120`）、`DungeonState.CanClaimDaily/RecordDailyClaim`（`src/Game.Core/Dungeon/DungeonDefinitions.cs:98-108`） | `Game.Tests.QaReview.QaReviewRow28_RewardReplayTests.QaReviewRow28_ReplaySignInTenTimes_SucceedsOnce`<br>`...QaReviewRow28_ReplayDungeonDailyClaimTenTimes_SucceedsOnce` | 部分落地 | 本地"同一奖励只成功一次"的幂等语义已测：同日重放 10 次签到/每日领取只成功 1 次。真正的网络请求重放与"已领取"响应不在核心（需在线服务端）。 |
| 29 | 权限越权 | 接口越权调用 | `FileSystemUserDirectory`（`src/Game.Infrastructure/Persistence/FileSystemUserDirectory.cs:25-37`）、`GmtoolTaskClient`（`src/Game.Infrastructure/Online/GmtoolTaskClient.cs`） | 未新增；引用 `Game.Tests.Persistence.FileSystemUserDirectoryTests.A3_DotDotSegment_IsRejected`、`A4_RootedPath_IsRejected`、`A5_*`、`A10_RandomLegalPaths_NeverEscapeRoot` | 部分落地 | 核心没有 GM/后台接口，也没有服务端权限模型；本地"权限边界"的真实形态是用户目录路径逃逸，已被既有测试覆盖（rooted、`..`、混合分隔符全部拒绝）。`GmtoolTaskClient` 只是带 Bearer token 的 HTTP 客户端，不做任何鉴权/越权判定，权限由服务端负责。 |
| 30 | 调试入口 | 正式包调试开关 | 核心六项目（Core/Application/Infrastructure/Content/Headless/StoryDsl）中无调试入口 | 无（不适用） | 不适用 / 需要宿主 | grep `Debug|Cheat|DevAction|--dev-action|GmTool` 于核心六项目：仅命中 `[DebuggerDisplay]` 与 `DiagnosticLogLevel.Debug` 日志级别，无游戏内调试/作弊入口。仓库里确实存在 `src/Game.Godot/Dev/DevTestScene.cs:21,302` 的 `--dev-action` 入口，但 `Game.Godot` **不在 `engine-free-core.sln`**，属引擎宿主/发行层；正式包是否剥离需宿主与打包流程保证，核心无法验证。 |
| 31 | 内容安全 | 敏感词与举报 | 无 | 无（不适用） | 不适用 | grep `Sensitive|敏感词|ChatMessage|ChatChannel|Profanity|举报|ReportPlayer` 于核心六项目：0 命中；核心没有聊天频道、词库、举报/回执子系统。内容加载层（`JsonContentLoader`）只做结构与引用校验，文本字段是惰性数据、不执行，故不能替代聊天内容安全。 |
| 40 | 时间校验 | 设备时间被修改 | `IClock`/`SystemClock`、`ActivityService.EnsurePeriodReset/SignIn`、`ActivityState.TryDailyReset/TrySignIn`、`DungeonService.EnterDungeon`（`DungeonService.cs:40`） | `Game.Tests.QaReview.QaReviewRow40_DeviceTimeTests.QaReviewRow40_ClockMovedForwardOneDay_ResetsDailyStateFromInjectedClock`<br>`...QaReviewRow40_ClockMovedBackwardOneDay_DoesNotResetOrRegrant` | 部分落地 | 每日重置/签到/副本次数都经注入时钟取时间（已测：把注入时钟放在 2031 年，重置仍按该时钟发生，证明不读当前系统时间）。但核心没有"服务器时间权威/偏差拒绝"；默认 `SystemClock` 读设备时间，宿主若直接用它，改晚 1 天即可刷新每日收益。改早 1 天不会重复发奖，但存档里的未来日期会挡住重置。 |
| 41 | 跨天临界 | 23:59 在线跨天 | `ActivityState.TryDailyReset`（`ActivityDefinitions.cs:78-90`）、`DungeonState.CanEnter/RecordEntry/EnsureReset`（`DungeonDefinitions.cs:87-118`） | `Game.Tests.QaReview.QaReviewRow41_MidnightBoundaryTests.QaReviewRow41_ActivityReset_CrossingMidnight_AppliesExactlyOnce`<br>`...QaReviewRow41_DungeonDailyAttempts_ResetAtMidnight_AndOnlyOnce` | 部分落地 | 活动每日积分/记录与秘境每日次数已测：23:59:59 不重置，00:00:00 重置且只重置一次，跨天前次数用尽、跨天后恢复 1 次。原用例还要求"体力恢复"，核心没有玩家体力系统（`Stamina` 仅作角色属性上限/坐骑耐力），该部分无对应面。 |
| 42 | 跨服 | 设备时区切换 | `DailyResetCalendar`（`src/Game.Core/Model/DailyResetCalendar.cs`，唯一“重置日”入口）、`ActivityState.TryDailyReset/TrySignIn`（`ActivityDefinitions.cs`）、`DungeonService.EnterDungeon`（`DungeonService.cs`）、`LocalSaveStore` 的 `SavedAtUtc` 偏移保真（`LocalSaveTimeZoneTests`） | `Game.Tests.QaReview.QaReviewRow42_TimeZoneTests.QaReviewRow42_SameInstantDifferentClockOffset_UsesSameUtcResetDay`<br>引用 `Game.Tests.Persistence.LocalSaveTimeZoneTests.H1_SavedAtUtc_RoundTripsUtcInstantAndOffset`、`H2_DaylightSavingTransitionInstants_RoundTripUnchanged` | 部分落地（已修口径缺陷） | **已修（2026-12-02）**：重置日统一取 `DailyResetCalendar.ResetDayFor`＝UTC 日（`clock.UtcNow.UtcDateTime.Date`），活动每日重置、签到、副本每日次数共用。同一 UTC 瞬间在 +08 与 -05 下落到同一天（新测试用 2026-01-02T00:30Z 证明：旧口径会判成 1/2 与 1/1，新口径都是 1/2）。存档时间戳的 UTC 瞬间与偏移仍原样往返（既有 `LocalSaveTimeZoneTests`，含 DST 边界）。核心没有固定服务器时区；活动开启/倒计时显示层不在核心。若将来要按固定服务器时区重置，只改 `DailyResetCalendar` 一个入口。 |

## 发现的真实缺陷与风险

原评审（首轮）记录了 3 项由测试锁定的现状风险。2026-12-02 本批修复了其中第 1、2 项（存储层与恢复层判定不一致、极大值溢出），第 3 项是离线核心的既定缺口，保持记录；2026-12-03 补充修复第 4 项（深层字段未校验）。

1. **【已修 2026-12-02】存档层与恢复层对"可加载"的判定不一致**：负数银两的存档，`LocalSaveStore.TryLoad` 曾返回 `None`、`GetSlotSummary(...).CanLoad == true`，但 `SaveGameService.LoadSave` 抛 `ArgumentOutOfRangeException`。修法：核心层新增纯函数 `SaveGameValidation`，在 `TryReadEnvelope`（升级后）与 `LoadSave` 两处执行；越界 → `InvalidFormat` / `SaveGameValidationException`。证据：`QaReviewRow25_SaveTampering_NegativeSilver_IsRejectedAsInvalidFormat`、`SaveGameValidationTests.*`。
2. **【已修 2026-12-02】篡改存档的极大值可在运行期溢出**：`int.MaxValue` 银两可装载，下一次 `CurrencyState.AddSilver(1)` 曾抛 `OverflowException`。修法：货币上限取 `int.MaxValue`（类型上限，离线核心无服务端校验），`AddSilver/AddGold` 改为饱和加法（`Math.Min((long)…, int.MaxValue)`），负数入参照旧拒绝。证据：`QaReviewRow25_SaveTampering_MaxIntSilver_LoadsAndNextGainSaturates`。
3. **本地存档无完整性校验**：正数篡改（如 999,999,999）被原样加载。证据：`QaReviewRow25_SaveTampering_InflatedSilver_IsLoadedUnchanged_NoIntegrityCheck`。这是"离线核心没有服务端"的预期缺口，不是核心内可小改解决的问题（需要签名/HMAC 与密钥管理，属产品/服务端决策）。
4. **【已修 2026-12-03】深层存档字段被篡改后加载抛裸异常**：改前 `SaveGameValidation` 只覆盖顶层/常见字段，战斗记录（`BattleHistoryEntry.Restore` 的 `ThrowIfLessThan` 等）、战斗结算账（条目构造器的空白 ID/负数 `AppliedDropCount`）、情缘（未定义 `RomanceStage`、空白标记）、卡牌对决（null 牌组/手牌/事件）被篡改后 `TryReadEnvelope` 判为可加载，`LoadSave` 才抛 `ArgumentOutOfRangeException`/`ArgumentNullException`/`NullReferenceException`。修法：`SaveGameValidation` 新增五块纯函数校验（含集合长度上限 100000，仅防类型/内存极端值），错误信息带字段路径。证据：`SaveGameDeepValidationTests.*` 先红 22 条、后绿 28 条；临时回退校验后重新红 22 条，恢复后 SHA256 一致并复绿。

## 被 Skip 的测试

无。全量 3 轮 `Skipped: 0`，没有 `[Fact(Skip=...)]`。

## 需要规划者决定的结构性问题（2026-12-02 已处理 1/3/4，仅余 2）

1. **【已修 2026-12-02】核心内绕过 IClock 直读系统时间**：原 11 处已全部处理——
   - `HttpOnlineService` 与 `LocalSaveStore` 新增带 `IClock` 的构造重载（旧重载保留，默认 `SystemClock`）；签名时间戳、`OnlineStatus.ServerTime`、存档 `SavedAtUtc` 改走注入时钟。
   - `OnlineModels` 的 7 处协议 DTO 默认时间戳改为纯数据（默认零值）；时间由 `HttpOnlineService`/`OnlineCloudSaveService` 等用注入时钟显式赋值（`OnlineAccountSession.Offline`/`OnlineLeaderboardPage.Empty`/`OnlineAnnouncementFeed.Empty` 新增 `serverTime` 参数，新增 `OnlineMailbox.EmptyAt`）。未发现依赖“默认值=当前时间”的既有测试，无需改旧测试。
   - 新增架构守卫 `TimeSourceBoundaryGuardTests`（规则组 J）：`Game.Core`/`Game.Application`/`Game.Infrastructure` 禁止直接读系统时间，仅 `Abstractions/IClock.cs` 豁免；反向测试已验证（植入 `DateTime.UtcNow` → 报红 → 恢复后 SHA256 一致）。
   - 豁免：`Game.Headless/ConsoleDiagnosticLogger.cs`（日志行本地时间）与 `Program.cs` 的导出 `GeneratedAtUtc`（导出元数据），均为宿主诊断/元数据时间，已登记于 `docs/architecture/architecture-guards.md` §5 J 组。
2. **宿主层绕过 `IClock`**（未改，`Game.Godot` 不在本解决方案）：`src/Game.Godot/UI/Activity/ActivityPanel.cs:50`、`src/Game.Godot/UI/Dungeon/DungeonPanel.cs:68` 仍用 `DateTime.UtcNow.Date` 判断跨天。宿主侧工厂 `src/Game.Godot/Persistence/HostStores.cs` 尚未改用带 `IClock` 的新重载；若宿主继续用设备时间，第 26/40/42 行的服务端时间保证无法成立。
3. **【已修 2026-12-02】重置日期的时区语义**：唯一入口 `DailyResetCalendar.ResetDayFor` 取 UTC 日；`ActivityState.TryDailyReset/TrySignIn`、`DungeonService.EnterDungeon` 共用。按固定服务器时区重置只需改该入口。
4. **【已决定/已实现 2026-12-02】存档语义校验归属**：放在核心层纯函数 `SaveGameValidation`，存储层与恢复层共用；存储层判 `InvalidFormat`，恢复层抛 `SaveGameValidationException`。

## 未验证项

- 没有真实服务端：第 25/26/27/29/40 行的"服务端拦截、回滚、风控、越权拒绝、服务器时间"均无法验证。
- 没有网络重放层：第 28 行只验证了本地领取幂等，未验证真实 HTTP 重放。
- 无玩家体力系统：第 41 行的体力恢复未验证。
- `Game.Godot`（含 DevTestScene、UI 时钟绕过）不在解决方案内，未构建、未运行。
- 源表只按任务要求读取第 25~31、40~42 行；其余 30 行未处理。
- 环境原本未安装 `openpyxl`，已用 `pip install openpyxl`（3.1.5）后以 `read_only=True` 读取；未修改源表（前后 SHA256 与 mtime 一致）。
