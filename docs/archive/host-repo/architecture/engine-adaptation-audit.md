# 引擎适配审计：核心在「任何支持 C# 的游戏引擎」上的可用性

> 状态：审计报告（不是通过证明）
> 日期：2026-12-04
> 范围：`engine-free-core.sln` 六个项目（StoryDsl.Runtime / Game.Core / Game.Application / Game.Content / Game.Infrastructure / Game.Headless）。Godot 宿主单独标注，不算核心。
> 证据目录：`D:/proj/iml/.backup/20261204-engine-audit/`

## 1. 结论先行

| 目标 | 结论 | 依据 |
|---|---|---|
| 在 Godot（唯一实测宿主）上可用 | **通过** | 宿主构建 0 错误、实机冒烟 32/32、1340 测试全绿 |
| 在 .NET 8 / .NET 10 JIT 运行时上可用 | **通过** | 双运行时各跑 1340 测试全过 |
| 源码不写死任何具体引擎 | **通过（静态+守卫）** | 禁入名单守卫、零第三方包、引擎引用扫描，均有反向测试 |
| 在 AOT / 裁剪类引擎上可用 | **不通过（实测崩溃），已决定暂不修** | 完整 IL 裁剪后 Headless 启动即抛异常，见 §4；处置决定与触发条件见 §4.5 |
| 在非 Windows 平台可用 | **未验证** | 路径/文件锁的语义差异未实测 |
| 在无传统文件系统的平台可用 | **需宿主适配** | 已抽 `IUserDirectory`，但默认实现依赖文件系统 |

**一句话**：JIT 路线的引擎适配是扎实的；AOT/裁剪路线有明确的硬缺口，且不是「可能有」，是实测崩。后者已于 2026-12-05 决定暂不修（当前唯一宿主 Godot 的 C# 只稳在桌面 JIT），触发条件见 §4.5。

## 2. 核心用到的 BCL 能力清单（静态扫描）

按风险分组。行号是扫描时的位置，实际以源码为准。

### 2.1 平台差异敏感

| 能力 | 位置 | 风险 |
|---|---|---|
| `File.Replace` / `File.Move` 原子换名 | `AtomicFileWriter.cs` | Windows 换名瞬间文件名短暂不存在；非 Windows 语义未验。同进程已用按路径读写锁消除，跨进程未覆盖 |
| `Path.DirectorySeparatorChar` / `IsPathRooted` / `GetFullPath` | `FileSystemUserDirectory.cs`、`PathReadWriteLock.cs` | 已按平台分派路径分隔符、Windows 下用 `OrdinalIgnoreCase` 比较路径，设计正确；非 Windows 未实测 |
| `Environment.NewLine` | `StoryDiagnostics.cs`、`ConsoleDiagnosticLogger.cs` | 低风险，仅影响诊断文本 |
| `Environment.CurrentManagedThreadId` | `SessionEvents.cs:124,167,207` | 用于单线程归属检查；多线程引擎需确认事件投递线程 |

### 2.2 AOT / 裁剪敏感（详见 §4）

| 能力 | 位置 | 性质 |
|---|---|---|
| `JsonSerializer.Serialize/Deserialize<T>` 反射模式 | 核心/应用/基础设施共 30+ 处，统一走 `GameJson.Default` | **实测裁剪后崩溃** |
| `MethodInfo.Invoke` + `GetMethods` 反射发现剧情命令 | `StoryCommandBinder.cs:25,63`、`GamePredicateBinder.cs:25,64` | 裁剪警告 IL2075；宿主注册的方法可能被裁掉 |
| `GetProperty("Id")` 反射取定义 ID | `JsonContentLoader.Build.cs:312,331`、`CultivationJsonLoader.cs:48` | 裁剪警告 IL2090；可用接口替代 |
| `GetMember` + `GetCustomAttribute` 取枚举名 | `StatCatalog.cs:89-92` | 裁剪警告；`JsonStringEnumMemberName` 元数据可能被裁 |
| `HttpClient` / `HMACSHA256` | `HttpOnlineService.cs`、`GmtoolTaskClient.cs` | AOT 下可用，但依赖平台网络栈；主机类平台可能无网络 |

### 2.3 线程/同步（引擎适配相关）

| 能力 | 位置 | 说明 |
|---|---|---|
| `ReaderWriterLockSlim` + `ConcurrentDictionary` | `PathReadWriteLock.cs` | 进程级按路径锁，`NoRecursion`；不依赖引擎主线程 |
| `Thread.Sleep(15ms)` | `LocalSaveStore.cs:327` | 共享冲突有上限重试；若宿主把存档挪到主线程需注意这 15ms |
| `AsyncLocal<long>` | `AtomicFileWriter.cs:112` | 仅诊断用，AOT 安全 |
| `Interlocked.Exchange` | `SessionEvents.cs:367`、`PathReadWriteLock.cs:92` | 标准 BCL，安全 |

### 2.4 已做对的部分

- 字符串比较几乎全部显式 `StringComparison.Ordinal`（含 `OrdinalIgnoreCase` 的路径场景），没有依赖当前文化。
- 数字格式化走 `InvariantCulture`（`StoryModel.cs:120`、`HttpOnlineService.cs:591`）。
- 时间统一走 `IClock` / `DateTimeOffset`，重置日唯一入口 `DailyResetCalendar`，有守卫 J 约束。
- 无 `DllImport`、`unsafe`、`stackalloc`、P/Invoke；无第三方包（守卫 I4）。

## 3. 新引擎需要实现的适配器

接一个新引擎，宿主侧至少要提供：

| 契约 | 位置 | 责任 | 复杂度 |
|---|---|---|---|
| `IUserDirectory` | `Game.Infrastructure/Persistence/IUserDirectory.cs` | 把引擎的用户数据目录映射成逻辑路径解析；拒绝逃逸 | 3–5 行（已有 Godot 实现可参考） |
| `IClock` | `Game.Core/Abstractions/IClock.cs` | 返回 UTC 时间；宿主应保证与存档时间戳同一来源 | 1 行 |
| `IContentSource` | `Game.Content/Loading/` | 提供内容包 JSON 文本，核心零 IO | 由打包方式决定 |
| `IDiagnosticLogger` | `Game.Core/Abstractions/` | 日志输出，Godot 侧用 `DeferredGameLogger` 延迟绑定 | 简单 |
| `HttpClient` 注入 | `HttpOnlineService` 构造重载 | 在线功能可选；无网络平台可不接 | 按需 |
| `SaveGameValidation` 契约 | `Game.Core/Persistence/SaveGameValidation.cs` | 无需实现，但宿主不得绕过它直接塞存档 | 约束 |

存储对象必须经宿主工厂构造（守卫 H12），不得在引擎节点里直接 `new Local*Store`。

## 4. AOT / 裁剪实测：崩溃证据

### 4.1 操作

```
dotnet publish src/Game.Headless/Game.Headless.csproj -c Release -f net10.0 \
  -p:PublishTrimmed=true -p:TrimMode=full \
  -o <证据目录>/trim-probe
```

首次发布成功（退出码 0），打印数十条 IL2026 / IL2075 / IL2090 / IL2090 警告；随后直接运行产物：

```
dotnet Game.Headless.dll --data <data> --game xianwu --json
```

### 4.2 结果

退出码 1，栈顶：

```
System.InvalidOperationException: Reflection-based serialization has been disabled
  for this application. Either use the source generator APIs or explicitly
  configure the 'JsonSerializerOptions.TypeInfoResolver' property.
   at System.Text.Json.JsonSerializerOptions.ConfigureForJsonSerializer()
   at System.Text.Json.JsonSerializer.Deserialize[TValue](String, JsonSerializerOptions)
   at Game.Content.Loading.ContentPackageReader.ParseList[T](...) :line 130
   at Game.Content.Loading.JsonContentLoader.LoadPackageFromDirectory(...) :line 11
   at Game.Headless.Program.RunSmokeAsync(...) :line 74
```

即：核心在加载内容包的第一步就崩，还没走到存档和规则层。

### 4.3 归因

`GameJson.Default`（`src/Game.Core/Serialization/GameJson.cs`）用的是反射式 `JsonSerializerOptions` + `JsonStringEnumConverter()`，没有 `TypeInfoResolver`/源生成上下文。裁剪器无法静态发现要保留的 DTO 成员，运行时 STJ 直接拒绝反射模式。

### 4.4 修复方案与规模（未实施）

要把核心改成 AOT 安全，需要：

1. 在 `Game.Core` 建 `JsonSerializerContext`，用 `[JsonSerializable]` 注册所有 DTO 根类型（SaveGame 及其深层、各 Store 的 Record、ContentPackage 各定义、在线 DTO）。
2. `GameJson.Default.TypeInfoResolver` 指向该 context。
3. 把公开发线上的泛型 `JsonSerializer.Deserialize<T>`（`ContentPackageReader.ParseList<T>`、`HttpOnlineService`、`GmtoolTaskClient` 等）改成接收 `JsonTypeInfo<T>` 或改为具体类型重载——**这一步会改公开签名**。
4. 反射发现剧情命令改为显式注册或加 `[DynamicallyAccessedMembers]` 标注；`GetProperty("Id")` 改为接口约束。
5. 增加裁剪冒烟进 CI，防止回归。

这是跨五个项目、改公开接口的系统性改造，不是小补丁。

### 4.5 处置决定（2026-12-05）：暂不修

**决定：维持现状，不实施源生成改造。** 理由：

- 当前唯一宿主是 Godot 4，其 C# 正式支持仅限桌面平台（Windows/macOS/Linux），走 JIT；Android/iOS 上的 C# 仍属实验性，Web 不支持 C# 导出。本项目实际运行路径不经过 AOT。
- 用户已明确不考虑 Unity；而 AOT 的主要强制场景（iOS、PS5/Switch/Xbox、Unity 移动发布）都在 Unity 侧。
- 现在做属于提前还债：收益为零，代价是改公开接口、跨五个项目的真实回归风险。

**触发条件（满足任一即应重新评估并实施 §4.4）：**

1. 目标平台出现 iOS、主机、Web，或任何要求 AOT / 禁止 JIT 的引擎；
2. 接入第二个真实引擎且该引擎走 AOT / 裁剪；
3. 核心要发布为 NuGet 包供 AOT 项目引用。

在此之前，§1 中「适配任何 C# 引擎」的声明按 **JIT 路线通过、AOT 路线不通过** 理解。这是已知且接受的风险，不是遗漏。

## 5. 其他已识别但未修的项

| 项 | 性质 | 为何未修 |
|---|---|---|
| `FileSystemUserDirectory` 未做「解析后仍在根目录内」的二次校验，符号链接可绕过 `..` 检查 | 安全加固 | 攻击者要能创建符号链接，已具备该目录写权限，边际收益低；且与引擎适配无直接关系 |
| 本地存档无完整性校验（正数篡改照收） | 设计取舍 | 离线核心既定缺口，需产品决定是否引入签名 |
| 跨进程双实例并发 | 未覆盖 | 仅靠异常映射兜底，需真实双实例测试环境 |
| 非 Windows 平台 | 未验证 | 本机仅 Windows |
| Godot 宿主 UI 单测 | 未覆盖 | 当前仅冒烟与就绪检查 |

## 6. 判定口径

- 本文的「通过」只指列出的具体验证项和实测命令，不等于核心整体完善。
- 静态扫描给出的是**风险点清单**，不是缺陷判定；只有 §4 的裁剪崩溃是实测缺陷。
- 审计不修改生产代码；本次未构建、未跑测试，系统行为与审计前一致。
