using System.Text.Json.Serialization;
using Game.Foundation.Abstractions;
using Game.Foundation.Localization;
using Game.Core.Persistence;
using Game.Foundation.Runtime;
using Game.Core.Serialization;
using Game.Foundation.Simulation;
using Game.Foundation.StatusEffects;
using Game.Infrastructure.Persistence;
using Game.Foundation.Hosting.Runtime;
using Xunit;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests;

internal sealed record WaveStateSnapshot(int WaveNumber, int RemainingGold);

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(WaveStateSnapshot))]
internal sealed partial class ModularTestsJsonContext : JsonSerializerContext
{
}

public sealed class ModularRuntimeTests
{
    private sealed class FixedTestClock(DateTimeOffset initialUtc) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = initialUtc;
    }

    private sealed class WaveDirectorCapability(
        List<string> lifecycleLog,
        int schemaVersion = 1,
        IReadOnlyList<string>? dependsOn = null) : IGameCapability
    {
        private IDisposable? _subscription;

        public string Id => "game.wave_director";
        public int SchemaVersion { get; } = schemaVersion;
        public IReadOnlyList<string> DependsOn { get; } = dependsOn ?? [FixedStepScheduler.DefaultExtensionModuleId];

        public int WaveNumber { get; set; } = 1;
        public int RemainingGold { get; set; } = 150;
        public int TickEventsObserved { get; private set; }

        public void Setup(ModularRuntimeContext context)
        {
            lifecycleLog.Add($"setup:{Id}");
            // 验证前驱依赖 FixedStepScheduler 已被正确初始化并注册
            var scheduler = context.GetService<FixedStepScheduler>();
            Assert.NotNull(scheduler);
            context.RegisterService(this);

            _subscription = context.Events.Subscribe<int>("wave.advance", bonusGold =>
            {
                WaveNumber++;
                RemainingGold += bonusGold;
                TickEventsObserved++;
            });
        }

        public bool TrySave(out ModularSectionPayload? payload)
        {
            payload = ModularSectionPayload.FromValue(
                SchemaVersion,
                new WaveStateSnapshot(WaveNumber, RemainingGold),
                ModularTestsJsonContext.Default.WaveStateSnapshot);
            return true;
        }

        public void Restore(ModularSectionPayload payload)
        {
            var snap = payload.Deserialize(ModularTestsJsonContext.Default.WaveStateSnapshot);
            WaveNumber = snap.WaveNumber;
            RemainingGold = snap.RemainingGold;
        }

        public void Teardown(ModularRuntimeContext context)
        {
            _subscription?.Dispose();
            lifecycleLog.Add($"teardown:{Id}");
        }
    }

    private sealed class OrderedProbeCapability(
        string id,
        List<string> log,
        IReadOnlyList<string>? dependsOn = null,
        bool throwOnSetup = false) : IGameCapability
    {
        public string Id { get; } = id;
        public IReadOnlyList<string> DependsOn { get; } = dependsOn ?? [];

        public void Setup(ModularRuntimeContext context)
        {
            if (throwOnSetup)
            {
                throw new InvalidOperationException($"Intentional setup failure in '{Id}'.");
            }

            log.Add($"setup:{Id}");
        }

        public void Teardown(ModularRuntimeContext context)
        {
            log.Add($"teardown:{Id}");
        }
    }

    [Fact]
    public void ModularRuntime_ComposesMultipleGenres_SavesToNativeAotJson_AndRestoresWithoutGameSession()
    {
        var clock = new FixedTestClock(new DateTimeOffset(2026, 12, 15, 8, 30, 0, TimeSpan.Zero));
        var lifecycle = new List<string>();
        var localeTables = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["en"] = new Dictionary<string, string> { ["wave_banner"] = "Wave {n}" },
            ["zh"] = new Dictionary<string, string> { ["wave_banner"] = "第 {n} 波" },
        };
        var effectDefs = new[]
        {
            new StatusEffectDefinition(
                "overclock",
                ["buff", "combat"],
                StatusEffectStackPolicy.Stack,
                MaxStacks: 3,
                Modifiers: [new StatModifierSpec("fire_rate", StatModifierOperation.PercentAdd, 0.25)]),
        };

        ModularGameRuntime BuildRuntime() =>
            new ModularRuntimeBuilder("star-bastion")
                .WithClock(clock)
                .AddCapability(new WaveDirectorCapability(lifecycle))
                .AddCapability(new FixedStepSimulationCapability(new FixedStepOptions(StepDurationSeconds: 0.1, MaxSubStepsPerFrame: 4)))
                .AddCapability(new StatusEffectsCapability(effectDefs))
                .AddCapability(new LocalizationCapability("en", localeTables))
                .AddCapability(new UtilityAiCapability())
                .Build();

        using var runtime = BuildRuntime();

        // 验证即使 WaveDirector 先添加，仍因 DependsOn 在 FixedStepSimulationCapability 之后安装
        Assert.Equal("setup:game.wave_director", lifecycle.Single());

        var sim = runtime.GetService<FixedStepScheduler>();
        sim.ScheduleAfter("spawn_boss", delayTicks: 2);
        var step = sim.Advance(0.25);
        Assert.Equal(2, step.ExecutedTicks);
        Assert.Equal(["spawn_boss"], step.FiredTaskIds);

        var effects = runtime.GetService<StatusEffectContainer>();
        Assert.Equal(1, effects.Apply("overclock", durationTicks: 5));
        Assert.Equal(2, effects.Apply("overclock", durationTicks: 5));
        Assert.Equal(1.5, effects.EvaluateStat(1.0, "fire_rate"), precision: 6);

        var loc = runtime.GetService<LocalizationCatalog>();
        loc.SetLocale("zh");
        Assert.Equal("第 3 波", loc.Format("wave_banner", new Dictionary<string, string> { ["n"] = "3" }));

        var ai = runtime.GetService<UtilityAiCapability>();
        var bestAction = ai.DecideBest([
            new Game.Foundation.Ai.UtilityActionCandidate("repair", 0.4, [new Game.Foundation.Ai.UtilityConsideration("hull", () => 0.8)]),
            new Game.Foundation.Ai.UtilityActionCandidate("overdrive", 0.9, [new Game.Foundation.Ai.UtilityConsideration("energy", () => 0.95)]),
        ]);
        Assert.Equal("overdrive", bestAction?.ActionId);

        var director = runtime.GetService<WaveDirectorCapability>();
        var published = runtime.Context.Events.Publish("wave.advance", 75);
        Assert.Equal(1, published);
        Assert.Equal(2, director.WaveNumber);
        Assert.Equal(225, director.RemainingGold);

        var json = runtime.SaveToJson(indented: false);
        // 验证存档 JSON 纯净，没有任何 RPG/武侠固有字段或 GameSession 状态泄漏
        Assert.DoesNotContain("Alchemy", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Cultivation", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Romance", json, StringComparison.OrdinalIgnoreCase);
        // UtilityAiCapability 无状态，不产生空 section
        Assert.DoesNotContain("core.ai.utility", json, StringComparison.Ordinal);

        using var restored = BuildRuntime();
        restored.RestoreFromJson(json);

        var restoredSim = restored.GetService<FixedStepScheduler>();
        Assert.Equal(2, restoredSim.CurrentTick);
        Assert.Equal(0.05, restoredSim.AccumulatorSeconds, precision: 6);

        var restoredEffects = restored.GetService<StatusEffectContainer>();
        Assert.Equal(1.5, restoredEffects.EvaluateStat(1.0, "fire_rate"), precision: 6);

        var restoredLoc = restored.GetService<LocalizationCatalog>();
        Assert.Equal("zh", restoredLoc.ActiveLocale);

        var restoredDirector = restored.GetService<WaveDirectorCapability>();
        Assert.Equal(2, restoredDirector.WaveNumber);
        Assert.Equal(225, restoredDirector.RemainingGold);

        // 验证仅组合 STJ Source-Generation 解析器（零反射回退）即可完成信封+自定义节点整包反序列化
        var strictAotOptions = GameJson.CreateAotOptions(FoundationJsonContext.PortableDefault, ModularTestsJsonContext.Default);
        var envelopeViaStrictAot = System.Text.Json.JsonSerializer.Deserialize<ModularSaveEnvelope>(json, strictAotOptions);
        Assert.NotNull(envelopeViaStrictAot);
        var strictWave = envelopeViaStrictAot!.Sections["game.wave_director"].Deserialize(ModularTestsJsonContext.Default.WaveStateSnapshot);
        Assert.Equal(2, strictWave.WaveNumber);
        Assert.Equal(225, strictWave.RemainingGold);
    }

    [Fact]
    public void ModularRuntimeBuilder_EnforcesTopologicalOrder_DetectsCycles_AndRollsBackOnSetupFailure()
    {
        var log = new List<string>();
        using (var rt = new ModularRuntimeBuilder("order-check")
                   .AddCapability(new OrderedProbeCapability("ui", log, ["combat", "loc"]))
                   .AddCapability(new OrderedProbeCapability("combat", log, ["loc"]))
                   .AddCapability(new OrderedProbeCapability("loc", log))
                   .Build())
        {
            Assert.Equal(["setup:loc", "setup:combat", "setup:ui"], log);
        }

        Assert.Equal(
            ["setup:loc", "setup:combat", "setup:ui", "teardown:ui", "teardown:combat", "teardown:loc"],
            log);

        var cycleEx = Assert.Throws<InvalidOperationException>(() =>
            new ModularRuntimeBuilder("cycle-check")
                .AddCapability(new OrderedProbeCapability("a", [], ["b"]))
                .AddCapability(new OrderedProbeCapability("b", [], ["a"]))
                .Build());
        Assert.Contains("Cyclic", cycleEx.Message, StringComparison.OrdinalIgnoreCase);

        var rollbackLog = new List<string>();
        Assert.Throws<InvalidOperationException>(() =>
            new ModularRuntimeBuilder("rollback-check")
                .AddCapability(new OrderedProbeCapability("first", rollbackLog))
                .AddCapability(new OrderedProbeCapability("second", rollbackLog, ["first"]))
                .AddCapability(new OrderedProbeCapability("boom", rollbackLog, ["second"], throwOnSetup: true))
                .Build());
        Assert.Equal(["setup:first", "setup:second", "teardown:second", "teardown:first"], rollbackLog);
    }

    [Fact]
    public void ModularRuntimeHost_PersistsSlotsAndRunsTwoStageMigrations()
    {
        var clock = new FixedTestClock(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        var storage = new InMemoryPersistenceStorage();
        var migrations = new ModularSaveMigrationChain()
            .RegisterEnvelopeMigration(0, env => env with { Format = ModularSaveEnvelope.CurrentFormat, Version = 1 })
            .RegisterSectionMigration("game.wave_director", 1, payload =>
            {
                var oldSnap = payload.Deserialize(ModularTestsJsonContext.Default.WaveStateSnapshot);
                var upgradedSnap = oldSnap with { RemainingGold = oldSnap.RemainingGold + 50 };
                return ModularSectionPayload.FromValue(2, upgradedSnap, ModularTestsJsonContext.Default.WaveStateSnapshot);
            });

        ModularRuntimeHost CreateHost(int waveSchemaVersion) =>
            new(
                storage,
                () => new ModularRuntimeBuilder("tower-v2")
                    .WithClock(clock)
                    .AddCapability(new FixedStepSimulationCapability())
                    .AddCapability(new WaveDirectorCapability([], waveSchemaVersion))
                    .Build(),
                migrations: migrations);

        // 先用 v1 WaveDirector 存档
        var v1Host = CreateHost(waveSchemaVersion: 1);
        var initial = v1Host.StartNew();
        initial.GetService<WaveDirectorCapability>().WaveNumber = 4;
        initial.GetService<WaveDirectorCapability>().RemainingGold = 300;
        v1Host.SaveSlot(1);
        Assert.True(v1Host.HasSlot(1));

        // 模拟写入旧信封 version = 0（通过读出改写包层版本验证信封+节两级联合迁移）
        Assert.Equal(PersistenceReadStatus.Success, storage.TryReadAllText("saves/slot-1.json", out var rawJson, out _));
        Assert.NotNull(rawJson);
        var downgradedEnvelope = System.Text.Json.JsonSerializer.Deserialize(
            rawJson!,
            FoundationJsonContext.PortableDefault.ModularSaveEnvelope)! with
        {
            Format = "legacy.v0",
            Version = 0,
        };
        storage.WriteAllText(
            "saves/slot-1.json",
            System.Text.Json.JsonSerializer.Serialize(
                downgradedEnvelope,
                FoundationJsonContext.PortableDefault.ModularSaveEnvelope));

        // 升级到 waveSchemaVersion = 2 宿主读档
        var v2Host = CreateHost(waveSchemaVersion: 2);
        var loaded = v2Host.LoadSlot(1);
        var loadedWave = loaded.GetService<WaveDirectorCapability>();
        Assert.Equal(4, loadedWave.WaveNumber);
        Assert.Equal(350, loadedWave.RemainingGold);

        // 验证 GameId 不匹配拒绝
        var wrongGameHost = new ModularRuntimeHost(
            storage,
            () => new ModularRuntimeBuilder("other-game")
                .AddCapability(new FixedStepSimulationCapability())
                .Build());
        Assert.False(wrongGameHost.TryLoadSlot(1, out _, out var failureReason, out _));
        Assert.Equal(ModularLoadFailureReason.GameIdMismatch, failureReason);

        Assert.True(v2Host.DeleteSlot(1));
        Assert.False(v2Host.HasSlot(1));
    }
}
