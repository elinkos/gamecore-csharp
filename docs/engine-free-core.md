# 引擎无关核心（`gamecore-csharp`）

`main` 分支现已彻底移除历史武侠 RPG 层（`Game.Core`、`Game.Application`、`Game.Content`、`Game.Infrastructure`、`Game.Headless`），全部旧实现已永久归档在远端标签 **`archive/legacy-rpg`**。

当前 `main` 仅保留 **7 个纯净、零引擎、零题材、零 NuGet 依赖** 的项目（全部双目标 `net8.0;net10.0` + `IsAotCompatible=true`）：

| 层 | 项目 | 项目引用 | NuGet |
| --- | --- | --- | --- |
| 基础底座 | `src/Game.Foundation` | 无 | 0 |
| 纯宿主底座 | `src/Game.Foundation.Hosting` | `Game.Foundation` | 0 |
| 可选经济模块 | `src/Game.Modules.Economy` | `Game.Foundation` | 0 |
| 可选任务模块 | `src/Game.Modules.Quests` | `Game.Foundation` | 0 |
| 可选牌堆模块 | `src/Game.Modules.Cards` | `Game.Foundation` | 0 |
| 可选回合队列模块 | `src/Game.Modules.TurnQueue` | `Game.Foundation` | 0 |
| 独立剧情 DSL 运行时 | `src/StoryDsl.Runtime` | 无 | 0 |

测试项目（`net10.0`）：
- `test/Game.Tests`（`Game.Foundation`、`Game.Foundation.Hosting`、4 个 `Game.Modules.*`、`StoryDsl.Runtime` 与架构守卫）
- `test/StoryDsl.Runtime.Tests`
- `test/StoryDsl.DetectiveConsumer.Tests`

## 构建与测试

```text
dotnet build engine-free-core.sln -c Release --nologo
dotnet test engine-free-core.sln -c Release --no-build --nologo
```

## 关键约束（由 `test/Game.Tests/Architecture/` 固化）

- **零引擎依赖**：7 个 `src/` 项目与 `Directory.Build.props` 禁止声明 Godot / Unity / MonoGame / Stride / FNA 等任何引擎 SDK 或引用；源码禁止出现 `using Godot`、`res://`、`user://`。
- **双目标 & NativeAOT & 零 NuGet**：全部 7 个项目必须恰好声明 `<TargetFrameworks>net8.0;net10.0</TargetFrameworks>`、`<IsAotCompatible>true</IsAotCompatible>`，且在两个目标上均 **零 `PackageReference`**。
- **单向纯净依赖**：`Game.Foundation` 与 `StoryDsl.Runtime` 零内部引用；`Game.Foundation.Hosting` 与四个 `Game.Modules.*` 仅允许引用 `Game.Foundation`；所有 `src/` 项目禁止引用 `System.Net.*`。
- **确定性端口**：除 `Game.Foundation` 内 `Abstractions/IClock.cs`、`Engine/SystemRandomService.cs`、`Engine/DeterministicRandomService.cs` 外，禁止直接读取系统时间或全局随机。
- **原子落盘**：`Game.Foundation.Hosting/Persistence/` 内禁止直接 `File.WriteAllText/AppendAllText/WriteAllBytes`，全部写入经 `AtomicFileWriter` 与按路径读写锁完成。

## 相关文档

- [modular-multi-genre-guide.md](modular-multi-genre-guide.md) — `ModularGameRuntime` 装配指南。
- [architecture/architecture-guards.md](architecture/architecture-guards.md) — 现行架构守卫规则表。
- [ai-sync-and-onboarding.md](ai-sync-and-onboarding.md) — 跨机器 AI 同步与接入说明。
- 如需查看历史 RPG / 武侠实现或 `GameSession`，请检出远端标签 `archive/legacy-rpg`。
