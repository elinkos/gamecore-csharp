# iml 与 GodotGameFramework（GGF）架构对比分析

> 性质：本文件是只读对比研究记录，未修改任何生产代码。
> 远程仓库：`https://github.com/nuoyanruoshui/GodotGameFramework.git`（下称 GGF），采样 commit：`6d96b6df041d023f27fea09ebea46dd56e251408`（2026-11-04T15:55:34+08:00，分支 main，clone depth 50，最近 53 个提交，最早可见提交 2026-09-06）。License：MIT（`LICENSE:1-3`，Copyright (c) 2026 NuoYan）。
> 本地仓库：`D:/proj/iml/iml`（非 git 仓库，无 commit 可引用；本地结论以文件相对路径:行号引用）。
> 本地历史证据基线：[framework-acceptance-report.md](framework-acceptance-report.md) 与 [framework-acceptance-review.md](framework-acceptance-review.md)（2026-11-10，review §5 判定 approved=true）。本分析对关键结论做了代码级复核，但**本会话未重跑** .NET 测试、Godot 实机脚本与 gmtool 测试（见"未验证限制"）。
> 声明：本对比不宣称任何实测性能；未运行的项目明确标注"未运行"。

## 0. 执行摘要

两个项目不是同一类东西：

- **GGF** 是 Game Framework（Unity 的 gameframework.cn，作者 Jiang Yin）向 Godot 4.7 + .NET 8 的 C# 移植。定位是**通用游戏框架库**：16 个组件（事件/FSM/流程/资源/实体/UI/音频/本地化/对象池/数据表/设置/WebRequest/下载/调试器/网络 + 存档，`GF.cs:36-212`）+ 存档系统，附带一个示例游戏 TheGame（猫弹射小游戏）与 AI 开发工作流（`.claude/` 17 个活跃技能、11 条规则、12 个钩子脚本、22 篇子系统文档）。`main` 分支含示例，README 声称有 `Empty` 纯框架分支（本次未验证该分支存在，网络受限无法 ls-remote）。
- **iml** 是一个**内容型 RPG 框架**：规则（Game.Core/Game.Application，强类型 C#）、内容（JSON+Story DSL 的 ContentPackage）、宿主（Game.Godot 表现层）、Headless CLI、Go 语言 gmtool 在线后端，边界靠架构守卫测试强制。

按用户目标（多游戏包、多玩法、强类型 C# 规则+数据组合、规则脱离 Godot、Godot 仅宿主表现、离线优先可选联网、AI 长期维护）：

1. **按用户目标，iml 明显更合适**。iml 的 Core/Application 通过程序集引用守卫强制不依赖 GodotSharp（`test/Game.Tests/Architecture/ArchitectureDependencyGuardTests.cs:23`），且有两个真实游戏包（xianwu/cardduel）走同一装载引擎；GGF 的"纯 C# 核心层"存在反例（`Utility.Path.cs:49` 直接调用 `ProjectSettings.GlobalizePath`），且其"规则"层（TheGame 的 GameScripts）直接继承 Godot 节点类型，事件按 int ID 订阅、配置为 Luban 单例二进制表，"多游戏包"只有资源子包（.pck）概念，没有规则包/身份/存档隔离概念。
2. **纯 Godot 项目开发便利性，GGF 更好**。它给的是"源码即拿即用"的 UI 组/实体组/对象池/音频/本地化/调试器/存档组件，全部 `[Export]` 参数化、有 Inspector 插件可视化；iml 的框架层（GameSession 有 87 个公开 get-only 属性，其中 77 个 `*Service` 类型，`src/Game.Application/GameSession.cs:177-257`）围绕自家 RPG 领域设计，移植到另一种玩法需要按本包约定重建。注意：本会话未运行 GGF，"可运行性/性能"未验证。
3. **对方明确胜出的部分**：UI/实体/资源/音频/本地化/调试器组件的源码完整度与 Godot 适配、基于 .pck 的资源子包+差量热更链路（版本清单→差量下载→SHA256 校验→回退目录）、22 篇子系统文档、`.claude` AI 工作流（规则/技能/钩子，含 test-standards）、编辑器插件（组件监视/脚本生成器/子包可视化导出）。
4. **本地仍有的真实不足**：存档落盘非原子（`LocalSaveStore.cs:52` 直接 `File.WriteAllText`，无 temp+rename）；无 CI（无 `.github`）；本地无 git 基线（验收报告 §4 自述无法二分 ObjectDB 泄漏）；`GameSession` 是巨型组合根；GM/内容工具链分散在 PowerShell 脚本+Go gmtool，无统一编辑器。
5. **值得借鉴**：热更子包链路、UI 组/实体组对象池参数化、调试器组件、`.claude` 规则体系、`[Conditional]` 日志分级。**不值得搬**：GGF 的反射按命名约定取模块（`GameFrameworkEntry.cs:69`）、int ID 事件、无版本化存档（`ArchiveSystem` 目录+数据两文件，无 schema 版本与迁移）。

## 1. 样本范围与方法

### 本地采样

- 全部 4 份 architecture 文档（含两份验收文档，全文读过）。
- 代表源码：`engine-free-rpg.csproj`、`global.json`、`src/Game.Core/Game.Core.csproj`、`src/Game.Application/Game.Application.csproj`、`src/Game.Application/GameSession.cs`（组合根，279 行）、`src/Game.Application/SaveGameService.cs`、`src/Game.Godot/Persistence/LocalSaveStore.cs`（全文）、`src/Game.Godot/World.cs`（前 60 行）、`src/Game.Content/Loading/ContentPackage.cs`（前 60 行）、`src/Game.Content/Games/CardDuelGamePackage.cs`（前 50 行）、`src/Game.Core/Persistence/SaveGame.cs`/`SaveMigration.cs`（grep 定位）、`src/Game.Core/Event/EventDefinitions.cs`（grep 定位）、`src/Game.Headless/Program.cs`（grep 结构）、`test/Game.Tests/Architecture/`（7 个守卫测试的断言结构）。
- 规模统计（本会话实测）：`src` 571 个 .cs、89135 行；`test` 101 个 .cs、37389 行；`src/Game.Core` 281 个 .cs。
- CI 检查：`ls .github` 无结果；maxdepth 2 无 yml/yaml 工作流文件——**本地无 CI 配置**（与"本地无 git 仓库"一致）。

### 远程采样（commit 6d96b6d）

- 全量结构树 + 扩展名统计（438 个 .cs、221 个 .dll、241 个 .md、49 个 .pck、18 个 .sh、5 个 .gd）。
- 精读：`GameFrameworkEntry.cs`、`GameFrameworkModule.cs`、`GameEntry.cs`、`GF.cs`（前 70 行）、`Event/EventManager.cs`、`Base/EventPool/EventPool.cs`（前 90 行）、`Event/EventComponent.cs`（前 80 行）、`Archive/ArchiveSystem.cs`（前 120 行）、`Json/EasySave.cs`（前 110 行）、`TheGame/GameScripts/GameProto/ConfigSystem.cs`（全文）、`Resource/DefaultResourceLoadHelper.cs`（全文）、`Resource/ResourceComponent.cs`（grep 定位）、`TheGame/MainPack/Scripts/Procedure/ProcedureUpdate.cs`（前 90 行）、`GameFramework/Network/NetworkManager.cs`（grep 定位）、`addons/asset_bundle/`（3 个 .gd 的 grep）、`GodotProject.csproj`（全文）、`.claude/rules/test-standards.md`（前 60 行）、`.claude/settings.json`（hooks 段）、README.md（前 150 行）。
- tests/CI 检查（本会话实跑命令）：`find -name "*.yml"` 无结果；`find -name "*.yaml"` 唯一命中 `Godot/.claude/docs/workflow-catalog.yaml`（AI 工作流阶段目录，`/help` 与 `/gate-check` 用，phase gate verdict 为 ADVISORY，`workflow-catalog.yaml:14-15`），**不是 CI**；仓库无 `.github`、无 `.yml` 工作流。**GGF 仓库内没有任何自动化测试与 CI**；`.claude/rules/test-standards.md` 只是对 GDScript 测试的规范描述（示例用 `assert_eq`，即 GUT 风格），仓库中无对应测试文件。
- 钩子接线核对：`.claude/settings.json:63` 已接线 `bash .claude/hooks/validate-push.sh`（PreToolUse 钩子，timeout 10）；该脚本对保护分支（develop/main/master）仅 stderr 提醒并 `exit 0`（阻断分支 `exit 2` 被注释，`validate-push.sh:42-47`）；`docs/hooks-reference/pre-push-test-gate.md` 只是文档模板，未在 settings 中接线。hooks 目录共 12 个 .sh（session-start/stop、log-agent、notify、validate-* 等）。
- TheGame 示例规模：68 个 .cs、6288 行（本会话实测）。
- 模块清单核对：`Framework/GameFramework/` 下 19 个目录（Base/DataNode/.../WebRequest + Properties 三个非组件目录）；README 口径为 16 组件+存档，GF.cs 静态门面暴露 16 个组件属性（`GF.cs:36-212`）。

### 没找到不等于不存在

- GGF 的 `Empty` 分支、Git LFS 大文件、及未采样到的 `.claude/hooks` 具体脚本细节未验证。
- 本地 `data/`、`jyxr_tools` 插件、`gmtool` 全部内部代码未逐文件精读（gmtool 侧结论引用验收报告+复核的实测记录）。

## 2. 比较表

| 维度 | iml（本地） | GGF（远程 6d96b6d） |
|---|---|---|
| 定位 | 内容型 RPG 框架（自带一款游戏+一个卡牌第二玩法） | 通用游戏框架库（UGF/Unity GameFramework 的 Godot 移植）+ 猫弹射示例 |
| 规则与 Godot 分离 | 强制：程序集引用守卫断言 Core/Content/Application/Infrastructure/Headless/StoryDsl 不引用 GodotSharp（[ArchitectureDependencyGuardTests.cs:23](test/Game.Tests/Architecture/ArchitectureDependencyGuardTests.cs)） | 口头约定 + 少量破例：README 称 `GameFramework/` 不引用 Godot 类型，但 `Framework/GameFramework/Utility/Utility.Path.cs:49` 调用 `ProjectSettings.GlobalizePath`；`Procedure/ProcedureBase.cs:9` `using GodotGameFramework`（核心层反向引用运行时层命名空间） |
| 强类型规则+数据组合 | Core 281 个 .cs 强类型领域模型；ContentPackage 约 50 类强类型定义列表（`src/Game.Content/Loading/ContentPackage.cs:10-60`）；JSON 内容 2887 行校验器（`JsonContentLoader.Validation.cs`） | Luban Excel→强类型 C# 表+二进制数据（`ConfigSystem.cs:42` `new Tables(LoadByteBuf)`）；配置即数据表，无引用解析/校验管线 |
| 多游戏包 | ContentPackageReader 同一装载引擎+每包独立 Identity（GameId/PackageVersion/ContentSchemaVersion，`src/Game.Content/Games/CardDuelGamePackage.cs:28-29`）+ 存档 GameId 防护；两包 headless 实测路径（验收报告 §2 G2） | 无规则包概念；多游戏=资源子包（.pck）+SHA256 差量热更（`ProcedureUpdate.cs:30`）；Luban 表为单一全局 `ConfigSystem.Instance`（`ConfigSystem.cs:17`），两游戏无法并置两套表 |
| Godot 耦合（宿主层） | 规则程序集被守卫强制不依赖 GodotSharp；但宿主直接耦合全栈：`engine-free-rpg.csproj:19-22` 引用 StoryDsl.Runtime/Game.Content/Game.Application/Game.Infrastructure 四项目，Game.Godot 81 个文件 `using Game.Core`、4 个 `using Game.Content`、1 个 `using Game.Infrastructure`（如 `BattleAssetPreloader.cs:1-4` 直接用 Core.Battle/Core.Model.Character，`GodotContentPackageLoader.cs` 用 Game.Content）；`World.cs:27` 调 Application 服务 | 双层：GodotComponent/GameEntry/GF 门面（`GameEntry.cs:8,46`），TheGame 玩法脚本直接继承 `CharacterBody2D` 等 Godot 节点 |
| 事件系统 | 类型化 SessionEvents + 严格 deferral + UI 订阅故障隔离（验收报告 G5，含实机 fault smoke） | int ID + `EventHandler<GameEventArgs>`（`EventComponent.cs:68-72`），`lock(m_Events)` 队列（`EventPool.cs:69`），AllowMultiHandler/AllowNoHandler 模式；无订阅者故障隔离机制 |
| 存档 | v46 版本化 SaveGame + 迁移链（`src/Game.Core/Persistence/SaveGame.cs:54,323`）、读档失败五类原因分类（`LocalSaveStore.cs:12-18`）、GameId 防护、幂等战斗结算（验收报告 G4）；**但落盘非原子**（`LocalSaveStore.cs:52` 直接 `File.WriteAllText`，无 temp+rename） | `ArchiveSystem<T,U>` 泛型 Catalogue+Data 两文件、AES-256 可选（`ArchiveSystem.cs:24,45`）；无版本号、无迁移、无幂等；`EasySave.cs:35` 直接 `StreamWriter` 覆写（同非原子） |
| 网络/在线 | 离线核心不依赖在线；Infrastructure 独占 System.Net（守卫测试断言）；Go gmtool 后端：SQLite 任务链 claim 单事务/幂等/并发（验收报告 G8，review §5 approved） | `NetworkManager` TCP/TcpWithSyncReceive 通道+心跳（`NetworkManager.cs:245-249`），纯客户端 socket 封装；TheGame 未使用（grep 无命中）；热更走 HTTP 版本清单+差量 pck |
| 故障恢复/幂等 | 战斗 RunId 幂等结算+读档自动恢复、生命周期 Failed 终态/旧令牌拒绝、persistence-acceptance 实机验收（验收报告 G3/G4/G6） | 存档读取失败仅返回 null（`EasySave.cs:46-58`）；ProcedureUpdate 有损坏包检测+重试+回退目录（`ProcedureUpdate.cs:34,182-242`），但属下载域，非存档域 |
| 测试 | Game.Tests 915/915 + StoryDsl.Runtime.Tests 9/9 + StoryDsl.DetectiveConsumer.Tests 2/2 = 三项目合计 926/926（验收报告 §3 实测记录，本轮未重跑）；101 个测试文件 37389 行；架构守卫测试组 | **仓库内零测试、零 CI**（find/grep 实测无结果） |
| CI | 无 `.github`（本地无 git 仓库，CI 本来也无处可挂） | 无 `.github`、无 `.yml`；唯一 `.yaml` 是 `.claude/docs/workflow-catalog.yaml`（AI 工作流阶段目录，/gate-check 判定 ADVISORY，非 CI） |
| 内容工具 | gmtool（Go）：任务/物品/商店/邮件管理端；PowerShell 内容管线（脚本 22 个）；Story DSL+schema | 编辑器插件（组件监视、UIForm/Entity 脚本生成器、子包可视化导出、本地化导出、路径常量生成）；Luban Excel 工作流 |
| 分发/维护成熟度 | 无 git、无 CI、无 release；SDK pin 4.7.2（global.json）；文档量大（docs/ 30+ 篇，含验收链） | MIT、GitHub 托管、53+ 提交、多贡献者（merge PR #2、双 remote merge）、`Empty` 分支分发口径、22 篇系统文档；但 commit message 质量低（"2"、"BUG修复"） |
| AI 长期维护 | AGENTS.md/CLAUDE.md、dev-logs、验收报告+独立复核双链证据文化 | `.claude` 17 活跃技能+11 规则文件+12 钩子脚本（validate-push.sh 仅警告不阻断，pre-push-test-gate.md 为未接线的文档模板），22 篇结构化文档供 AI 读取 |

## 3. 证据细节

### 3.1 远程核心入口与模块生命周期

- 模块注册表是静态链表+反射创建：`GameFrameworkEntry.cs:18`（静态 `s_GameFrameworkModules`）、`:69`（`Type.GetType(moduleName)` 按接口名推导实现类型）、`:104`（`Activator.CreateInstance`）。这意味着纯 C# 核心层的"解耦"依赖**命名约定**（接口 `IFoo` ↔ 实现 `Foo` 必须同命名空间），编译期不保证。
- Godot 侧驱动：`GameEntry.cs:46` 每帧 `GameFrameworkEntry.Update(elapseSeconds, realElapseSeconds)`；`:8` `GameEntry : GodotComponent`；`:71-83` 组件查找是 O(n) 链表遍历。关机支持 None/Restart/Quit 三态（`GameEntry.cs:94-125`），Restart 走 `ReloadCurrentScene()` 并重置静态状态（`GameEntry.cs:18-21`）。
- 模块优先级决定 Update 顺序与 Shutdown 逆序（`GameFrameworkModule.cs:13-21`、`GameFrameworkEntry.cs:38-43`）。

### 3.2 远程事件/依赖注入

- 事件：`EventManager` 包装 `EventPool<GameEventArgs>`（`EventManager.cs:20-22`），按 **int ID** 订阅（`EventComponent.cs:68-72` `Subscribe(int id, EventHandler<GameEventArgs> handler)`）。队列在 `lock` 内同步分发（`EventPool.cs:69-75`）。没有订阅者异常隔离配置——任一 handler 抛异常会中断同轮分发（本会话未运行验证，依据读码：分发循环无 try/catch 包裹 handler 调用，`EventPool.cs:69-75`）。
- 依赖注入：**没有 DI 容器**。核心层用反射命名约定取模块，Godot 层用静态门面 `GF.Event/.UI/.Resource`（`GF.cs:36-212`，16 个组件属性 + `ArchiveSystem`）与 `SingletonSystem`（`Singleton.cs`/`SingletonNode.cs`）。`ConfigSystem` 是手写单例（`ConfigSystem.cs:17`）。

### 3.3 远程 UI/资源/场景

- UI：`UIComponent` 支持组、实例对象池（容量/过期/优先级 `[Export]` 参数化，`UIComponent.cs:30-65`）、UIFormHelper 类型字符串反射创建（`UIComponent.cs:58` `m_UIFormHelperTypeName`）。
- 资源：`DefaultResourceLoadHelper` 直接封装 `ResourceLoader.LoadThreadedRequest/Get`（`DefaultResourceLoadHelper.cs:30-38`）与 `FileAccess`；`ResourceComponent.cs:169` 提供 `Godot.ResourceLoader.Load(path)` 同步捷径。即：**资源加载深度绑定 Godot 资源系统**，无自定义打包/寻址层（打包在 .pck 子包里解决）。
- 场景：`SceneComponent`/`DefaultSceneHelper` 包装场景切换。

### 3.4 远程存档

- `ArchiveSystem<T,U>`（`ArchiveSystem.cs:24`）：Catalogue 列表 + 按 UnitId 单文件 Data，`user://` 下 AES-256 可选加密。保存即整体覆写（`ArchiveSystem.cs:45-70`）。`LoadAsync` 有一个值得肯定的细节：文件存在但读取失败时拒绝覆盖（`ArchiveSystem.cs:113-129`，注释"仅当文件不存在时才新建存档；文件存在但读取失败时拒绝覆盖，避免吞掉玩家数据"）。但无版本号、无迁移、无写原子性、无幂等/回滚，类注释自称"一个简单的示例存储架构"（`ArchiveSystem.cs:22-23`）。
- `EasySave`：Newtonsoft JSON 薄封装，同步写 `StreamWriter` 覆写（`EasySave.cs:35`），异步用 `Task.Run`+纯 .NET IO 避开 Godot FileAccess 线程安全限制（`EasySave.cs:15,133-135`）。读取失败返回 null（`EasySave.cs:46-58`）。

### 3.5 远程数据加载与网络

- 数据：Luban 管线（Excel→C# 代码+二进制），`ConfigSystem.LoadByteBuf` 从 `res://DataTables` 读（`ConfigSystem.cs:51-59`），失败抛裸 `Exception`。`Tools/Luban` 目录携带 Luban 工具，`TheGame/DataTables/GameConfigs` 为生成产物。
- 网络：`NetworkManager` 支持 TCP/TcpWithSyncReceive 两种 `ServiceType`（`NetworkManager.cs:245-249`）+心跳丢失事件（`:23,84-92`）。这是通用 socket 客户端，不含消息协议实现（需自备 `INetworkChannelHelper`）。TheGame 未使用（grep `NetworkManager|INetworkManager` 在 TheGame 无命中）。
- 热更：`ProcedureUpdate`（`ProcedureUpdate.cs:30`）版本清单→差量包下载→SHA256 校验→本地完整性校验→重下损坏包（`:234-242`），MaxRetries=3+退避（`:34`），目录选择"配置→安装目录（可写检测）→user:// 回退"（`:45-90`）。这是远程仓库工程化程度最高的部分。

### 3.6 远程 tests/CI 与钩子

实跑命令与结果（本会话）：

```bash
find <repo> -type d -name "tests" -not -path "*/.git/*"   # 无输出
find <repo> -name "*_test.gd" -o -name "test_*.gd"        # 无输出
grep -rln "xunit\|nunit\|MSTest\|\[Fact\]\|\[Test\]" ...  # 无输出
find <repo> -name "*.yml" -not -path "*/.git/*"           # 无输出
find <repo> -name "*.yaml" -not -path "*/.git/*"          # 唯一命中 .claude/docs/workflow-catalog.yaml
ls <repo>/.github                                         # 不存在
```

`.claude/rules/test-standards.md` 存在且规范详细（命名/AAA/隔离/回归测试要求），但仓库内无任何测试文件与其对应——**规范与实现脱节**。
钩子：`.claude/settings.json:63` 接线 `bash .claude/hooks/validate-push.sh`（PreToolUse，timeout 10）；脚本对保护分支（develop/main/master）仅 stderr 提醒并 `exit 0`（阻断分支 `exit 2` 被注释，`validate-push.sh:42-47`）；`docs/hooks-reference/pre-push-test-gate.md` 只是文档模板，未在 settings 中接线。hooks 目录共 12 个 .sh。

### 3.7 本地关键证据

- 分离强制性：`test/Game.Tests/Architecture/ArchitectureDependencyGuardTests.cs:23`（Theory 六程序集断言不引用 GodotSharp）、`:36-45`（Core 不引用其他 Game.*）、`:81-94`（规则层不引用 System.Net）、`ArchitectureGuardNegativeTests.cs:40`（守卫自身的负例测试：故意引用 GodotSharp 必须被检出）。
- 组合根：`src/Game.Application/GameSession.cs:11`（构造注入），`:177-257` 87 个公开 get-only 属性（77 个 `*Service` 类型），`:259-274` ReplaceState/ReplaceProfile/ReplaceOnlineIdentity。
- 多包：`src/Game.Content/Games/CardDuelGamePackage.cs:28-29`（GameId/PackageVersion/ContentSchemaVersion 身份）、`:46`（ValidateIdentity）；`src/Game.Headless/Program.cs:74-97`（同一装载引擎加载任意包目录并构造 GameSession）。
- 存档：`src/Game.Core/Persistence/SaveGame.cs:54`（CurrentVersion 常量）、`:323`（UpgradeToCurrent 迁移链）；`src/Game.Core/Persistence/SaveMigration.cs:62-68` 文档注释明确"开发期默认链为空——除当前版本外的所有旧档都被拒绝（项目策略：不承诺旧档兼容）；接口与链结构就绪"；`src/Game.Godot/Persistence/LocalSaveStore.cs:52`（**非原子写**）；`:12-18`（读档失败五类原因）。
- 落盘非原子不止存档：本地五个持久化存储类全部直接 `File.WriteAllText`（`LocalSaveStore.cs:52`、`LocalProfileStore.cs:34`、`LocalOnlineIdentityStore.cs:49`、`LocalOnlineSettingsStore.cs:39`、`LocalUserSettingsStore.cs:34`，grep 实测），均无 temp+rename/flush。
- Headless/离线：`src/Game.Headless/Program.cs:321-336`（`BuildOnlineService`：未配置即 `NullOnlineService`）。
- 已知噪声如实引用：验收报告 §5 `-race` 因平台无 cgo/gcc 未执行（`framework-acceptance-report.md:100,178`）；MySQL/PG 迁移未实测（`:151`）。

### 3.8 远程关键引用（固定 commit 链接）

以下链接基于本会话验证过的 clone commit `6d96b6df041d023f27fea09ebea46dd56e251408` 构造（未逐条经网络访问验证，网络多次超时）：

- 模块注册表（静态链表+反射）：[GameFrameworkEntry.cs#L18](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GameFramework/Base/GameFrameworkEntry.cs#L18)、[#L69](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GameFramework/Base/GameFrameworkEntry.cs#L69)、[#L104](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GameFramework/Base/GameFrameworkEntry.cs#L104)
- Godot 侧驱动：[GameEntry.cs#L46](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GodotGameFrameworkCore/Base/GameEntry.cs#L46)、[#L94-125](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GodotGameFrameworkCore/Base/GameEntry.cs#L94)
- 事件 int ID 订阅：[EventComponent.cs#L68](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GodotGameFrameworkCore/Event/EventComponent.cs#L68)
- 事件队列 lock 分发：[EventPool.cs#L69](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GameFramework/Base/EventPool/EventPool.cs#L69)
- 存档示例注释：[ArchiveSystem.cs#L22-23](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GodotGameFrameworkCore/Archive/ArchiveSystem.cs#L22)
- 直接覆写存档：[EasySave.cs#L35](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GodotGameFrameworkCore/Json/EasySave.cs#L35)
- Luban 单例配置：[ConfigSystem.cs#L17](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/TheGame/GameScripts/GameProto/ConfigSystem.cs#L17)
- 纯核心层 Godot 反例：[Utility.Path.cs#L49](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GameFramework/Utility/Utility.Path.cs#L49)
- 核心层反向引用运行时层：[ProcedureBase.cs#L9](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GameFramework/Procedure/ProcedureBase.cs#L9)
- 热更目录选择：[ProcedureUpdate.cs#L45-90](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/TheGame/MainPack/Scripts/Procedure/ProcedureUpdate.cs#L45)
- UI Export 参数化：[UIComponent.cs#L30-65](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GodotGameFrameworkCore/UI/UIComponent.cs#L30)
- 网络通道：[NetworkManager.cs#L245](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/Framework/GameFramework/Network/NetworkManager.cs#L245)
- 日志分级编译开关：[GodotProject.csproj#L16](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/GodotProject/GodotProject.csproj#L16)
- 钩子接线（仅警告）：[.claude/settings.json#L63](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/.claude/settings.json#L63)、[validate-push.sh#L42-47](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/.claude/hooks/validate-push.sh#L42)
- AI 工作流目录（ADVISORY）：[workflow-catalog.yaml#L14-15](https://github.com/nuoyanruoshui/GodotGameFramework/blob/6d96b6df041d023f27fea09ebea46dd56e251408/Godot/.claude/docs/workflow-catalog.yaml#L14)

## 4. 分问题回答

### 4.1 按用户目标哪个更合适

**iml**。逐条对照：

| 用户目标 | iml | GGF |
|---|---|---|
| 多游戏包 | ✅ 包身份+独立内容清单+存档 GameId 隔离，且有两个真实包走通（验收报告 G2） | ❌ 只有资源子包，无规则包/身份/存档隔离 |
| 多玩法 | ✅ cardduel 与 xianwu 共用生命周期 contract（`CardDuelGamePackage.cs:20-25`） | ⚠️ 组件可复用，但玩法逻辑直接绑 Godot 节点，无玩法包结构 |
| 强类型 C# 规则+数据组合 | ✅ Core 强类型领域模型 + JSON→强类型定义+2887 行校验 | ⚠️ Luban 强类型表是"数据"，但规则仍写在 Godot 节点脚本里 |
| 规则脱离 Godot | ✅ 程序集引用守卫强制 + 负例测试 | ⚠️ 大体分层但无机器强制，且已有破例（`Utility.Path.cs:49`） |
| Godot 仅宿主表现 | ⚠️ 规则侧成立（守卫强制 Core/Content/Application/Infrastructure/StoryDsl 不引用 GodotSharp），但宿主表现层直接使用 Core 领域模型（81 文件 `using Game.Core`） | ❌ 实体/UI 直接继承 Godot 类型是官方推荐模式（README "直接继承模式"） |
| 离线优先可选联网 | ✅ 规则层禁 System.Net + NullOnlineService | ⚠️ TCP 封装可用，但无离线/在线架构切换概念 |
| AI 长期维护 | ✅ 双人验收+复核的证据链、dev-logs、AGENTS/CLAUDE | ✅ `.claude` 工作流更系统化，但无测试兜底 |

### 4.2 纯 Godot 项目开发便利性

**GGF 更好**，且差距明显：

- 源码即拿即用 16 组件：UI 组/对象池/实体组/音频组/本地化/设置/下载/调试器/WebRequest，全部 `[Export]` 参数化、有 Inspector 插件可视化（`addons/ComponentInsoector/`）。
- 脚本生成器：UIForm/Entity 的 Ge+Logic partial 自动生成，减少样板。
- iml 没有任何"框架组件"意义上的通用设施——它的 UI 是为自家 RPG 面板写的（`src/Game.Godot/UI/` 下 3109 行的 BattleScreen 等），换一个玩法只能复用 Core 规则，Godot 层基本要重写。
- 如实标注 GGF 便利性的代价：零测试零 CI（§3.6），便利性建立在"无回归防线"之上；README 自述核心层规则无机器强制（§3.1 反例）；本会话未运行 GGF，可运行性/性能未验证。

### 4.3 对方明确胜出的部分

以下均为远程代码实读确认，非 README 转述：

1. **资源热更链路**：版本清单→差量 pck 下载→SHA256→本地完整性校验→损坏重下→多级目录回退（`ProcedureUpdate.cs:30,34,45-90,234-242`），配套 `addons/asset_bundle` 导出插件（`export_plugin.gd:101-113` 导出期自动打包）与 `exported_bundles/` 实物。iml 完全没有对应物。
2. **通用 UI/实体/对象池组件**：组管理+实例池参数化+异步加载回调链（`UIComponent.cs:30-65`、`DefaultResourceLoadHelper.cs:30-38`），iml 无等价物。
3. **调试器组件**：17 个 `*Window.cs` 调试窗口组件（其中 14 个 `*InformationWindow*`，另有 Console/Operations/Settings 等，`DebuggerComponent.*.cs`；`ls | grep -c "Window.cs$"` 实测 17）。iml 只有 headless JSON 诊断输出。
4. **子系统文档**：22 篇（架构/数据流/机制/API/FAQ），iml 的架构文档偏向本项目验收与设计，无逐模块 API 文档。
5. **AI 工作流资产**：`.claude` 17 技能（improve-codebase-architecture、security-audit、perf-profile、reverse-document 等）+11 规则文件+12 钩子脚本（validate-push.sh 仅警告不阻断，pre-push-test-gate.md 为未接线的文档模板）。
6. **编辑器插件群**：脚本生成器、组件监视、子包可视化导出、本地化导出、路径常量生成。
7. **多贡献者协作痕迹**：PR merge、双 remote merge、MIT+GitHub 托管+Empty 分支分发口径——iml 无版本控制基线（连 git 都不是，验收报告 §4 自述无法二分回归）。

### 4.4 本地仍有的真实不足

1. **存档落盘非原子**：`LocalSaveStore.cs:52` 直接 `File.WriteAllText`，进程在写入中途崩溃会留下截断的 slot 文件；多槽+autosave 缓解但不消除。读侧的失败分类（`:12-18`）与版本防护很好，写侧缺 temp+rename。GGF 的 `EasySave.cs:35` 同样非原子——两边都没做，但 iml 的验收标准（G4/G6 幂等/恢复）明显高于自身实现水准。
2. **无 CI、无版本控制**：`ls .github` 无结果、非 git 仓库。926/926 测试与守卫只能靠手工跑验收脚本维持。
3. **GameSession 巨型组合根**：87 个公开 get-only 属性（77 个 `*Service` 类型，`GameSession.cs:177-257`），按玩法/模块的 Composition 目录（`Composition/ProgressionModuleContext.cs` 等）只是部分缓解；新增玩法的服务都汇入同一根。
4. **SaveMigration 当前是空链**：`SaveMigration.cs:66-68` `DevelopmentDefault = new([])`，`SaveGame.cs:49` `MinimumMigratableVersion = CurrentVersion`——即"旧版本存档"会走 `SaveVersionMismatch` 拒绝路径而非迁移。框架宣称的存档演化能力尚未被真实使用过。
5. **内容工具链分散**：22 个 PowerShell 脚本（按 zhaoye 资产逐一生成/审计）+ Go gmtool + Story DSL，无统一编辑器或管线入口；GGF 的 Luban Excel 工作流和编辑器插件在"非程序员内容生产"场景更顺。
6. **Godot 宿主层退出泄漏噪声**：验收报告 §4/§9 记录 `1 ObjectDB instance was leaked at exit`，因无 git 基线无法二分（`framework-acceptance-report.md:82,155`）。
7. **文档总量大但按项目内聚**：对外部团队复用 iml 框架本身的入门文档弱于 GGF 的 22 篇系统文档。

### 4.5 值得借鉴与不值得搬

**值得借鉴（按成本从低到高）**：

1. `[Conditional]` 日志分级编译开关（GGF `GodotProject.csproj:16` DefineConstants 方案）——纯配置，1 小时级。
2. `.claude` 规则文件按目录路径触发的模式（`test-standards.md` 的 `paths: tests/**` frontmatter）——写几个 md 即可。
3. 调试器组件思路：运行时把框架内部状态（对象池/引用池/资源）做成 Inspector 窗口；iml 已有 readiness/diagnostic 服务，缺 Godot 端可视化，成本中。
4. **热更子包链路**（pck 导出插件+版本清单+SHA256+回退目录）：对"内容型游戏发版"价值高，但移植到 iml 需要先解决"内容与规则分离"前提——iml 的内容是 JSON 而非 Godot 资源，反而更适合差量下发，成本中高（导出插件可参考 `export_plugin.gd` 直接用 PCKPacker）。
5. UI/实体实例池参数化（`UIComponent.cs:30-65` 的 Export 字段集）：iml 的 BattleScreen 等大面板若出现实例化瓶颈可引入，成本中。

**不值得搬**：

1. **反射命名约定取模块**（`GameFrameworkEntry.cs:69` `Type.GetType`）：iml 的构造注入组合根在编译期/测试期可验证，换成反射是倒退。
2. **int ID 事件**（`EventComponent.cs:68-72`）：类型化 SessionEvents + deferral + 故障隔离是 iml 验收 G5 的核心，换 int ID 丢掉编译期安全。
3. **ArchiveSystem 整体**：无版本/迁移/幂等，能力是 iml v46 存档体系的子集；其"读取失败拒绝覆盖"细节（`ArchiveSystem.cs:113-129`）可吸收为一条注释级原则，iml 读侧已等价实现。
4. **GF 静态门面 + SingletonSystem**：iml 的 `World.cs:27` 静态 `Game.` 门面已经是准静态耦合，再引入一套全局单例会加重；正确方向是收敛而非扩散。
5. **TheGame 玩法组织方式**（直接继承 Godot 节点 + Ge/Logic partial）：与用户"规则脱离 Godot"目标直接冲突。

## 5. 未验证限制

1. **本会话未运行任何构建/测试**：本地 926/926、headless 双包、Godot 实机脚本、gmtool 测试均引用 2026-11-10 验收报告与复核的记录，未重跑（ask 未要求重跑；判定口径与 [framework-acceptance-report.md](framework-acceptance-report.md) §0 一致）。
2. **GGF 未构建**：438 个 .cs 是否编译通过、TheGame 是否可运行，未验证。221 个 .dll、49 个 .pck 提交在仓库里（二进制入库），构建卫生未知。
3. **GGF `Empty` 分支未验证**：网络受限（三次 `git ls-remote` 均连接失败），分支存在性仅凭 README 自述。
4. **性能未测**：两边均未做任何基准/性能运行，本文不含性能结论。
5. **远程未精读部分**：Fsm/Procedure/Localization/Setting/Sound/DataNode/Debugger 各 Manager 内部、`.claude/hooks` 具体脚本、`Tools/FileServer`、`Tools/Luban` 配置、Godot/docs 22 篇正文、ExportApp 导出产物。结论中涉及这些模块的部分（比较表"内容工具""分发"行）基于结构清单与 README，未逐行核对。
6. **本地未精读部分**：`gmtool` Go 内部实现（引用验收报告+复核的实测记录）、`data/` 内容文件、`addons/jyxr_tools`、`src/Game.Core` 281 个文件中除 Persistence/Event 外的领域代码。
7. **网络抖动**：GitHub 访问多次超时（clone 第 4 次才成功），远程元数据以 clone 成功时刻的 depth-50 本地仓库为准，未核 GitHub API。
8. **远程钩子细节未验证**：`.claude/settings.json` 其余钩子（validate-commit/validate-assets/validate-skill-change/session-*/log-agent/notify/pre-post-compact）的脚本内容未逐个核对，仅核对了 `validate-push.sh` 全文。

## 6. 纠错清单（2026-11-10 复核轮）

以下为上一轮报告中被复核纠正的错误，均已按证据修正：

1. **"GameSession 169 个服务属性"错误**（把 `grep -c Service` 行数当属性数）。实测：`GameSession.cs` 279 行、87 个公开 get-only 属性（77 个 `*Service` 类型）+3 个 Replace 方法。已改为 87/77 口径。
2. **"Godot 宿主仅消费 Application"错误**。实测：宿主直接耦合全栈——`engine-free-rpg.csproj:19-22` 引用 StoryDsl.Runtime/Game.Content/Game.Application/Game.Infrastructure 四项目；Game.Godot 81 个文件 `using Game.Core`、4 个 `using Game.Content`、1 个 `using Game.Infrastructure`。已改为"宿主直接耦合全栈"表述，并保留"规则程序集自身不依赖 Godot（守卫强制）"这一仍然成立的部分。
3. **"Game.Tests 926/926"错误**（926 是三项目合计）。实测：Game.Tests 915 + StoryDsl.Runtime.Tests 9 + StoryDsl.DetectiveConsumer.Tests 2 = 926（验收报告 §3）。已改为三项目口径。
4. **"GGF pre-push-test-gate 已接线"错误**。实测：`pre-push-test-gate.md` 只是 `docs/hooks-reference/` 下的文档模板，未接线；实际接线的是 `validate-push.sh`（`.claude/settings.json:63`），且该脚本对保护分支仅警告并 `exit 0`（阻断分支 `exit 2` 被注释）。已改为"仅警告不阻断"表述。
5. **"`.claude` 22+ 技能"错误**。实测：17 个活跃技能、11 条规则、12 个钩子脚本、22 篇子系统文档（docs/*.md 23 个含 README）。已改为 17/11/12/22 口径。
6. **"17 个模块目录"错误**。实测：`Framework/GameFramework/` 下 19 个目录（含 Base/Utility/Properties 三个非组件目录）；README 口径为 16 组件+存档。已改为 19 目录口径。
7. **"仓库无 yaml"错误**。实测：唯一 `.yaml` 是 `.claude/docs/workflow-catalog.yaml`（AI 工作流阶段目录，/gate-check 判定 ADVISORY，非 CI）；无 `.yml`、无 `.github`。已修正 tests/CI 一节。
8. **引用行号/来源修正**：`UIComponent.cs` Export 块 :30-65（原 40-56）；`DefaultResourceLoadHelper.cs` LoadAssetAsync/GetAsset :30-38（原 19-35）；`ArchiveSystem.cs` 注释 :22-23（原 :23）；`ProcedureUpdate.cs` 目录选择 :45-90（原 :47-90）；`GodotProject.csproj` DefineConstants :16（原 14-17）；`GF.cs` 组件属性块 :36-212（原 23-246）；`EventComponent.cs` Subscribe :68-72（原 73-77）。
9. **新增固定 commit 链接**：远程关键引用全部改为固定 commit `6d96b6df041d023f27fea09ebea46dd56e251408` 的 GitHub blob 链接（§3.8），链接由本地验证过的 clone commit 构造，未逐条经网络访问验证。
10. **"工具配套开箱即用"表述收紧**：本会话未运行 GGF，可运行性/性能未验证；"开箱即用"改为"源码即拿即用"。
