using Game.Core.Abilities;
using Game.Core.Runtime;
using Game.Core.StatusEffects;
using Xunit;

namespace Game.Tests;

public sealed class GameplayAbilityTests
{
    private static StatusEffectDefinition[] CreateTestEffects() =>
    [
        new StatusEffectDefinition(
            "stun",
            ["state.stunned", "debuff"],
            StatusEffectStackPolicy.Refresh),
        new StatusEffectDefinition(
            "vitality_boost",
            ["buff"],
            StatusEffectStackPolicy.Refresh,
            Modifiers: [new StatModifierSpec("max_hp", StatModifierOperation.Flat, 50)]),
        new StatusEffectDefinition(
            "battle_trance",
            ["buff.trance"],
            StatusEffectStackPolicy.Stack,
            MaxStacks: 3,
            Modifiers: [new StatModifierSpec("attack", StatModifierOperation.Flat, 15)]),
    ];

    private static AbilityAttributeSpec[] CreateTestAttributes() =>
    [
        new AbilityAttributeSpec("max_hp", BaseValue: 100, MinValue: 1),
        new AbilityAttributeSpec("hp", BaseValue: 100, MinValue: 0, MaxAttributeId: "max_hp"),
        new AbilityAttributeSpec("stamina", BaseValue: 100, MinValue: 0, MaxValue: 100),
        new AbilityAttributeSpec("attack", BaseValue: 20, MinValue: 0),
    ];

    private static GameplayAbilityDefinition[] CreateTestAbilities() =>
    [
        new GameplayAbilityDefinition(
            Id: "light_slash",
            Tags: ["ability.light", "ability.attack"],
            ActivationBlockedTags: ["state.stunned"],
            Costs: [new AbilityCostSpec("stamina", 15)],
            CooldownTicks: 2,
            StartupTicks: 1,
            ActiveTicks: 1,
            RecoveryTicks: 1,
            CueId: "cue.light_slash"),
        new GameplayAbilityDefinition(
            Id: "heavy_cleave",
            Tags: ["ability.heavy", "ability.attack"],
            ActivationBlockedTags: ["state.stunned"],
            BlockAbilitiesWithTags: ["ability.light"],
            Costs: [new AbilityCostSpec("stamina", 35)],
            CooldownTicks: 5,
            StartupTicks: 1,
            ActiveTicks: 2,
            RecoveryTicks: 2,
            SelfEffectsOnHit: [new AbilityAppliedEffectSpec("battle_trance", DurationTicks: 8)],
            CueId: "cue.heavy_cleave"),
        new GameplayAbilityDefinition(
            Id: "dodge_roll",
            Tags: ["ability.movement", "ability.dodge"],
            ActivationBlockedTags: ["state.stunned"],
            ActivationOwnedTags: ["state.invulnerable"],
            CancelAbilitiesWithTags: ["ability.attack"],
            Costs: [new AbilityCostSpec("stamina", 20)],
            CooldownTicks: 3,
            StartupTicks: 0,
            ActiveTicks: 2,
            RecoveryTicks: 1,
            CueId: "cue.dodge"),
        new GameplayAbilityDefinition(
            Id: "war_cry",
            Tags: ["ability.shout"],
            ActivationRequiredTags: ["state.berserk"],
            Costs: [new AbilityCostSpec("stamina", 10)],
            CooldownTicks: 4,
            StartupTicks: 0,
            ActiveTicks: 0,
            RecoveryTicks: 0,
            SelfEffectsOnActivate: [new AbilityAppliedEffectSpec("vitality_boost", DurationTicks: 6)],
            CueId: "cue.war_cry"),
    ];

    [Fact]
    public void GameplayAbilityCapability_IntegratesStatusEffectsTagsPhasesHitboxCancelAndCooldowns()
    {
        using var runtime = new ModularRuntimeBuilder("gas-arpg")
            .AddCapability(new GameplayAbilityCapability(CreateTestAbilities(), CreateTestAttributes()))
            .AddCapability(new StatusEffectsCapability(CreateTestEffects())) // 故意后注册，验证延迟互查
            .Build();

        var gas = runtime.GetService<GameplayAbilitySystem>();
        var fx = runtime.GetService<StatusEffectContainer>();

        var events = new List<string>();
        runtime.Context.Events.Subscribe<AbilityActivatedEvent>(GameplayAbilitySystem.ActivatedEventTopic, e => events.Add($"act:{e.AbilityId}:{e.InitialPhase}"));
        runtime.Context.Events.Subscribe<AbilityHitboxWindowEvent>(GameplayAbilitySystem.HitboxWindowEventTopic, e => events.Add($"hitbox:{e.AbilityId}:{e.ActiveTicks}"));
        runtime.Context.Events.Subscribe<AbilityHitConfirmedEvent>(GameplayAbilitySystem.HitConfirmedEventTopic, e => events.Add($"hit:{e.AbilityId}:{string.Join(',', e.TargetIds)}"));
        runtime.Context.Events.Subscribe<AbilityEndedEvent>(GameplayAbilitySystem.EndedEventTopic, e => events.Add($"end:{e.AbilityId}:canceled={e.WasCanceled}"));
        runtime.Context.Events.Subscribe<AbilityCueEvent>(GameplayAbilitySystem.CueEventTopic, e => events.Add($"cue:{e.CueId}:{e.Trigger}"));

        // 1. Buff 动态扩容 MaxHp 与属性 Clamp
        fx.Apply("vitality_boost", durationTicks: 10);
        Assert.Equal(150, gas.GetAttributeCurrent("max_hp"), precision: 6);
        gas.ModifyAttributeBase("hp", 50); // base 仍受基础 max_hp=100 钳制；若给 base=100、当前 hp 上限 150
        Assert.Equal(100, gas.GetAttributeBase("hp"), precision: 6);
        gas.ModifyAttributeBase("hp", -40);
        Assert.Equal(60, gas.GetAttributeCurrent("hp"), precision: 6);

        // 2. RequiredTag 校验（未带 state.berserk 时禁止施放）
        var reqCheck = gas.TryActivate("war_cry");
        Assert.False(reqCheck.Success);
        Assert.Equal(AbilityActivationRejectionReason.MissingRequiredTag, reqCheck.Reason);
        Assert.Equal(100, gas.GetAttributeCurrent("stamina"), precision: 6);

        // 3. Stun 状态阻止激活且不扣开销、不起冷却
        fx.Apply("stun", durationTicks: 2);
        var stunCheck = gas.TryActivate("heavy_cleave");
        Assert.False(stunCheck.Success);
        Assert.Equal(AbilityActivationRejectionReason.BlockedByTag, stunCheck.Reason);
        Assert.Equal(100, gas.GetAttributeCurrent("stamina"), precision: 6);
        Assert.Equal(0, gas.GetCooldownRemainingTicks("heavy_cleave"));

        fx.Remove("stun");

        // 4. 成功施放 heavy_cleave：扣减 35 体力（剩 65）、起 5 tick 冷却，进入 Startup(1)
        var cleave = gas.TryActivate("heavy_cleave");
        Assert.True(cleave.Success);
        Assert.Equal(65, gas.GetAttributeCurrent("stamina"), precision: 6);
        Assert.Equal(5, gas.GetCooldownRemainingTicks("heavy_cleave"));
        Assert.True(gas.TryGetActivePhase("heavy_cleave", out var phase, out var rem) && phase == AbilityPhase.Startup && rem == 1);

        // 5. 运行重击期间阻塞轻攻击标签（ability.light）
        var blockedLight = gas.TryActivate("light_slash");
        Assert.False(blockedLight.Success);
        Assert.Equal(AbilityActivationRejectionReason.BlockedByTag, blockedLight.Reason);

        // 6. 推进 1 tick -> 进入 Active 判定窗口并触发 hitbox_window 与 cue
        gas.AdvanceTicks(1);
        Assert.True(gas.TryGetActivePhase("heavy_cleave", out phase, out rem) && phase == AbilityPhase.Active && rem == 2);
        Assert.Contains("hitbox:heavy_cleave:2", events);

        // 7. 宿主物理命中回调确认，触发 SelfEffectsOnHit（battle_trance）
        gas.ConfirmHit("heavy_cleave", ["enemy_01"]);
        Assert.Equal(35, gas.GetAttributeCurrent("attack"), precision: 6); // 20 + 15
        Assert.Contains("hit:heavy_cleave:enemy_01", events);
        Assert.Contains("cue:cue.heavy_cleave:hit_confirmed", events);

        // 8. 闪避取消正在执行的 heavy_cleave，并附带 ActivationOwnedTags（state.invulnerable）
        var dodge = gas.TryActivate("dodge_roll");
        Assert.True(dodge.Success);
        Assert.False(gas.IsAbilityActive("heavy_cleave"));
        Assert.Contains("end:heavy_cleave:canceled=True", events);
        Assert.True(gas.HasTag("state.invulnerable"));
        Assert.Equal(45, gas.GetAttributeCurrent("stamina"), precision: 6); // 65 - 20

        // 9. 推进 3 tick 结束闪避（Active 2 + Recovery 1），释放 state.invulnerable
        Assert.Equal(1, gas.AdvanceTicks(3));
        Assert.False(gas.IsAbilityActive("dodge_roll"));
        Assert.False(gas.HasTag("state.invulnerable"));
        Assert.Contains("end:dodge_roll:canceled=False", events);
        Assert.Equal(1, gas.GetCooldownRemainingTicks("heavy_cleave")); // 5 - (1 + 3) = 1

        // 10. 瞬发技能 + NativeAOT JSON 存读往返
        gas.AddLooseTag("state.berserk");
        var cry = gas.TryActivate("war_cry");
        Assert.True(cry.Success);
        Assert.Contains("cue:cue.war_cry:instant", events);

        var json = runtime.SaveToJson();
        using var restored = new ModularRuntimeBuilder("gas-arpg")
            .AddCapability(new GameplayAbilityCapability(CreateTestAbilities(), CreateTestAttributes()))
            .AddCapability(new StatusEffectsCapability(CreateTestEffects()))
            .Build();
        restored.RestoreFromJson(json);

        var rGas = restored.GetService<GameplayAbilitySystem>();
        Assert.True(rGas.HasTag("state.berserk"));
        Assert.Equal(35, rGas.GetAttributeCurrent("stamina"), precision: 6); // 45 - 10
        Assert.Equal(1, rGas.GetCooldownRemainingTicks("heavy_cleave"));
        Assert.Equal(4, rGas.GetCooldownRemainingTicks("war_cry"));
    }

    [Fact]
    public void GameplayAbilitySystem_AtomicCostCheckAndMidPhasePersistence()
    {
        var gas = new GameplayAbilitySystem(
            [
                new GameplayAbilityDefinition(
                    "double_cost",
                    Costs: [new AbilityCostSpec("hp", 10), new AbilityCostSpec("stamina", 80)],
                    CooldownTicks: 5,
                    StartupTicks: 2,
                    ActiveTicks: 2),
            ],
            [
                new AbilityAttributeSpec("hp", 50, MinValue: 0, MaxValue: 50),
                new AbilityAttributeSpec("stamina", 40, MinValue: 0, MaxValue: 100),
            ]);

        // hp 足够（50>=10）但 stamina 不足（40<80）：原子拒绝，hp 不得部分扣减
        var fail = gas.TryActivate("double_cost");
        Assert.False(fail.Success);
        Assert.Equal(AbilityActivationRejectionReason.InsufficientCost, fail.Reason);
        Assert.Equal("stamina", fail.Detail);
        Assert.Equal(50, gas.GetAttributeCurrent("hp"), precision: 6);
        Assert.Equal(0, gas.GetCooldownRemainingTicks("double_cost"));

        // 补满 stamina 后释放并存入快照，验证阶段残留 Tick 与跨属性上限扩容（max_hp=200, hp=180）无损恢复
        gas.SetAttributeBase("stamina", 100);
        Assert.True(gas.TryActivate("double_cost").Success);
        gas.AdvanceTicks(1); // 剩 Startup=1
        var snap = gas.ToSnapshot();

        var leveledSnap = snap with
        {
            AttributeBases = new Dictionary<string, double>(snap.AttributeBases)
            {
                ["hp"] = 180,
                ["max_hp"] = 200,
            },
        };
        var gas2 = new GameplayAbilitySystem(
            [
                new GameplayAbilityDefinition(
                    "double_cost",
                    Costs: [new AbilityCostSpec("hp", 10), new AbilityCostSpec("stamina", 80)],
                    CooldownTicks: 5,
                    StartupTicks: 2,
                    ActiveTicks: 2),
            ],
            [
                new AbilityAttributeSpec("max_hp", 100, MinValue: 1),
                new AbilityAttributeSpec("hp", 50, MinValue: 0, MaxAttributeId: "max_hp"),
                new AbilityAttributeSpec("stamina", 40, MinValue: 0, MaxValue: 100),
            ]);
        gas2.Restore(leveledSnap);
        Assert.Equal(200, gas2.GetAttributeBase("max_hp"), precision: 6);
        Assert.Equal(180, gas2.GetAttributeBase("hp"), precision: 6);
        Assert.Equal(20, gas2.GetAttributeBase("stamina"), precision: 6);
        Assert.Equal(4, gas2.GetCooldownRemainingTicks("double_cost"));
        Assert.True(gas2.TryGetActivePhase("double_cost", out var ph, out var rem) && ph == AbilityPhase.Startup && rem == 1);
    }
}
