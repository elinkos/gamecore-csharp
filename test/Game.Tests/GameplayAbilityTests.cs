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
        // 默认三段均为 0（瞬发）：适用于回合制、策略、战棋或瞬发主动技
        new GameplayAbilityDefinition(
            Id: "turn_heal",
            Tags: ["ability.support", "ability.magic"],
            ActivationBlockedTags: ["state.silenced", "state.stunned"],
            Costs: [new AbilityCostSpec("stamina", 15)],
            CooldownTicks: 2,
            SelfEffectsOnExecution: [new AbilityAppliedEffectSpec("vitality_boost", DurationTicks: 4)],
            CueId: "cue.turn_heal"),
        // 限次充能技（MaxCharges=2, CooldownTicks=0）：每场战斗限用 2 次，手动 RestoreCharges 重置
        new GameplayAbilityDefinition(
            Id: "encounter_ultimate",
            Tags: ["ability.ultimate"],
            MaxCharges: 2,
            CooldownTicks: 0,
            CueId: "cue.ultimate"),
        // 多段充能自动回充技（MaxCharges=2, CooldownTicks=5）：连放 2 次，每 5 tick 回充 1 格
        new GameplayAbilityDefinition(
            Id: "dash_step",
            Tags: ["ability.movement"],
            ActivationBlockedTags: ["state.stunned"],
            ActivationOwnedTags: ["state.invulnerable"],
            CancelAbilitiesWithTags: ["ability.attack"],
            Costs: [new AbilityCostSpec("stamina", 10)],
            CooldownTicks: 5,
            MaxCharges: 2,
            ActiveTicks: 2,
            RecoveryTicks: 1,
            CueId: "cue.dash"),
        // 分段技能（前摇/执行/后摇）：动作/蓄力引导技，按需配置分段时间轴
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
            SelfEffectsOnExecution: [new AbilityAppliedEffectSpec("battle_trance", DurationTicks: 8)],
            CueId: "cue.heavy_cleave"),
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
            Id: "war_cry",
            Tags: ["ability.shout"],
            ActivationRequiredTags: ["state.berserk"],
            Costs: [new AbilityCostSpec("stamina", 10)],
            CooldownTicks: 4,
            SelfEffectsOnActivate: [new AbilityAppliedEffectSpec("vitality_boost", DurationTicks: 6)],
            CueId: "cue.war_cry"),
    ];

    [Fact]
    public void GameplayAbilityCapability_SupportsInstantTurnBasedAndPhasedExecutionAndCharges()
    {
        using var runtime = new ModularRuntimeBuilder("universal-gas")
            .AddCapability(new GameplayAbilityCapability(CreateTestAbilities(), CreateTestAttributes()))
            .AddCapability(new StatusEffectsCapability(CreateTestEffects())) // 延迟反向注册互查
            .Build();

        var gas = runtime.GetService<GameplayAbilitySystem>();
        var fx = runtime.GetService<StatusEffectContainer>();

        var events = new List<string>();
        runtime.Context.Events.Subscribe<AbilityActivatedEvent>(GameplayAbilitySystem.ActivatedEventTopic, e => events.Add($"act:{e.AbilityId}:instant={e.IsInstant}:targets={string.Join(',', e.TargetIds)}"));
        runtime.Context.Events.Subscribe<AbilityExecutionWindowEvent>(GameplayAbilitySystem.ExecutionWindowEventTopic, e => events.Add($"win:{e.AbilityId}:{e.ActiveTicks}"));
        runtime.Context.Events.Subscribe<AbilityExecutionConfirmedEvent>(GameplayAbilitySystem.ExecutionConfirmedEventTopic, e => events.Add($"confirm:{e.AbilityId}:{string.Join(',', e.TargetIds)}"));
        runtime.Context.Events.Subscribe<AbilityEndedEvent>(GameplayAbilitySystem.EndedEventTopic, e => events.Add($"end:{e.AbilityId}:canceled={e.WasCanceled}"));
        runtime.Context.Events.Subscribe<AbilityCueEvent>(GameplayAbilitySystem.CueEventTopic, e => events.Add($"cue:{e.CueId}:{e.Trigger}"));

        // 1. 默认瞬发技能（回合制直接施放：零滞留、自动触发 SelfEffectsOnExecution 与目标列表透传）
        var heal = gas.TryActivate("turn_heal", ["ally_1"]);
        Assert.True(heal.Success);
        Assert.False(gas.IsAbilityActive("turn_heal"));
        Assert.Equal(85, gas.GetAttributeCurrent("stamina"), precision: 6);
        Assert.Equal(2, gas.GetCooldownRemainingTicks("turn_heal"));
        Assert.Equal(150, gas.GetAttributeCurrent("max_hp"), precision: 6);
        Assert.Contains("act:turn_heal:instant=True:targets=ally_1", events);
        Assert.Contains("confirm:turn_heal:ally_1", events);
        Assert.Contains("end:turn_heal:canceled=False", events);

        // 2. 限次大招（MaxCharges=2, CooldownTicks=0）：用完 2 次拒绝，RestoreCharges 恢复
        Assert.Equal(2, gas.GetRemainingCharges("encounter_ultimate"));
        Assert.True(gas.TryActivate("encounter_ultimate", ["boss"]).Success);
        Assert.True(gas.TryActivate("encounter_ultimate", ["boss"]).Success);
        Assert.Equal(0, gas.GetRemainingCharges("encounter_ultimate"));
        var noCharges = gas.TryActivate("encounter_ultimate", ["boss"]);
        Assert.False(noCharges.Success);
        Assert.Equal(AbilityActivationRejectionReason.NoChargesRemaining, noCharges.Reason);
        gas.RestoreCharges("encounter_ultimate", 1);
        Assert.Equal(1, gas.GetRemainingCharges("encounter_ultimate"));

        // 恢复满体力并清空 turn_heal 冷却（2 tick）
        Assert.Equal(0, gas.AdvanceTicks(2));
        Assert.Equal(0, gas.GetCooldownRemainingTicks("turn_heal"));
        gas.SetAttributeBase("stamina", 100);

        // 3. Stun 状态阻止激活且零耗费、零冷却
        fx.Apply("stun", durationTicks: 2);
        var stunCheck = gas.TryActivate("heavy_cleave");
        Assert.False(stunCheck.Success);
        Assert.Equal(AbilityActivationRejectionReason.BlockedByTag, stunCheck.Reason);
        Assert.Equal(100, gas.GetAttributeCurrent("stamina"), precision: 6);
        Assert.Equal(0, gas.GetCooldownRemainingTicks("heavy_cleave"));
        fx.Remove("stun");

        // 4. 分段能力 + 阻塞 + 执行窗口 + ConfirmExecution
        Assert.True(gas.TryActivate("heavy_cleave").Success);
        Assert.Equal(65, gas.GetAttributeCurrent("stamina"), precision: 6);
        var blockedLight = gas.TryActivate("light_slash");
        Assert.False(blockedLight.Success);
        Assert.Equal(AbilityActivationRejectionReason.BlockedByTag, blockedLight.Reason);

        gas.AdvanceTicks(1); // 进入 Active(2)
        Assert.Contains("win:heavy_cleave:2", events);
        gas.ConfirmExecution("heavy_cleave", ["enemy_01"]);
        Assert.Equal(35, gas.GetAttributeCurrent("attack"), precision: 6);
        Assert.Contains("confirm:heavy_cleave:enemy_01", events);

        // 5. 多充能位移技取消重击，并验证自动回充与余数结转（MaxCharges=2, CooldownTicks=5）
        Assert.True(gas.TryActivate("dash_step").Success);
        Assert.False(gas.IsAbilityActive("heavy_cleave"));
        Assert.Contains("end:heavy_cleave:canceled=True", events);
        Assert.True(gas.HasTag("state.invulnerable"));
        Assert.Equal(1, gas.GetRemainingCharges("dash_step"));
        Assert.Equal(5, gas.GetCooldownRemainingTicks("dash_step"));

        // 推进 3 tick 结束首次 dash_step（剩余回充 5-3=2 tick）
        Assert.Equal(1, gas.AdvanceTicks(3));
        Assert.False(gas.HasTag("state.invulnerable"));
        Assert.Equal(1, gas.GetRemainingCharges("dash_step"));
        Assert.Equal(2, gas.GetCooldownRemainingTicks("dash_step"));

        // 连续消费第 2 格充能（Remaining=0，持续回充倒计时 2），再推进 3 tick -> 先完成第 1 格回充，剩余 1 tick 结转入第 2 格（5-1=4）
        Assert.True(gas.TryActivate("dash_step").Success);
        Assert.Equal(0, gas.GetRemainingCharges("dash_step"));
        Assert.Equal(1, gas.AdvanceTicks(3));
        Assert.Equal(1, gas.GetRemainingCharges("dash_step"));
        Assert.Equal(4, gas.GetCooldownRemainingTicks("dash_step"));

        // 6. NativeAOT JSON 存读往返（含 Charges、Cooldowns、LooseTags、Bases）
        gas.AddLooseTag("state.berserk");
        Assert.True(gas.TryActivate("war_cry").Success);

        var json = runtime.SaveToJson();
        using var restored = new ModularRuntimeBuilder("universal-gas")
            .AddCapability(new GameplayAbilityCapability(CreateTestAbilities(), CreateTestAttributes()))
            .AddCapability(new StatusEffectsCapability(CreateTestEffects()))
            .Build();
        restored.RestoreFromJson(json);

        var rGas = restored.GetService<GameplayAbilitySystem>();
        Assert.True(rGas.HasTag("state.berserk"));
        Assert.Equal(1, rGas.GetRemainingCharges("dash_step"));
        Assert.Equal(4, rGas.GetCooldownRemainingTicks("dash_step"));
        Assert.Equal(1, rGas.GetRemainingCharges("encounter_ultimate"));
        Assert.Equal(4, rGas.GetCooldownRemainingTicks("war_cry"));
    }

    [Fact]
    public void GameplayAbilitySystem_AtomicCostCheckAndMultiAttributeClampedRestore()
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
                new AbilityAttributeSpec("max_hp", 100, MinValue: 1),
                new AbilityAttributeSpec("hp", 50, MinValue: 0, MaxAttributeId: "max_hp"),
                new AbilityAttributeSpec("stamina", 40, MinValue: 0, MaxValue: 100),
            ]);

        var fail = gas.TryActivate("double_cost");
        Assert.False(fail.Success);
        Assert.Equal(AbilityActivationRejectionReason.InsufficientCost, fail.Reason);
        Assert.Equal("stamina", fail.Detail);
        Assert.Equal(50, gas.GetAttributeCurrent("hp"), precision: 6);
        Assert.Equal(0, gas.GetCooldownRemainingTicks("double_cost"));

        gas.SetAttributeBase("stamina", 100);
        Assert.True(gas.TryActivate("double_cost").Success);
        gas.AdvanceTicks(1);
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
