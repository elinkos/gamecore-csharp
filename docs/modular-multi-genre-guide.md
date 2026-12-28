# C# 模块化多品类运行时指南（ModularGameRuntime）

`engine-free-core` 提供两条清晰的接入轨道，既保留既有 RPG/武侠项目的零破坏兼容性，也让新立项的多品类游戏彻底摆脱传统 `Game.Application.GameSession` 的静态系统集合耦合：

## 两条接入轨道

| 轨道 | 核心入口 | 适用项目 | 依赖范围 |
| :--- | :--- | :--- | :--- |
| **轨道 1：模块化多品类运行时（新项目首选）** | `Game.Foundation` + `Game.Foundation.Hosting`（含 `IPersistenceStorage` / `FileSystemPersistenceStorage` / `InMemoryPersistenceStorage` / `ModularRuntimeHost`） | 塔防、战棋、卡牌肉鸽、模拟经营、RTS/动作、MMOARPG 客户端同步或自定义混搭品类 | 纯 BCL + NativeAOT STJ 源生成，**双目标零 NuGet、零引用 `Game.Core`、`StoryDsl.Runtime`、`Game.Application.GameSession`**；命名空间与程序集严格一致（`Game.Foundation.*` / `Game.Foundation.Hosting.*`；架构守卫 `GameFoundationHosting_ReferencesOnlyGameFoundation` 强制校验） |
| **轨道 2：经典完整 RPG 整包** | `Game.Application.GameSession` + `LocalSaveStore` | 沿用既存剧情/门派/好感/炼丹/养成等完整机制的兼容项目 | `Game.Core` + `Game.Application` + `Game.Infrastructure` + `Game.Content` |

---

## 轨道 1 快速装配示例（零 `GameSession` / 零武侠字段）

```csharp
using Game.Foundation.Abilities;
using Game.Foundation.Abstractions;
using Game.Foundation.Hosting.Persistence;
using Game.Foundation.Hosting.Runtime;
using Game.Foundation.Localization;
using Game.Foundation.Networking;
using Game.Foundation.Runtime;
using Game.Foundation.Simulation;
using Game.Foundation.StatusEffects;

ModularGameRuntime CreateTowerDefenseRuntime(IClock clock) =>
    new ModularRuntimeBuilder("star-bastion")
        .WithClock(clock)
        .AddCapability(new FixedStepSimulationCapability(new FixedStepOptions(StepDurationSeconds: 1.0 / 60.0)))
        .AddCapability(new StatusEffectsCapability([
            new StatusEffectDefinition("burn", ["state.debuff.burn", "fire"], StatusEffectStackPolicy.Stack, MaxStacks: 5, PeriodTicks: 2, PeriodicAttributeId: "hp", PeriodicDelta: -5)
        ]))
        .AddCapability(new LocalizationCapability("zh-CN", tables))
        .AddCapability(new UtilityAiCapability())
        .AddCapability(new GameplayAbilityCapability(abilities, attributes)) // 通用类 UE GAS：O(1) 层级父子 Tag、周期 DoT/HoT 联动、充能与属性集
        .AddCapability(new NetworkSyncCapability(myEngineTransport)) // 仅联机/MMOARPG按需挂载
        .AddCapability(new MyWaveDirectorCapability()) // 自定义游戏能力，可声明 DependsOn
        .Build();

// 可选：接入 IPersistenceStorage（本地磁盘 / 内存 / 宿主自定义云存或 WASM 存储）
var host = new ModularRuntimeHost(
    storage: new InMemoryPersistenceStorage(),
    createRuntime: () => CreateTowerDefenseRuntime(SystemClock.Instance),
    migrations: myMigrationChain);

var runtime = host.StartNew();
var sim = runtime.GetService<FixedStepScheduler>();
sim.Advance(0.05);
host.SaveSlot(1);
```

---

## 核心机制说明（与 Lua `kernel/multi/runtime.lua` 对等）

1. **按需组合与拓扑顺序（`ModularRuntimeBuilder`）**
   - 每个能力实现 `IGameCapability`，仅声明自身 `Id`、`SchemaVersion` 与 `DependsOn`。
   - `Build()` 自动执行拓扑排序并检测缺失依赖或循环依赖；若任一能力 `Setup()` 异常，已初始化能力会按**逆序**自动 `Teardown()` 回滚。
2. **运行时事件总线与服务定位（`ModularRuntimeContext`）**
   - `Events`（`ModularSessionEventBus`）为强类型、单局实例级事件总线，不引入全局静态事件污染。
   - `RegisterService<T>` / `GetService<T>` 用于能力间松耦合协作。
3. **纯净模块化存档信封（`ModularSaveEnvelope` + `ModularSectionPayload`）**
   - 存档 JSON 结构仅包含 `{ format, version, gameId, savedAtUtc, sections }`。
   - 未注册任何不需要的能力时，存档体中不会出现半点多余 RPG/题材字段；每个自定义能力通过 STJ Source-Generation `JsonTypeInfo<T>` 序列化自己的 `sections[capabilityId]`，保持 **100% NativeAOT（零反射）** 兼容。
4. **两级确定性迁移链（`ModularSaveMigrationChain`）**
   - 支持先升级信封版本（`RegisterEnvelopeMigration`），再按能力 ID 升级各自 section schema（`RegisterSectionMigration`），并保留统一的 `GameId` 校验与诊断错误码。
