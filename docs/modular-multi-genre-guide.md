# C# 模块化多品类运行时指南（ModularGameRuntime）

`engine-free-core` `main` 分支是一个纯净的、零题材、零 NuGet、双目标（`net8.0;net10.0`）且 `IsAotCompatible=true` 的跨引擎游戏核心。历史 `Game.Application.GameSession` 与武侠 RPG 层已完整归档在远端标签 `archive/legacy-rpg`。

## 模块结构

| 程序集 | 角色 | 依赖 |
| :--- | :--- | :--- |
| `Game.Foundation` | 底座运行时、定步长仿真、类 UE GAS（层级 Tag / 充能 / 周期 DoT/HoT）、状态效果、本地化、Utility AI、可选联网同步 `NetworkSyncCapability` | 仅 BCL（零 NuGet） |
| `Game.Foundation.Hosting` | `IPersistenceStorage`、`InMemoryPersistenceStorage`、`FileSystemPersistenceStorage`、`FileSystemUserDirectory`、`AtomicFileWriter`、`PathReadWriteLock`、`ModularRuntimeHost` | `Game.Foundation` |
| `Game.Modules.Economy` | 多币种钱包、堆叠背包、原子交易、确定性权重掉落 | `Game.Foundation` |
| `Game.Modules.Quests` | 任务前置依赖环检测、事件计数目标推进、领奖解锁 | `Game.Foundation` |
| `Game.Modules.Cards` | 确定性牌堆/手牌/弃牌/消耗控制 | `Game.Foundation` |
| `Game.Modules.TurnQueue` | 先攻排序、阶段、行动点（AP）与存活状态回合队列 | `Game.Foundation` |
| `StoryDsl.Runtime` | 独立剧情 DSL 运行时 | 仅 BCL（零 NuGet） |

---

## 快速装配示例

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
using Game.Modules.Cards;
using Game.Modules.Economy;
using Game.Modules.Quests;
using Game.Modules.TurnQueue;

ModularGameRuntime CreateGameRuntime(IClock clock) =>
    new ModularRuntimeBuilder("star-bastion")
        .WithClock(clock)
        .AddCapability(new FixedStepSimulationCapability(new FixedStepOptions(StepDurationSeconds: 1.0 / 60.0)))
        .AddCapability(new StatusEffectsCapability([
            new StatusEffectDefinition("burn", ["state.debuff.burn", "fire"], StatusEffectStackPolicy.Stack, MaxStacks: 5, PeriodTicks: 2, PeriodicAttributeId: "hp", PeriodicDelta: -5)
        ]))
        .AddCapability(new LocalizationCapability("zh-CN", tables))
        .AddCapability(new UtilityAiCapability())
        .AddCapability(new GameplayAbilityCapability(abilities, attributes))
        .AddCapability(new EconomyCapability(initialCurrencies: new Dictionary<string, long> { ["gold"] = 50 }))
        .AddCapability(new QuestsCapability(questDefs))
        .AddCapability(new CardsCapability(initialDeck: ["strike", "defend"], maxHandSize: 5))
        .AddCapability(new TurnQueueCapability(phases: ["draw", "main", "end"], defaultMaxAp: 3))
        .AddCapability(new NetworkSyncCapability(myEngineTransport)) // 仅联机/MMOARPG按需挂载
        .Build();

var host = new ModularRuntimeHost(
    storage: new InMemoryPersistenceStorage(),
    createRuntime: () => CreateGameRuntime(SystemClock.Instance),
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
   - `Events`（`ModularSessionEventBus`）为强类型、单局实例级事件总线。
   - `RegisterService<T>` / `GetService<T>` 用于能力间松耦合协作。
3. **纯净模块化存档信封（`ModularSaveEnvelope` + `ModularSectionPayload`）**
   - 存档 JSON 结构仅包含 `{ format, version, gameId, savedAtUtc, sections }`。
   - 通过 STJ Source-Generation `JsonTypeInfo<T>` 序列化各能力节，保持 **100% NativeAOT（零反射）** 兼容。
4. **两级确定性迁移链（`ModularSaveMigrationChain`）**
   - 支持先升级信封版本（`RegisterEnvelopeMigration`），再按能力 ID 升级各自 section schema（`RegisterSectionMigration`），并保留统一的 `GameId` 校验与诊断错误码。
