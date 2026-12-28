using System.Text.Json;
using Game.Application;
using Game.Foundation.Abstractions;
using Game.Foundation.Ai;
using Game.Foundation.Localization;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Foundation.Simulation;
using Game.Foundation.StatusEffects;
using Game.Infrastructure.Persistence;
using Game.Tests.Persistence;

using Game.Foundation.Model;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests;

public sealed class GenericCoreModulesTests
{
    [Fact]
    public void FixedStepScheduler_ExecutesDeterministically_ClampsSubSteps_AndRoundTripsViaExtensions()
    {
        var scheduler = new FixedStepScheduler(new FixedStepOptions(StepDurationSeconds: 0.1, MaxSubStepsPerFrame: 3));
        scheduler.ScheduleAfter("low_prio", delayTicks: 2, priority: 1);
        scheduler.ScheduleAfter("high_prio", delayTicks: 2, priority: 10);
        scheduler.ScheduleEvery("heartbeat", delayTicks: 1, intervalTicks: 2, priority: 5);

        var fired = new List<(string Id, long Tick)>();
        var step1 = scheduler.Advance(0.25, onTaskFired: (id, tick) => fired.Add((id, tick)));

        Assert.Equal(2, step1.ExecutedTicks);
        Assert.False(step1.Clamped);
        Assert.Equal(2L, scheduler.CurrentTick);
        Assert.Equal(
            new[] { ("heartbeat", 1L), ("high_prio", 2L), ("low_prio", 2L) },
            fired.ToArray());

        // Spiral-of-death guard: huge dt is clamped to MaxSubStepsPerFrame = 3
        var step2 = scheduler.Advance(5.0);
        Assert.Equal(3, step2.ExecutedTicks);
        Assert.True(step2.Clamped);
        Assert.Equal(5L, scheduler.CurrentTick);

        // Save and restore via GameState.Extensions (NativeAOT source-gen JSON)
        var extensions = new GameExtensionState();
        scheduler.SetTimeScale(2.0);
        scheduler.SetPaused(true);
        scheduler.SaveTo(extensions);

        var restored = new FixedStepScheduler(new FixedStepOptions(0.1, 3));
        Assert.True(restored.TryLoadFrom(extensions));
        Assert.Equal(5L, restored.CurrentTick);
        Assert.Equal(2.0, restored.TimeScale);
        Assert.True(restored.IsPaused);
        Assert.Equal(1, restored.ActiveTaskCount);
    }

    [Fact]
    public void StatusEffectContainer_SupportsStackingPolicies_StatMath_Tags_AndPersistence()
    {
        var container = new StatusEffectContainer(
        [
            new StatusEffectDefinition(
                "fury",
                ["combat", "buff"],
                StatusEffectStackPolicy.Stack,
                MaxStacks: 3,
                Modifiers:
                [
                    new StatModifierSpec("attack", StatModifierOperation.Flat, 5.0),
                    new StatModifierSpec("attack", StatModifierOperation.PercentAdd, 0.2),
                ]),
            new StatusEffectDefinition(
                "haste",
                ["combat", "buff"],
                StatusEffectStackPolicy.Refresh,
                MaxStacks: 1,
                Modifiers:
                [
                    new StatModifierSpec("attack", StatModifierOperation.Multiply, 1.5),
                ]),
            new StatusEffectDefinition(
                "stun_lock",
                ["debuff", "control"],
                StatusEffectStackPolicy.Replace,
                MaxStacks: 1,
                Modifiers:
                [
                    new StatModifierSpec("speed", StatModifierOperation.Override, 0.0),
                ]),
        ]);

        Assert.Equal(1, container.Apply("fury", durationTicks: 3));
        Assert.Equal(2, container.Apply("fury", durationTicks: 2)); // keeps max remaining = 3
        Assert.Equal(1, container.Apply("haste", durationTicks: 1));
        Assert.Equal(1, container.Apply("stun_lock", durationTicks: 4));

        // Base 10 -> (+ 2*5 Flat = 20) * (1 + 0.4) * 1.5 = 42.0
        Assert.Equal(42.0, container.EvaluateStat(10.0, "attack"), precision: 6);
        Assert.Equal(0.0, container.EvaluateStat(25.0, "speed"), precision: 6);

        var expired = container.Tick(1);
        Assert.Equal(["haste"], expired.ToArray());
        Assert.False(container.Has("haste"));
        Assert.True(container.HasTag("control"));

        var dispelled = container.RemoveByTag("control");
        Assert.Equal(["stun_lock"], dispelled.ToArray());
        Assert.Equal(25.0, container.EvaluateStat(25.0, "speed"), precision: 6);

        var extensions = new GameExtensionState();
        container.SaveTo(extensions);

        var reloaded = new StatusEffectContainer(
        [
            new StatusEffectDefinition("fury", ["combat", "buff"], StatusEffectStackPolicy.Stack, 3,
                [new StatModifierSpec("attack", StatModifierOperation.Flat, 5.0), new StatModifierSpec("attack", StatModifierOperation.PercentAdd, 0.2)]),
            new StatusEffectDefinition("haste", ["combat", "buff"], StatusEffectStackPolicy.Refresh, 1),
            new StatusEffectDefinition("stun_lock", ["debuff", "control"], StatusEffectStackPolicy.Replace, 1),
        ]);
        Assert.True(reloaded.TryLoadFrom(extensions));
        Assert.Equal(2, reloaded.GetStacks("fury"));
        Assert.Equal(28.0, reloaded.EvaluateStat(10.0, "attack"), precision: 6);
    }

    [Fact]
    public void LocalizationCatalog_TranslatesWithFallbacks_AndPersistsLocaleViaExtensions()
    {
        var catalog = new LocalizationCatalog(
            initialLocale: "zh-CN",
            tables: new Dictionary<string, IReadOnlyDictionary<string, string>>
            {
                ["en-US"] = new Dictionary<string, string>
                {
                    ["ui.welcome"] = "Welcome, {name}!",
                    ["ui.fallback_only"] = "Gold: $amount$",
                },
                ["zh-CN"] = new Dictionary<string, string>
                {
                    ["ui.welcome"] = "欢迎，{name}！",
                },
            },
            fallbackChain: ["en-US"]);

        Assert.Equal(
            "欢迎，行者！",
            catalog.Format("ui.welcome", new Dictionary<string, string> { ["name"] = "行者" }));
        Assert.Equal(
            "Gold: 50",
            catalog.Format("ui.fallback_only", new Dictionary<string, string> { ["amount"] = "50" }));
        Assert.Equal("[ui.missing]", catalog.Format("ui.missing"));

        catalog.SetLocale("en-US");
        var extensions = new GameExtensionState();
        catalog.SaveTo(extensions);

        var restored = new LocalizationCatalog(
            "zh-CN",
            new Dictionary<string, IReadOnlyDictionary<string, string>>
            {
                ["en-US"] = new Dictionary<string, string> { ["ui.welcome"] = "Welcome, {name}!" },
                ["zh-CN"] = new Dictionary<string, string> { ["ui.welcome"] = "欢迎，{name}！" },
            });
        Assert.True(restored.TryLoadFrom(extensions));
        Assert.Equal("en-US", restored.ActiveLocale);
        Assert.Equal(
            "Welcome, Alex!",
            restored.Format("ui.welcome", new Dictionary<string, string> { ["name"] = "Alex" }));
    }

    [Fact]
    public void UtilityAiSelector_RanksScoresDeterministically_AndAppliesVetoThresholds()
    {
        var decision = UtilityAiSelector.DecideBest(
        [
            new UtilityActionCandidate("blocked_low_hp", BaseWeight: 10.0, Considerations:
            [
                new UtilityConsideration("hp_gate", () => 0.1, MinScore: 0.2),
            ]),
            new UtilityActionCandidate("beta_attack", BaseWeight: 2.0, Considerations:
            [
                new UtilityConsideration("range", () => 0.5),
            ]),
            new UtilityActionCandidate("alpha_attack", BaseWeight: 2.0, Considerations:
            [
                new UtilityConsideration("range", () => 0.5),
            ]),
        ]);

        Assert.NotNull(decision);
        Assert.Equal("alpha_attack", decision!.ActionId); // ties broken cleanly by ordinal ActionId
        Assert.Equal(1.0, decision.Score, precision: 6);
    }

    [Fact]
    public void SaveMigrationChain_UpgradesOldEnvelopeAcrossLocalSaveStoreAndSessionLoad()
    {
        var previousVersion = SaveGame.CurrentVersion - 1;
        var session = PersistenceTestSupport.CreateSession(silver: 250, round: 3);
        var currentSave = session.SaveGameService.CreateSave();
        var legacySave = currentSave with { Version = previousVersion };

        var migrationChain = new SaveMigrationChain(
        [
            new TestStepMigration(previousVersion, SaveGame.CurrentVersion),
        ]);

        // 1) LocalSaveStore reads and migrates legacy save via explicit chain
        var storage = new InMemoryPersistenceStorage();
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));
        var legacyEnvelope = new LocalSaveEnvelope(LocalSaveEnvelope.CurrentVersion, legacySave, clock.UtcNow);
        storage.WriteAllText(
            "saves/save-slot-1.json",
            JsonSerializer.Serialize(legacyEnvelope, GameInfrastructureJsonContext.PortableDefault.LocalSaveEnvelope));

        var defaultStore = LocalSaveStore.FromStorage(storage, () => session.SaveGameService.CreateSave(), clock: clock);
        Assert.False(defaultStore.TryLoad(1, out _, out var defaultFailure));
        Assert.Equal(LocalSaveReadFailureReason.SaveVersionMismatch, defaultFailure);

        var migratingStore = LocalSaveStore.FromStorage(
            storage,
            () => session.SaveGameService.CreateSave(),
            clock: clock,
            migrationChain: migrationChain);
        Assert.True(migratingStore.TryLoad(1, out var migratedEnvelope, out var failureReason));
        Assert.Equal(LocalSaveReadFailureReason.None, failureReason);
        Assert.Equal(SaveGame.CurrentVersion, migratedEnvelope!.SaveGame.Version);
        Assert.Equal("migrated_v_prev", migratedEnvelope.SaveGame.ExtensionStates!.Entries["core.migration.audit"]);

        // 2) SaveGameService.LoadSave directly accepts explicit SaveMigrationChain
        var targetSession = PersistenceTestSupport.CreateSession(silver: 10, round: 1);
        targetSession.SaveGameService.LoadSave(legacySave, migrationChain);
        Assert.Equal(250, targetSession.State.Currency.Silver);
        Assert.True(targetSession.State.Extensions.TryGetRaw("core.migration.audit", out var audit));
        Assert.Equal("migrated_v_prev", audit);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class TestStepMigration(int fromVersion, int toVersion) : ISaveMigration
    {
        public int FromVersion => fromVersion;
        public int ToVersion => toVersion;

        public SaveGame Apply(SaveGame saveGame)
        {
            var ext = GameExtensionState.Restore(saveGame.ExtensionStates);
            ext.SetRaw("core.migration.audit", "migrated_v_prev");
            return saveGame with
            {
                Version = ToVersion,
                ExtensionStates = ext.ToRecord(),
            };
        }
    }
}
