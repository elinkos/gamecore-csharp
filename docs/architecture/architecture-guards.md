# 架构守卫（纯净核心版）

> 历史 RPG / `Game.Godot` / `Game.Application` / `Game.Infrastructure` / `Game.Headless` 相关守卫规则已随对应层归档至远端标签 **`archive/legacy-rpg`**。
> 本文档记录当前 `main` 分支（7 个纯净核心与可选模块项目）的现行守卫规则。

守卫实现：`test/Game.Tests/Architecture/`（xUnit）。

## 规则清单

| ID | 规则 | 测试入口 |
| --- | --- | --- |
| A1 | 7 个非宿主程序集（`Game.Foundation`、`Game.Foundation.Hosting`、`Game.Modules.{Economy,Quests,Cards,TurnQueue}`、`StoryDsl.Runtime`）禁止引用 `Godot*` | `ArchitectureDependencyGuardTests.NonHostAssemblies_DoNotReferenceGodotSharp` |
| A2 | `Game.Foundation` 禁止引用任何其他 `Game.*` / `StoryDsl*` 程序集 | `GameFoundation_DoesNotReferenceOtherGameOrStoryAssemblies` |
| A3 | `StoryDsl.Runtime` 禁止引用任何 `Game.*` 程序集 | `StoryDslRuntime_DoesNotReferenceAnyGameAssembly` |
| A4 | `Game.Foundation.Hosting` 与四个 `Game.Modules.*` 仅允许引用 `Game.Foundation` | `GameFoundationHosting_ReferencesOnlyGameFoundation` / `OptionalModules_ReferenceOnlyGameFoundation` |
| A5 | 7 个程序集禁止引用 `System.Net.*` | `RuleLayers_DoNotReferenceSystemNet` |
| A6 | `Game.Tests.dll` 禁止引用 `GodotSharp` | `TestProject_DoesNotReferenceGodotSharp` |
| B1/B2 | 7 个程序集源码禁止 `using Godot`、`res://`、`user://` | `ArchitectureSourceBoundaryGuardTests.NonGodotLayers_HaveNoGodotSourceMarkers` |
| C1/C2 | 非守卫目录测试源码禁止访问用户目录或硬编码盘符绝对路径 | `ArchitectureTestIsolationGuardTests` |
| E / J | 7 个程序集禁止直接读取系统时间或全局随机（仅豁免 `Game.Foundation` 的 `Abstractions/IClock.cs` 与两个随机实现体；J 仅豁免 `Abstractions/IClock.cs`） | `CoreLayers_HaveNoDirectTimeOrRandomCallsOutsideEngineImplementations` / `TimeSourceBoundaryGuardTests` |
| H9 | `Game.Foundation.Hosting/Persistence/` 禁止直接 `File.WriteAllText/AppendAllText/WriteAllBytes`，必须经 `AtomicFileWriter` | `FoundationHostingPersistence_WritesThroughAtomicFileWriter` |
| I1/I2 | 7 个 `.csproj` 与 `Directory.Build.props` 禁引擎标记；`engine-free-core.sln` 只含 7 个纯净 `src/` 项目且不含已归档项目 | `EngineIndependenceGuardTests` |
| I3 | 7 个 `.csproj` 必须恰好声明 `<TargetFrameworks>net8.0;net10.0</TargetFrameworks>` 并开启 `<IsAotCompatible>true</IsAotCompatible>` | `PortabilityGuardTests` |
| I4 | 7 个 `.csproj` 与 `Directory.Build.props` 在双目标下严格 **零 NuGet `PackageReference`** | `PortabilityGuardTests.CoreProjects_DeclareZeroNuGetPackages` |
| I6c | 7 个程序集源码禁止 `"user://` 与 `"res://` 字面量 | `PortabilityGuardTests.CoreProjects_HaveNoEnginePathProtocolLiterals` |

负例覆盖：`ArchitectureGuardNegativeTests`、`PortabilityGuardTests`、`TimeSourceBoundaryGuardTests`。

## 运行命令

```text
dotnet build engine-free-core.sln -c Release --nologo
dotnet test engine-free-core.sln -c Release --no-build --nologo
dotnet test test/Game.Tests/Game.Tests.csproj -c Release --no-build --nologo --filter "FullyQualifiedName~Architecture"
```
