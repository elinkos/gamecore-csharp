# 本地存储层测试用例矩阵与追溯表

- 范围：`src/Game.Infrastructure/Persistence/`（`FileSystemUserDirectory`、`LocalSaveStore`、`LocalProfileStore`、`LocalUserSettingsStore`、`LocalOnlineSettingsStore`、`LocalOnlineIdentityStore`）+ `JsonContentLoader.LoadFromJson` 两条补充用例 + 架构守卫 H12/H12b 收紧。
- 测试项目：`test/Game.Tests`（xUnit 2.5.3，net10.0，零 Godot 依赖）。全部用例在系统临时目录 `iml-persistence-tests-{guid}` 内操作真实文件，用例结束递归删除。
- 行为以代码为准；与原始规划预期不符之处在 §2 备注 与 §7 中如实标注。
- 分级：P0 = 阻断发布；P1 = 本迭代必须；P2 = 有价值但不阻断。
- 验收基线（2026-12-01）：`dotnet test engine-free-core.sln` 全过；Game.Tests 1268 通过；Persistence 过滤集 219 通过；Architecture 过滤集 102 通过。

## 1. 覆盖矩阵

行 = 测试维度，列 = 被测对象。空格明写"不适用"或"待补充"（待补充项统一登记在 §5）。

| 维度 | 路径解析器 `FileSystemUserDirectory` | 存档 `LocalSaveStore` | 档案 `LocalProfileStore` | 设置 `LocalUserSettingsStore` | 在线设置 `LocalOnlineSettingsStore` | 在线身份 `LocalOnlineIdentityStore` |
|---|---|---|---|---|---|---|
| 正常往返 | A1、A2、A7、A8、A9 | B1、B14、B16、B19、B20 | D1、D4（2/5 可加载） | E1、E6 | F5（两条）、F9（默认 logger） | G1、G2、G3b（16/80 可加载）、G6（两条）、G8 |
| 缺失 | A11（解析无副作用） | B3、B14（空槽摘要）、B15（空槽） | D2 | E2 | F6 | G1、G6（default 时间戳回落） |
| 损坏 | 不适用（纯字符串解析） | B4、B5、B6、B7、B8、B9、B15（损坏槽摘要）、J1 | D5 | E4 | F8 | G5 |
| 版本不匹配 | 不适用 | B10、B11、B12、B13、J1、J2（信封 v1 可加载） | D3、D4 | E3 | F7 | G4 |
| 边界 | A3、A4、A5、A6、A10 | B2（1/4 合法；0/-1/5/MaxValue/MinValue 拒绝） | D4（2/CurrentVersion） | E3（1/3） | F1（超时七点）、F2、F3、F4 | G3、G3b（GuestId 长度/前缀/字符） |
| 中断与并发 | 不适用 | C1、C2、C3（两条）、C4、B18、B21 | 待补充（见 §5：仅经 AtomicFileWriterTests 间接覆盖） | 待补充（同左） | 待补充（同左） | 待补充（同左） |
| 安全 | A3、A4、A10（不可逃出根目录） | 不适用 | 不适用 | 不适用 | F9（secret / BaseUrl query 不入日志） | G8（GuestId 不入日志） |
| 时区 | 不适用 | H1、H2、H3、B20 | 不适用 | 不适用 | 不适用 | G6（`nowUtc` 透传，偏移不做断言） |
| Unicode | A9、I2 | I1、I2、B17（UTF-8 无 BOM） | I2 | I2 | I2 | I2 |
| 性能 | A10（20 条随机路径，无阈值） | I3（存+读 < 500ms） | 待补充 | 待补充 | 待补充 | 待补充 |
| 日志 | 不适用（无日志） | J1、J2 | 待补充 | 待补充 | F9（只断言不含敏感信息） | G8（只断言不含 GuestId） |
| 参数守卫 | A5、A6 | B2 | D8（两条） | E5 | F9（Save(null) 由 ThrowIfNull 保证，无独立用例） | G7 |

## 2. 用例表

列：编号 / 分级 / 测试目标 / 前置条件 / 执行步骤 / 预期结果 / 对应测试方法（`类名.方法名`，均在 `Game.Tests.Persistence` 命名空间，K 组在 `Game.Tests.Architecture`）。

Theory 用例的数据点写在"执行步骤"里；每条用例一行。

### A. FileSystemUserDirectory（P0）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| A1 | P0 | 嵌套逻辑路径解析到根目录下 | 临时根目录 | 解析 `saves/save-slot-1.json` | 等于 `GetFullPath(root/saves/save-slot-1.json)`，且以根为前缀 | FileSystemUserDirectoryTests.A1_NestedLogicalPath_ResolvesUnderRoot |
| A2 | P0 | `/` 与 `\` 等价 | 临时根目录 | 分别用 `saves/x.json`、`saves\x.json`、`.\saves/x.json` 解析 | 三者结果相同且等于标准绝对路径 | FileSystemUserDirectoryTests.A2_ForwardAndBackslashSeparators_AreEquivalent |
| A3 | P0 | 含 `..` 段的逻辑路径被拒绝 | 临时根目录 | 解析 7 种含 `..` 的路径（前导/中间/尾随/反斜杠/多层回退） | 每种抛 `ArgumentException` | FileSystemUserDirectoryTests.A3_DotDotSegment_IsRejected |
| A4 | P0 | rooted 路径被拒绝 | 临时根目录 | 解析盘符绝对路径（运行时由 `Path.GetPathRoot` 构造）、UNC、`/x`、`\x`、盘符相对 `C:x` | 每种抛 `ArgumentException` | FileSystemUserDirectoryTests.A4_RootedPath_IsRejected |
| A5 | P0 | 空/空白/null 逻辑路径被拒绝 | 临时根目录 | 传入 `""`、`"   "`、`"\t"`、`null` | 空白抛 `ArgumentException`；null 抛 `ArgumentNullException` | FileSystemUserDirectoryTests.A5_EmptyOrWhitespaceLogicalPath_IsRejected / A5_NullLogicalPath_IsRejectedWithArgumentNullException |
| A6 | P0 | 空/空白/null 根目录被拒绝 | 无 | 用 `""`、`"   "`、`null` 构造 | 空白抛 `ArgumentException`；null 抛 `ArgumentNullException` | FileSystemUserDirectoryTests.A6_EmptyOrWhitespaceRootDirectory_IsRejected / A6_NullRootDirectory_IsRejectedWithArgumentNullException |
| A7 | P1 | 根带尾分隔符也接受 | 临时根目录 | 分别用 `root` 与 `root\` 构造并解析同一路径 | 结果相同 | FileSystemUserDirectoryTests.A7_RootWithTrailingSeparator_IsAcceptedAndEquivalent |
| A8 | P1 | `.` 段允许 | 临时根目录 | 解析 `./saves/./save-slot-3.json` | 等于不含 `.` 的绝对路径 | FileSystemUserDirectoryTests.A8_DotSegment_IsAllowedAndResolvesToRoot |
| A9 | P1 | 中文根 + 中文逻辑路径 | 临时根下"照夜天涯 用户目录" | 解析 `存档/槽位 一.json` | 等于 `GetFullPath` 拼接结果 | FileSystemUserDirectoryTests.A9_UnicodeRootAndLogicalPath_ResolveCorrectly |
| A10 | P0 | 性质：合法随机路径不逃出根 | 临时根目录；固定种子 20261201 | 生成 20 条 1~4 层随机路径（含 `.`/中文/空格/`#`/`&` 段）并解析 | `Path.GetRelativePath(root, result)` 不以 `..` 开头且非 rooted | FileSystemUserDirectoryTests.A10_RandomLegalPaths_NeverEscapeRoot |
| A11 | P1 | 构造与解析无目录副作用 | 不存在的子目录 | 构造并解析一条路径 | 根目录、子目录、文件均不存在 | FileSystemUserDirectoryTests.A11_Constructor_HasNoDirectorySideEffects |

### B. LocalSaveStore（P0）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| B1 | P0 | 槽 1..4 各存各读全字段往返 | 四个互不相同的真实 `SaveGame`（银两 120/987654/7/55555，回合 3/42/9/100，队伍 2/1/2/1 人） | 每槽 `SaveCurrentSession(i)` 后 `TryLoad(i)` | `Serialize(loaded.SaveGame)==Serialize(original)`；银两、回合、队伍人数逐项相等；`Version==CurrentVersion` | LocalSaveStoreTests.B1_SlotsOneToFour_RoundTripAllFields |
| B2a | P0 | 合法槽 1、4 五个方法都接受 | 空目录 | 对 1、4 分别 Save/HasSave/TryLoad/GetSlotSummary/DeleteSave | 全部成功，Delete 后 HasSave=false | LocalSaveStoreTests.B2_SlotBoundary_ValidSlots_AcceptedByAllMethods |
| B2b | P0 | 非法槽 0/-1/5/MaxValue/MinValue 五个方法都拒绝 | 槽 1 已有存档 | 对每个非法值调用 Save/TryLoad/DeleteSave/HasSave/GetSlotSummary | 全部抛 `ArgumentOutOfRangeException`；`saves/` 目录仍只有 1 个文件 | LocalSaveStoreTests.B2_SlotBoundary_InvalidSlots_RejectedByAllFiveMethods |
| B3 | P0 | 缺失文件 → false + MissingFile | 空目录 | `TryLoad(2)`、`HasSave(2)`、`TryLoadAutoSave` | false；`envelope==null`；原因 `MissingFile` | LocalSaveStoreTests.B3_MissingFile_ReturnsFalseWithMissingFileReason |
| B4 | P0 | 截断 JSON → InvalidFormat | 槽 1 写入合法信封的前一半 | `TryLoad(1)` | false + `InvalidFormat` | LocalSaveStoreTests.B4_TruncatedJson_ReturnsInvalidFormat |
| B5 | P0 | 空文件 → InvalidFormat | 槽 1 写入 `""` 与 `"   \r\n"` | `TryLoad(1)` | false + `InvalidFormat` | LocalSaveStoreTests.B5_EmptyFile_ReturnsInvalidFormat |
| B6 | P0 | 纯文本 → InvalidFormat | 槽 1 写入 3 种非 JSON 文本 | `TryLoad(1)` | false + `InvalidFormat` | LocalSaveStoreTests.B6_PlainText_ReturnsInvalidFormat |
| B7 | P0 | `null` 字面量 → InvalidFormat | 槽 1 写入 `null` | `TryLoad(1)` | false + `InvalidFormat` | LocalSaveStoreTests.B7_NullLiteral_ReturnsInvalidFormat |
| B8 | P0 | JSON 数组 → InvalidFormat | 槽 1 写入 `[{合法信封}]` | `TryLoad(1)` | false + `InvalidFormat` | LocalSaveStoreTests.B8_JsonArray_ReturnsInvalidFormat |
| B9 | P0 | 字段类型错 → InvalidFormat | 合法信封经 JsonNode 篡改 4 处（信封 Version、存档 Version、Adventure.Round、Currency.Silver 改为字符串） | `TryLoad(1)` | false + `InvalidFormat` | LocalSaveStoreTests.B9_FieldTypeMismatch_ReturnsInvalidFormat |
| B10 | P0 | 信封版本 0/负 → EnvelopeVersionMismatch | 槽 1 写入 Version=0、-1、MinValue 的信封 | `TryLoad(1)` | false + `EnvelopeVersionMismatch` | LocalSaveStoreTests.B10_EnvelopeVersionZeroOrNegative_ReturnsEnvelopeVersionMismatch |
| B11 | P0 | 信封版本 CurrentVersion+1/MaxValue → EnvelopeVersionMismatch | 槽 1 写入 Version=3、int.MaxValue | `TryLoad(1)` | false + `EnvelopeVersionMismatch` | LocalSaveStoreTests.B11_EnvelopeVersionAboveCurrent_ReturnsEnvelopeVersionMismatch |
| B12 | P0 | 存档版本不在可迁移范围 → SaveVersionMismatch | 槽 1 写入 SaveGame.Version=0、-1、MinimumMigratableVersion-1、CurrentVersion+1、int.MaxValue | `TryLoad(1)` | false + `SaveVersionMismatch` | LocalSaveStoreTests.B12_SaveVersionOutsideMigratableRange_ReturnsSaveVersionMismatch |
| B13 | P0 | 存档版本 = MinimumMigratableVersion 可加载且为 CurrentVersion | 见备注：迁移链为空 | 断言 `DevelopmentDefault.Steps` 为空且 `MinimumMigratableVersion==CurrentVersion`；写入该版本并 `TryLoad` | true；`SaveGame.Version==CurrentVersion`；银两不变 | LocalSaveStoreTests.B13_SaveVersionAtMinimumMigratable_LoadsAtCurrentVersion_WhenNoMigrationStepRegistered |
| B14 | P0 | 自动存档与槽独立；摘要索引 1..4 | 空目录 | 槽 1、3 存 A；自动存档存 B；读回；`GetAutoSaveSummary`；`GetSlotSummaries`；删槽 1 | 槽与自动存档互不影响；自动存档 `SlotIndex==0`、标题"自动存档"、CanLoad；槽摘要恰 4 条且索引 1..4；删除不影响自动存档 | LocalSaveStoreTests.B14_AutoSaveAndSlots_AreIndependent |
| B15a | P0 | 摘要字段正确 | 存档 A（队长"李逍遥"、头像、2 人、回合 3、Hard、sample_map）存入槽 1 | `GetSlotSummary(1)` | 队长名/头像/队伍数/回合/难度/地图/时间逐项相等；CanLoad | LocalSaveStoreTests.B15_SummaryFields_ReflectSaveContent |
| B15b | P0 | 空槽摘要 | 空目录 | `GetSlotSummary(4)` | `HasSave=false`、`CanLoad=false`、`FailureReason=None` | LocalSaveStoreTests.B15_EmptySlotSummary_HasNoSaveAndCannotLoad |
| B15c | P0 | 损坏槽摘要 | 槽 2 写入 `{ not valid` | `GetSlotSummary(2)` | `HasSave=true`、`FailureReason=InvalidFormat`、`CanLoad=false` | LocalSaveStoreTests.B15_CorruptedSlotSummary_HasSaveWithFailureReasonAndCannotLoad |
| B16 | P0 | 覆盖写完全替换 | 槽 1 先存 A | 再存 B 并读回 | 内容等于 B、不等于 A；目录仅 1 个文件；无 `.tmp-` 残留 | LocalSaveStoreTests.B16_OverwriteSlot_SecondSaveFullyReplacesFirst |
| B17 | P0 | UTF-8 无 BOM、首写建目录、文件名 | `saves/` 不存在 | `SaveCurrentSession(2)`、`SaveCurrentSessionToAutoSave()` | 返回路径 `saves/save-slot-2.json`、`saves/autosave.json`；目录自动创建；首字节非 BOM；中文未转义 | LocalSaveStoreTests.B17_WriteProducesUtf8WithoutBom_CreatesDirectoryOnFirstWrite_UsesExpectedFileNames |
| B18a | P0 | `createSave` 抛异常：旧内容不变、无残留 | 槽 1 已有存档；工厂抛 `InvalidOperationException` | 调 `SaveCurrentSession(1)` | 异常透传；文件字节与改前一致；旧存档仍可读；无 `.tmp-` | LocalSaveStoreTests.B18_CreateSaveThrows_KeepsOldContentAndLeavesNoTempResidue |
| B18b | P1 | `createSave` 抛异常：新槽不建目录不建文件 | 空目录；工厂抛异常 | 调 `SaveCurrentSession(3)` | 异常透传；`saves/` 不存在；无残留 | LocalSaveStoreTests.B18_CreateSaveThrowsOnFreshSlot_CreatesNeitherFileNorDirectory |
| B19 | P0 | 两个 store 实例共享目录（模拟重启） | 写者与读者是不同 store / 目录对象 / SaveGame | 写者存槽 4 与自动存档；读者读 | 读到内容与写入相等；摘要队长名正确 | LocalSaveStoreTests.B19_TwoStoreInstancesSharingDirectory_ReadWhatTheOtherWrote |
| B20 | P0 | `SavedAtUtc` 近似当前 UTC | 记录 before/after | 存槽 1 并读回 | `before-1s <= SavedAtUtc <= after+1s`；Offset=0；摘要时间相同 | LocalSaveStoreTests.B20_SavedAtUtc_IsCloseToCurrentUtcTime |
| B21a | P0 | 目标被独占占用：抛 IOException 且旧内容不变 | 槽 1 已有存档；`FileShare.None` 打开目标 | `SaveCurrentSession(1)` | 抛 `IOException`；旧字节不变；无残留；释放后可正常保存 | LocalSaveStoreTests.B21_TargetFileLockedExclusively_SaveThrowsIOExceptionAndKeepsOldContent |
| B21b | P0 | 自动存档目标被占用 | 自动存档已有；`FileShare.None` 打开 | `SaveCurrentSessionToAutoSave()` | 抛 `IOException`；旧字节不变；无残留 | LocalSaveStoreTests.B21_AutoSaveTargetLocked_ThrowsIOExceptionAndKeepsOldContent |

备注（B13）：`SaveGame.MinimumMigratableVersion == CurrentVersion(46)` 且 `SaveMigrationChain.DevelopmentDefault` 无任何步骤，因此"低于当前版本但可迁移"的存档在当前代码里**无法构造**。本用例锁定下界点可加载，并断言迁移链为空——一旦注册迁移步骤，该断言会提醒把步骤的 FromVersion 加入用例。原规划中"可迁移的旧版本存档"场景列为待补充（§5）。

备注（B21）：Windows 上 `File.Replace` 对独占打开的目标抛 `IOException`，与预期一致。

### C. 中断与并发（P0）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| C1 | P0 | 读者永不读到撕裂文件 | 两个不同存档 A/B；读者任务与写者在同一线程外并发 | 写者交替用 A/B 覆盖槽 1 共 200 次（IOException 重试）；读者循环 `TryLoad(1)` 并额外绕过 store 直接读盘解析 | store 返回内容必为 A 或 B；直接读盘必可解析且非空；写者完成 ≥200 次；写者异常仅为 IOException；无 `.tmp-` 残留；最终文件可解析。**见备注：瞬态 MissingFile / InvalidFormat 不计入撕裂，单独输出** | LocalSaveStoreInterruptionTests.C1_ReaderNeverObservesTornFile_WhileWriterAlternatesTwoSaves |
| C2 | P0 | 两任务并发写同一槽各 ≥50 次 | 空目录 | 两个 Task 各写槽 2 共 50 次（IOException 重试） | 成功 ≥100 次；异常仅 IOException；最终文件可解析且恰为 A 或 B；无残留 | LocalSaveStoreInterruptionTests.C2_TwoConcurrentWritersSameSlot_NeverCrashWithUnexpectedException_FinalFileParses |
| C3a | P0 | 残留 `.tmp-xxxx` 不影响 HasSave/TryLoad | 槽 1 有存档；同目录放半截 `.tmp-` 文件 | `HasSave`、`TryLoad`、`GetSlotSummary`、`GetSlotSummaries`；再次保存 | 读到原存档；CanLoad；只有 1 个槽 HasSave；残留不被当存档；再次保存成功 | LocalSaveStoreInterruptionTests.C3_LeftoverTempFile_DoesNotAffectHasSaveOrTryLoad |
| C3b | P0 | 只有残留无目标 → MissingFile | 仅放 `.tmp-` 文件 | `HasSave(3)`、`TryLoad(3)`、`GetSlotSummary(3)` | false；`MissingFile`；摘要 HasSave=false | LocalSaveStoreInterruptionTests.C3_LeftoverTempFileOnly_HasSaveIsFalseAndTryLoadReportsMissingFile |
| C4 | P0 | 写到一半崩溃（只有临时文件）→ MissingFile | 放完整内容的 `.tmp-`（槽 4 与自动存档）但无目标 | `HasSave(4)`、`TryLoad(4)`、`TryLoadAutoSave`、`GetSlotSummary(4)`；随后正常保存 | false + `MissingFile`；摘要 HasSave=false、FailureReason=None；随后保存与读取成功 | LocalSaveStoreInterruptionTests.C4_CrashAfterTempWriteBeforeRename_ReportsMissingFile |

备注（C1，与规划预期不符，已改预期并在此说明）：Windows 实测（3 次运行，约 1.1~2.6 万次读/次）：
- `torn=0`、`tornRaw=0`、`contentInvalid=0`——原子换名成立，从未读到半截内容。
- 写者结束后 `File.Replace` 换名瞬间目标名短暂不存在：并发读者收到**瞬态 `MissingFile`**（首写后 4812~16610 次/轮）。
- 换名瞬间读者 `ReadAllText` 抛共享冲突 `IOException`，被 `LocalSaveStore.TryReadEnvelope` 的 `catch (Exception)` **映射成 `InvalidFormat`**（并记 Warning）——4602~6950 次/轮。
- 结论：规划中"`MissingFile` 只允许在首写之前 / 从未出现 `InvalidFormat`"两条在 Windows 并发读写下不成立；用例改为"从未观察到损坏内容"，瞬态计数通过 `ITestOutputHelper` 输出。运行时存/读档均在主线程，当时无用户可见影响。
- **2026-12-02 更新（方案 A：同一进程内按存档路径读写锁）**：新增 `PathReadWriteLock`，`AtomicFileWriter` 只在换名段持写锁，`LocalSaveStore.TryReadEnvelope` 在「`File.Exists` + 读文本」段持读锁。同进程并发读的瞬态 `MissingFile` 与写方共享冲突 `IOException` 均已消除（K6 连续 6 轮 `missingFile=0`、`writerIoFailures=0`；K8 跨实例协调、K9 首次读取、K10 写锁范围另有专测）。**跨进程（两个游戏实例同时运行）未覆盖**，仍依赖 `TryReadEnvelope` 的异常映射（共享冲突有上限重试 / IO → `MissingFile` / 解析失败 → `InvalidFormat`）兜底。

### D. LocalProfileStore（P1）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| D1 | P1 | 往返相等 | 真实 `GameProfileRecord`（1 成就、死亡 2、击杀 9、称号） | `SaveCurrentProfile` 后 `TryLoad` | 路径 `saves/profile.json`；JSON 相等；各字段相等 | LocalProfileStoreTests.D1_RoundTrip_PreservesEveryField |
| D2 | P1 | 缺失 → false；`LoadOrEmpty` 给空档 | 空目录 | `HasProfile`、`TryLoad`、`LoadOrEmpty` | false/null；空档 Version=CurrentVersion、无成就、计数 0 | LocalProfileStoreTests.D2_MissingFile_TryLoadFalse_LoadOrEmptyGivesEmptyProfile |
| D3 | P1 | 版本 -1/0/1 → false | 文件写入篡改版本 | `TryLoad`、`LoadOrEmpty` | false；回落空档 | LocalProfileStoreTests.D3_ProfileVersionBelowSupportedRange_ReturnsFalse |
| D4a | P1 | 版本 CurrentVersion+1/MaxValue → false | 同上 | `TryLoad` | false | LocalProfileStoreTests.D4_ProfileVersionAboveCurrent_ReturnsFalse |
| D4b | P1 | 版本 2 与 CurrentVersion 可加载 | 同上 | `TryLoad` | true；Version 保持 | LocalProfileStoreTests.D4_ProfileVersionAtSupportedBounds_Loads |
| D5 | P1 | 损坏 → false | 写入 6 种损坏内容（空/非 JSON/null/数组/Version 字符串） | `TryLoad`、`LoadOrEmpty` | `HasProfile` 仍为 true；`TryLoad` false；回落空档 | LocalProfileStoreTests.D5_CorruptedProfile_ReturnsFalse |
| D6 | P1 | 自定义 `logicalPath` 生效（含首尾空白 trim） | 默认路径放垃圾文件 | 以 `"  profiles/alt-profile.json  "` 构造并保存 | 写到 `profiles/alt-profile.json`；默认文件不变；可读 | LocalProfileStoreTests.D6_CustomLogicalPath_IsUsedInsteadOfDefault |
| D7 | P1 | 空白 `logicalPath` 回落默认 | null/`""`/`"   \t"` | 保存 | 路径 `saves/profile.json` | LocalProfileStoreTests.D7_BlankLogicalPath_FallsBackToDefaultPath |
| D8a | P1 | null `createProfileRecord` → ArgumentNullException | — | 构造 | 抛 `ArgumentNullException` | LocalProfileStoreTests.D8_NullCreateProfileRecord_ThrowsArgumentNullException |
| D8b | P2 | null `userDirectory` → ArgumentNullException | — | 构造 | 抛 `ArgumentNullException` | LocalProfileStoreTests.D8_NullUserDirectory_ThrowsArgumentNullException |

### E. LocalUserSettingsStore（P1）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| E1 | P1 | 往返 | 与 Default 每字段都不同的记录 | `Save` 后 `TryLoad`、`LoadOrDefault` | 路径 `settings.json`；记录相等；JSON 相等 | LocalUserSettingsStoreTests.E1_RoundTrip_PreservesEveryField |
| E2 | P1 | 缺失 → `Default` | 空目录 | `TryLoad`、`LoadOrDefault` | false/null；等于 `UserSettingsRecord.Default` | LocalUserSettingsStoreTests.E2_MissingFile_TryLoadFalse_LoadOrDefaultGivesDefault |
| E3 | P1 | 版本 1/3/0/-1/MaxValue → false | 文件写入篡改版本 | `TryLoad`、`LoadOrDefault` | false；回落 Default | LocalUserSettingsStoreTests.E3_VersionMismatch_ReturnsFalse |
| E4 | P1 | 损坏 → false | 写入 7 种损坏内容 | `TryLoad`、`LoadOrDefault` | false；回落 Default | LocalUserSettingsStoreTests.E4_CorruptedSettings_ReturnsFalse |
| E5 | P1 | `Save(null)` → ArgumentNullException | 空目录 | `Save(null)` | 抛 `ArgumentNullException`；不产生文件与残留 | LocalUserSettingsStoreTests.E5_SaveNull_ThrowsArgumentNullException |
| E6 | P1 | 自定义路径生效；空白回落默认 | 4 组 `logicalPath` | 保存并读回 | 路径符合预期；内容相等 | LocalUserSettingsStoreTests.E6_LogicalPath_CustomUsed_BlankFallsBackToDefault |

### F. LocalOnlineSettingsStore（P0）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| F1 | P0 | 超时 clamp 闭区间 [500, 30000] | — | `Normalize()` 于 499→500、500→500、501→501、29999→29999、30000→30000、30001→30000、MinValue→500、MaxValue→30000、0→500、-1→500 | 逐点相等 | LocalOnlineSettingsStoreTests.F1_TimeoutBoundary_ClampedToInclusiveRange |
| F2 | P0 | `BaseUrl` 归一化 | — | 单/多尾斜杠、首尾空白、`/v1/`、空/空白/null | 去尾斜杠与空白；空/空白/null → 默认 `http://127.0.0.1:8080`；无尾斜杠不变 | LocalOnlineSettingsStoreTests.F2_BaseUrl_TrimsWhitespaceAndTrailingSlashes_BlankFallsBackToDefault |
| F3 | P0 | secret 去空白；null → 空 | — | `"  abc123  "`、`"\tabc123\r\n"`、无空白、`""`、`"   "`、null | 逐点相等且非 null | LocalOnlineSettingsStoreTests.F3_Secret_IsTrimmed_NullBecomesEmpty |
| F4 | P0 | `AutoSubmitBattleReports` null → true 且持久化为 true；false 保留 | — | null/true/false 三组 `Normalize` + `Save` + `TryLoad` + 读文件 JSON | 属性与持久化值均等于预期 | LocalOnlineSettingsStoreTests.F4_AutoSubmitBattleReports_NullDefaultsToTrue_FalseIsPreserved |
| F5a | P0 | 往返保持归一化值 | 越界超时、脏 BaseUrl/secret、autoSubmit=false | `Save` 后 `TryLoad`、`LoadOrDefault` | 超时 30000；BaseUrl `https://api.example.com/api`；secret 已 trim；`Enabled/FallbackOffline` 原样 | LocalOnlineSettingsStoreTests.F5_RoundTrip_PersistsNormalizedValues |
| F5b | P0 | 文件被外部改为越界值时读出再归一化 | 文件含超时 5、BaseUrl `http://x//` | `TryLoad` | 超时 500；BaseUrl `http://x` | LocalOnlineSettingsStoreTests.F5_LoadNormalizesUnclampedFileContent |
| F6 | P0 | 缺失 → `Default` | 空目录 | `TryLoad`、`LoadOrDefault` | false/null；等于 `OnlineSettingsRecord.Default` | LocalOnlineSettingsStoreTests.F6_MissingFile_TryLoadFalse_LoadOrDefaultGivesDefault |
| F7 | P0 | 版本不匹配 → false | 文件版本 0/2/-1/MaxValue | `TryLoad`、`LoadOrDefault` | false；回落 Default | LocalOnlineSettingsStoreTests.F7_VersionMismatch_ReturnsFalse |
| F8 | P0 | 损坏 → false | 7 种损坏内容（含 Version 为字符串、超时为字符串） | `TryLoad`、`LoadOrDefault` | false；回落 Default | LocalOnlineSettingsStoreTests.F8_CorruptedSettings_ReturnsFalse |
| F9a | P0 | 日志脱敏 | 捕获日志替身；secret 与含 `?api_key=…&mode=live` 的 BaseUrl | `Save`；成功 `TryLoad`；损坏 `TryLoad`；版本不匹配 `TryLoad` | 日志 ≥4 条；所有消息不含 secret、不含 query token、不含 `api_key=`/`mode=live`、不含字段名 | LocalOnlineSettingsStoreTests.F9_LogsNeverContainSecretOrBaseUrlQuery |
| F9b | P1 | 省略 logger 不抛 | 构造不传 logger | 保存、读取 | 正常；读出等于 `Normalize()` 结果 | LocalOnlineSettingsStoreTests.F9_DefaultLogger_DoesNotThrowWhenLoggerIsOmitted |

### G. LocalOnlineIdentityStore（P0）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| G1 | P0 | 缺失时新建并落盘 | 空目录；`nowUtc=2026-12-01T01:00Z` | `LoadOrCreate(nowUtc)`；`TryLoad` | GuestId 合法且 `guest_` 前缀；CreatedAt/LastSeen 均为 nowUtc；文件存在且等于 `OnlineIdentityRecord.Create(identity)` 序列化 | LocalOnlineIdentityStoreTests.G1_MissingFile_LoadOrCreateCreatesIdentityAndPersistsIt |
| G2 | P0 | 新实例第二次 `LoadOrCreate` 恢复同一 GuestId | 首次已创建 | 新 store（新目录对象）以更晚时间 `LoadOrCreate` | GuestId 相同；CreatedAt 不变；LastSeen=新时间；文件已更新 | LocalOnlineIdentityStoreTests.G2_SecondInstanceLoadOrCreate_RestoresSameGuestIdAndKeepsCreatedAt |
| G3 | P0 | 非法 GuestId → 新建并覆盖 | 文件含非法 GuestId（非前缀/过短/含非法字符/空/81 字符） | `LoadOrCreate`；`TryLoad` | 新 GuestId 合法且不等于旧值；CreatedAt=nowUtc；文件被覆盖 | LocalOnlineIdentityStoreTests.G3_InvalidGuestIdInFile_LoadOrCreateReplacesWithNewIdentityAndOverwrites |
| G3b | P0 | GuestId 长度/前缀边界 | 文件分别含 16/80 字符合法、14/81 字符非法、`Guest_` 大小写 | `IsValidGuestId`、`TryLoad` | 合法读出原值；非法 false/null | LocalOnlineIdentityStoreTests.G3b_GuestIdLengthAndPrefixBoundaries_AreEnforcedOnLoad |
| G4 | P0 | 版本不匹配 → 新建 | 文件版本 0/2/-1/MaxValue | `TryLoad`；`LoadOrCreate` | TryLoad false；新 GuestId；文件版本回到 CurrentVersion | LocalOnlineIdentityStoreTests.G4_VersionMismatch_TryLoadFalse_LoadOrCreateCreatesNew |
| G5 | P0 | 损坏 → 新建 | 6 种损坏内容（含 Version 为字符串） | `TryLoad`；`LoadOrCreate`；`TryLoad` | false；新建合法身份并落盘 | LocalOnlineIdentityStoreTests.G5_CorruptedFile_LoadOrCreateCreatesNewIdentity |
| G6a | P0 | `Touch` 的时间体现在 `LastSeenAtUtc` | 首次已创建 | 以更晚时间 `LoadOrCreate`；再 `Touch(+1min)` | GuestId/CreatedAt 不变；LastSeen=传入时间；Touch 更新 | LocalOnlineIdentityStoreTests.G6_Touch_UsesProvidedNowUtcForLastSeen |
| G6b | P1 | 记录时间为 default 时用 nowUtc 替代 | 文件 CreatedAt/LastSeen 为 default | `LoadOrCreate(nowUtc)` | GuestId 保留；两个时间均为 nowUtc | LocalOnlineIdentityStoreTests.G6_RestoreWithDefaultTimestamps_SubstitutesNowUtc |
| G7 | P0 | `Save(null)` → ArgumentNullException | 空目录 | `Save(null)` | 抛 `ArgumentNullException`；无文件、无残留 | LocalOnlineIdentityStoreTests.G7_SaveNull_ThrowsArgumentNullException |
| G8 | P1 | 自定义路径生效；日志不含 GuestId | `"  identity/guest.json  "` | 保存、读取；检查日志 | 路径 `identity/guest.json`；有 Info；消息不含 `guest_` | LocalOnlineIdentityStoreTests.G8_CustomLogicalPath_AndLogsNeverContainGuestId |

### H. 时区与时间（P1）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| H1 | P1 | `SavedAtUtc` 经文件往返保持 UtcDateTime 与 Offset | 手工写合法信封，SavedAtUtc 为 +08:00 / -05:00 / +05:45 / Z / +00:00 | `TryLoad`；`GetSlotSummary` | `SavedAtUtc==字面量解析值`；Offset 与 UtcDateTime、LocalDateTime 保持；摘要时间相同 | LocalSaveTimeZoneTests.H1_SavedAtUtc_RoundTripsUtcInstantAndOffset |
| H2 | P1 | 夏令时切换瞬间往返不变 | 2026-03-08 春令时前后三时刻、2026-11-01 秋令时重叠两偏移 | `TryLoad`；再序列化读回 | 时刻与偏移均不变 | LocalSaveTimeZoneTests.H2_DaylightSavingTransitionInstants_RoundTripUnchanged |
| H3 | P1 | store 写出的时间戳恒为 UTC 零偏移 | 空目录 | `SaveCurrentSession(1)`；读回；读文件 | Offset=Zero；文件字面量以 `Z` 或 `+00:00` 结尾 | LocalSaveTimeZoneTests.H3_StoreWrittenSavedAtUtc_IsAlwaysUtcOffsetZero |

### I. Unicode 与规模（P1/P2）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| I1 | P1 | 队长名含中文/emoji/代理对/引号/反斜杠/换行往返 | 真实会话，队长名改为 `李逍遥 😀 𝔘𝔫𝔦"引号"\反斜杠\n换行\t制表&apos; &nbsp; </script>` | 存槽 1、存自动存档；读回；两份摘要 | JSON 相等；队长名逐字相等；银两正确 | LocalPersistenceUnicodeAndScaleTests.I1_LeaderNameWithUnicodeEmojiSurrogatesAndEscapes_RoundTripsUnchanged |
| I2 | P1 | 根目录含中文/空格/`#`/`&` 时五个存储全部正常 | 根 `照夜天涯 用户目录 #1 & co` | 五个存储各写一次；新实例读回 | 文件集合正确；读回内容相等（在线设置已归一化） | LocalPersistenceUnicodeAndScaleTests.I2_RootDirectoryWithUnicodeSpaceHashAndAmpersand_AllStoresWork |
| I3 | P2 | 性能冒烟：存+读 < 500ms | 预热一轮 | `Stopwatch` 计一次存+读 | < 500ms；典型存档非空 | LocalPersistenceUnicodeAndScaleTests.I3_TypicalSaveAndLoad_UnderHalfSecond |

备注（I3）：典型存档为 1~2 名角色的小存档，不含大地图/长日志；大存档规模性能列入 §5。

### J. 日志行为（P2）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| J1a | P2 | 损坏文件时记 Warning | 捕获日志；槽 1 为非 JSON 或空 | `TryLoad(1)` | 恰 1 条 Warning 且含路径；无 Error | LocalPersistenceLoggingTests.J1_CorruptedSaveFile_TryLoadLogsWarningWithPath |
| J1b | P2 | 版本不匹配时记 Warning | 信封 v0；存档 CurrentVersion-1 | `TryLoad(1)` | 有 Warning；无 Error；原因正确 | LocalPersistenceLoggingTests.J1_VersionMismatch_TryLoadLogsWarning |
| J1c | P2 | 缺失文件不记 Warning | 空目录 | `TryLoad(1)` | 无任何日志 | LocalPersistenceLoggingTests.J1_MissingFile_TryLoadDoesNotLogWarning |
| J2a | P2 | 成功保存/读取/删除记 Info | 捕获日志 | 存槽 1、读、存自动存档、读、删 | 各有含路径的 Info；无 Warning | LocalPersistenceLoggingTests.J2_SuccessfulSaveAndLoad_LogsInfoWithPath |
| J2b | P2 | 信封 v1 + 当前存档版本：可加载、无 Warning、无 Upgraded 日志 | 手写信封 v1 | `TryLoad(1)` | true；Version=1；无 Warning；无 "Upgraded" | LocalPersistenceLoggingTests.J2_UpgradeOfOlderEnvelopeVersion_LogsInfoOnlyWhenPayloadVersionChanges |

### K. 守卫收紧（Architecture）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| K1 | P0 | 规则 H12 同时匹配 `new LocalXxxStore(` 与 `LocalXxxStore x = new(` | 真实 Godot 宿主树 | 扫描 `src/Game.Godot` | 两种形式均无违规（当前树通过） | ArchitectureSourceBoundaryGuardTests.GodotHost_BuildsLocalStoresOnlyThroughHostStores（规则 `HostStoreConstructionRule` 已扩展） |
| K2 | P0 | 新增规则 H12b：字段/属性初始化器直取 `Game.Logger`/`GameRoot.Logger` 必须报告 | 真实 Godot 宿主树 | 扫描 `src/Game.Godot` | 无违规 | 同上（`ScanHostLoggerFieldInitializers`，规则 `HostLoggerFieldInitializerRule`） |
| K3 | P0 | 负例：目标类型 new 被报告 | 沙盒目录 | 写 `LocalSaveStore store = new(dir, create, logger);` 与一行经工厂构造 | 恰 1 条违规，RuleId `H12.host-stores-factory-only`，指向目标类型 new 那行 | ArchitectureGuardNegativeTests.HostStoreGuard_DetectsTargetTypedNewWithDeclaredStoreType |
| K4 | P0 | 负例：字段初始化器形式目标类型 new 被报告 | 沙盒 | `private LocalUserSettingsStore _settings = new(dir, logger);` + 工厂行 | 恰 1 条 | ArchitectureGuardNegativeTests.HostStoreGuard_DetectsFieldInitializerWithTargetTypedNew |
| K5 | P0 | 负例：显式与目标类型两形式同文件都报告 | 沙盒 | 一文件三行（显式 new、目标类型 new、工厂） | 恰 2 条，行号 1、2 | ArchitectureGuardNegativeTests.HostStoreGuard_ExplicitTypeAndTargetTypedConstruction_BothReported |
| K6 | P0 | 负例：初始化器直取 `Game.Logger` / `GameRoot.Logger` 被报告（含属性初始化器、lambda 捕获） | 沙盒 | 4 种写法各一行 | 恰 1 条，RuleId `H12b.host-no-logger-field-initializer` | ArchitectureGuardNegativeTests.HostLoggerGuard_DetectsGameLoggerInFieldInitializer |
| K7 | P0 | 反例：方法体内读取、延迟 logger、工厂构造不被误报 | 沙盒 | 5 种写法 | 0 条 | ArchitectureGuardNegativeTests.HostLoggerGuard_DoesNotFlagDeferredOrMethodBodyAccess |

备注（K）：既有负例 `HostStoreGuard_DetectsDirectStoreConstructionInHost` 继续覆盖显式 `new LocalSaveStore(` 形式。已知局限：字符串字面量中恰好含 `Game.Logger` 的字段初始化器会被 H12b 误报（行级正则无语法分析），未纳入反例。

### L. JsonContentLoader.LoadFromJson（补充）

| 编号 | 分级 | 测试目标 | 前置条件 | 执行步骤 | 预期结果 | 对应测试方法 |
|---|---|---|---|---|---|---|
| L1 | P1 | null → ArgumentNullException | — | `LoadFromJson(null)` | 抛 `ArgumentNullException` | Game.Tests.JsonContentLoaderLoadFromJsonTests.LoadFromJson_Null_ThrowsArgumentNullException |
| L2 | P1 | 非法 JSON → ContentLoadException | — | 4 种非法输入（非 JSON/空/null/数组） | 抛 `ContentLoadException`，Code=`content_deserialize_failed` | Game.Tests.JsonContentLoaderLoadFromJsonTests.LoadFromJson_InvalidJson_ThrowsContentLoadExceptionWithDeserializeFailedCode |

## 3. 边界规格表

每个有上下限的对象按"0、最小值、最小值-1、最大值、最大值+1、超长、非法类型"七点列出。判定以代码为准。

| 对象（合法范围） | 0 | 最小值 | 最小值-1 | 最大值 | 最大值+1 | 超长/极端 | 非法类型 |
|---|---|---|---|---|---|---|---|
| 槽索引（1..4） | `ArgumentOutOfRangeException`（B2b） | 1 合法（B2a） | 即 0，同"0"列 | 4 合法（B2a） | 5 抛 `ArgumentOutOfRangeException`（B2b） | `int.MaxValue` / `int.MinValue` 均抛（B2b） | 不适用：编译期 `int` |
| 信封版本（1..2） | `EnvelopeVersionMismatch`（B10） | 1 合法，可加载且无 Upgraded 日志（J2b） | 即 0，同"0"列 | 2（CurrentVersion）合法（B1） | 3 → `EnvelopeVersionMismatch`（B11） | `int.MaxValue` → `EnvelopeVersionMismatch`（B11）；负数（B10） | `"Version":"two"` → `InvalidFormat`（B9） |
| 存档版本（MinimumMigratableVersion..CurrentVersion，两者同为 46） | `SaveVersionMismatch`（B12） | 46 合法，加载后 `Version==CurrentVersion`（B13） | 45 → `SaveVersionMismatch`（B12） | 46 合法（B1） | 47 → `SaveVersionMismatch`（B12） | `int.MaxValue` → `SaveVersionMismatch`（B12） | `"Version":"many"` → `InvalidFormat`（B9） |
| 档案版本（2..5） | false（D3） | 2 可加载（D4b） | 1 → false（D3） | 5 可加载（D4b） | 6 → false（D4a） | `int.MaxValue` → false（D4a） | `"Version":"five"` → false（D5） |
| 设置版本（恒等于 2） | false（E3） | 2 合法（E1） | 1 → false（E3） | 2 合法（E1） | 3 → false（E3） | `int.MaxValue` → false（E3） | `"Version":"two"` → false（E4） |
| 在线设置版本（恒等于 1） | false（F7） | 1 合法（F5a） | 即 0，同"0"列 | 1 合法 | 2 → false（F7） | `int.MaxValue` / -1 → false（F7） | `"Version":"1"` → false（F8） |
| 在线设置超时 ms（clamp [500, 30000]，不拒绝） | 0 → 500（F1） | 500 → 500（F1） | 499 → 500（F1） | 30000 → 30000（F1） | 30001 → 30000（F1） | `int.MinValue` → 500、`int.MaxValue` → 30000（F1） | 文件中 `"TimeoutMilliseconds":"fast"` → false（F8） |
| 在线身份版本（恒等于 1） | TryLoad false，`LoadOrCreate` 新建（G4） | 1 合法（G1/G2） | 即 0，同"0"列 | 1 合法 | 2 → 新建（G4） | `int.MaxValue` → 新建（G4） | `"Version":"1"` → 新建（G5） |
| GuestId（`guest_` + 字母数字/_/- ，16..80 字符） | 空串 → 非法，新建（G3） | 16 字符合法（G3b） | 14 字符 → 非法（G3b） | 80 字符合法（G3b） | 81 字符 → 非法，新建（G3/G3b） | 81 字符见左 | 含 `!` → 非法（G3）；`Guest_` 大小写 → 非法（G3b）；文件 `"CreatedAtUtc":"oops"` → 新建（G5） |

## 4. 中断矩阵

行 = 外部中断事件，列 = 事件发生时正在做的事。等级：A = 已有直接用例；B = 经共享机制（`AtomicFileWriter` 或 `LocalSaveStore`）间接覆盖；C = 单元测试难以构造，需实机/专项（见 §5）；"不适用"= 该组合在单进程运行时不可能或无意义。

| 中断事件 \ 正在做的事 | 存档 | 读档 | 改设置 | 改在线设置 | 首次启动无文件 |
|---|---|---|---|---|---|
| 写到一半崩溃（只有临时文件） | A：C4、AtomicFileWriterTests.TempWriteFailure | A：C4、C3b（MissingFile，旧档不受影响） | B：AtomicFileWriterTests.TempWriteFailureAfterPartialBytes；回落 E2 | B：同左；回落 F6 | A：C4（无目标）、D2/E2/F6/G1 回落 |
| 临时文件残留 `.tmp-xxxx` | A：C3a（下次写入不受影响） | A：C3a、C3b | B：同机制（残留名不匹配目标） | B：同机制 | B：同机制；G1 不读残留 |
| 目标被独占占用（杀毒/同步盘） | A：B21a、B21b | 不适用：占用者持有句柄，读者只会读到自己 | B：AtomicFileWriterTests.ReplaceFailureWithLockedTarget | B：同左 | 不适用：无目标可占用 |
| 并发写（两写者） | A：C2（竞争退化为 IOException，不损坏） | A：C1 写者侧（IOException 重试） | C：单进程单写者假设，待补充 | C：同左 | A：C2 隐含首写竞争（Move 失败重试） |
| 读时正在写 | A：C1（写者 IOException 仅共享冲突） | A：C1（torn=0）；**瞬态 MissingFile / InvalidFormat 为已知现象，见 §5** | C：待补充 | C：待补充 | 不适用 |

## 5. 待补充池

以下为单元测试无法或难以覆盖、需要实机或专项验证的点：

1. **真实 Godot `user://` 路径解析**：宿主 `HostStores` 用 `ProjectSettings.GlobalizePath` 产生根目录，测试不能引用 Godot；需在 Godot 实机或 `PreviewGameBootstrap` 冒烟中验证（含中文用户名目录、`--dev-action` 隔离根）。
2. **掉电时目录项 fsync**：`AtomicFileWriter` 只 fsync 文件内容，不 fsync 父目录；断电可能丢失最近一次换名。需实机掉电模拟或专项审查（设计上已声明）。
3. **杀毒/云同步软件长期占用目标**：B21 只验证 `FileShare.None` 的瞬时占用；真实软件的占用时长与重试策略需实机。
4. **secret 落盘明文**：`BattleReportSigningSecret` 以明文 JSON 存于 `online-settings.json`，测试只能保证不进日志（F9）；隐私/合规评估需产品与安全侧决定（是否改用系统凭据库/DPAPI）。
5. **多进程同时写同一用户目录**：C2 只覆盖同进程两任务；跨进程竞争依赖 OS 文件锁语义，需专项。
6. **后台写盘时的瞬态读失败（本次新发现）**：Windows 上 `File.Replace` 换名瞬间目标名短暂不存在，`TryLoad`/`HasSave`/`GetSlotSummaries` 会返回瞬态 `MissingFile`；并发 `ReadAllText` 的共享冲突被 `catch (Exception)` 映射为 `InvalidFormat` 并记 Warning。当前运行时存/读档均在主线程，无用户可见影响；若未来引入后台存档线程，建议：(a) `TryReadEnvelope` 把 `IOException` 与 `JsonException` 分开映射（新增 `IoError` 原因或内部重试）；(b) `GetSlotSummaries` 对瞬态 `MissingFile` 做一次重试。需产品决策后补用例。
7. **存档迁移步骤**：`SaveMigrationChain.DevelopmentDefault` 为空，无法构造"旧版本可迁移存档"（B13 只锁下界点）。注册首个迁移步骤时需补：步骤 FromVersion 可加载且升级到 CurrentVersion、升级日志、坏步骤（产出版本不匹配）被拒。
8. **大存档规模性能**：I3 只测 1~2 名角色的小存档；大地图 `WorldMapState`、长 `BattleHistory`、大量任务状态的存+读耗时未测（需构造接近真实的存档）。
9. **`GameProfile` 带 `Profile` 字段的档案**：`GameProfileRecord.Profile` 为可空引用，当前 `Create` 置 null；带 `Profile` 对象的序列化形态未被任何用例覆盖（需确认是否仍有生产路径写入该字段）。
10. **`LocalProfileStore` 版本 2/3/4 的语义差异**：存储接受 2..5，但各版本字段缺省值如何回落未测（需各版本样本文件）。

## 6. 回归选测

| 改动位置 | 必跑集合 |
|---|---|
| `AtomicFileWriter.cs` | AtomicFileWriterTests + C1~C4 + B17/B18/B21 + ArchitectureSourceBoundaryGuardTests.LocalStores_WriteThroughAtomicFileWriter |
| `FileSystemUserDirectory.cs` / `IUserDirectory` 适配器 | A 全组 + I2 + B17 |
| `LocalSaveStore.cs` | B 全组 + C1~C4 + H1~H3 + J 全组 + I1/I3 |
| `LocalSaveEnvelope` / `SaveGame` 版本常量 / `SaveMigrationChain` | B10~B13 + J1b/J2b + FrameworkStateBoundaryTests（UpgradeToCurrent） |
| `LocalProfileStore.cs` / `GameProfileRecord` | D 全组 + I2 + GameProfileTests |
| `LocalUserSettingsStore.cs` / `UserSettingsRecord` | E 全组 + I2 |
| `OnlineSettingsRecord.cs` / `LocalOnlineSettingsStore.cs` | F 全组 + I2 + HttpOnlineServiceTests（消费 BaseUrl/Timeout） |
| `OnlineIdentityRecord` / `OnlineIdentityState` / `LocalOnlineIdentityStore.cs` | G 全组 + I2 + OnlineFrameworkServiceTests |
| `GameJson.Default`（序列化选项/转换器） | B1、B9、D1、E1、F5、G1、H1、I1 + ContentAndReplayTests |
| Godot 宿主 `Persistence/HostStores.cs`、`DeferredGameLogger.cs` 或任何节点字段初始化器 | Architecture 全组（重点 H12/H12b） |
| `JsonContentLoader.LoadFromJson` | L1/L2 + ContentLoadingTests |

过滤命令：

```bash
cd "D:/proj/iml/iml"
DOTNET_CLI_UI_LANGUAGE=en dotnet test test/Game.Tests/Game.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~Persistence|FullyQualifiedName~FileSystemUserDirectory"
DOTNET_CLI_UI_LANGUAGE=en dotnet test test/Game.Tests/Game.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~Architecture"
```
