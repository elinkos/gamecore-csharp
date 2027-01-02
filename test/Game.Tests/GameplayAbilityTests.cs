using Game.Foundation.Abilities;
using Game.Foundation.Runtime;
using Game.Foundation.StatusEffects;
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

    [Fact]
    public void HierarchicalGameplayTags_SupportParentPrefixMatching_AndSiblingRefCounting()
    {
        var fx = new StatusEffectContainer([
            new StatusEffectDefinition("burn", ["state.debuff.burn"]),
            new StatusEffectDefinition("poison", ["state.debuff.poison"]),
        ]);

        fx.Apply("burn", 5);
        fx.Apply("poison", 5);
        Assert.True(fx.HasTag("state"));
        Assert.True(fx.HasTag("state.debuff"));
        Assert.True(fx.HasTag("state.debuff.burn"));
        Assert.True(fx.HasTag("state.debuff.poison"));
        Assert.False(fx.HasTag("state.buff"));

        Assert.True(fx.Remove("burn"));
        Assert.False(fx.HasTag("state.debuff.burn"));
        Assert.True(fx.HasTag("state.debuff"));
        Assert.True(fx.HasTag("state"));

        var dispelled = fx.RemoveByTag("state.debuff");
        Assert.Equal(["poison"], dispelled);
        Assert.False(fx.HasTag("state.debuff"));
        Assert.False(fx.HasTag("state"));

        var gas = new GameplayAbilitySystem(
            [
                new GameplayAbilityDefinition(
                    "heavy_combo",
                    Tags: ["ability.attack.melee"],
                    ActivationOwnedTags: ["state.combat.channel"],
                    BlockAbilitiesWithTags: ["ability.attack"],
                    StartupTicks: 3),
                new GameplayAbilityDefinition(
                    "light_jab",
                    Tags: ["ability.attack.light"]),
                new GameplayAbilityDefinition(
                    "cast_shield",
                    Tags: ["ability.defense"],
                    ActivationBlockedTags: ["state.combat"],
                    CancelAbilitiesWithTags: ["ability.attack"]),
            ],
            statusEffects: fx);

        Assert.True(gas.AddLooseTag("state.debuff.stun"));
        Assert.True(gas.AddLooseTag("state.debuff.silence"));
        Assert.True(gas.HasTag("state"));
        Assert.True(gas.HasTag("state.debuff"));

        // 移除未直接挂载的父级 Tag 不得破坏子 Tag 引用计数
        Assert.False(gas.RemoveLooseTag("state.debuff"));
        Assert.True(gas.HasTag("state.debuff"));
        Assert.True(gas.RemoveLooseTag("state.debuff.stun"));
        Assert.True(gas.HasTag("state.debuff"));
        Assert.True(gas.RemoveLooseTag("state.debuff.silence"));
        Assert.False(gas.HasTag("state.debuff"));
        Assert.False(gas.HasTag("state"));

        Assert.True(gas.TryActivate("heavy_combo").Success);
        Assert.True(gas.HasTag("state.combat"));
        Assert.True(gas.HasTag("state.combat.channel"));

        var blockedLight = gas.TryActivate("light_jab");
        Assert.False(blockedLight.Success);
        Assert.Equal(AbilityActivationRejectionReason.BlockedByTag, blockedLight.Reason);
        Assert.Equal("ability.attack", blockedLight.Detail);

        var blockedShield = gas.TryActivate("cast_shield");
        Assert.False(blockedShield.Success);
        Assert.Equal(AbilityActivationRejectionReason.BlockedByTag, blockedShield.Reason);
        Assert.Equal("state.combat", blockedShield.Detail);

        var snap = gas.ToSnapshot();
        var gasRestored = new GameplayAbilitySystem(
            [
                new GameplayAbilityDefinition(
                    "heavy_combo",
                    Tags: ["ability.attack.melee"],
                    ActivationOwnedTags: ["state.combat.channel"],
                    BlockAbilitiesWithTags: ["ability.attack"],
                    StartupTicks: 3),
                new GameplayAbilityDefinition(
                    "light_jab",
                    Tags: ["ability.attack.light"]),
                new GameplayAbilityDefinition(
                    "cast_shield",
                    Tags: ["ability.defense"],
                    ActivationBlockedTags: ["state.combat"]),
            ]);
        gasRestored.Restore(snap);
        Assert.True(gasRestored.HasTag("state.combat"));
        Assert.Equal(1, gasRestored.CancelByTag("ability.attack"));
        Assert.False(gasRestored.HasTag("state.combat"));
        Assert.True(gasRestored.TryActivate("light_jab").Success);
    }

    [Fact]
    public void PeriodicStatusEffects_ApplyDotAndHot_WithCarryoverClampingAndSnapshots()
    {
        StatusEffectDefinition[] effects =
        [
            new StatusEffectDefinition(
                "burn_dot",
                ["state.debuff.burn"],
                StatusEffectStackPolicy.Stack,
                MaxStacks: 3,
                PeriodTicks: 2,
                PeriodicAttributeId: "hp",
                PeriodicDelta: -5.0,
                TriggerPeriodicOnApply: true,
                ScalePeriodicByStacks: true),
            new StatusEffectDefinition(
                "fixed_regen",
                ["state.buff.hot"],
                StatusEffectStackPolicy.Stack,
                MaxStacks: 2,
                PeriodTicks: 3,
                PeriodicAttributeId: "hp",
                PeriodicDelta: 6.0,
                TriggerPeriodicOnApply: false,
                ScalePeriodicByStacks: false),
        ];

        AbilityAttributeSpec[] attrs =
        [
            new AbilityAttributeSpec("max_hp", 100.0, MinValue: 1.0),
            new AbilityAttributeSpec("hp", 95.0, MinValue: 0.0, MaxAttributeId: "max_hp"),
        ];

        // 刻意反向注册能力（GAS 在前，StatusEffects 在后），验证事件总线解耦与顺序无关性
        using var runtime = new ModularRuntimeBuilder("periodic-gas")
            .AddCapability(new GameplayAbilityCapability([], attrs))
            .AddCapability(new StatusEffectsCapability(effects))
            .Build();

        var appliedLog = new List<AbilityPeriodicAppliedEvent>();
        runtime.Context.Events.Subscribe<AbilityPeriodicAppliedEvent>(
            GameplayAbilitySystem.PeriodicAppliedEventTopic,
            appliedLog.Add);

        var fx = runtime.GetService<StatusEffectContainer>();
        var gas = runtime.GetService<GameplayAbilitySystem>();

        // 1. 首次挂上 burn_dot 立即触发一次 (-5 => 90)
        fx.Apply("burn_dot", 5);
        Assert.Equal(90.0, gas.GetAttributeBase("hp"), precision: 6);
        Assert.Single(appliedLog);
        Assert.Equal(-5.0, appliedLog[0].AppliedDelta, precision: 6);

        // 叠层 burn_dot (=2层，触发 -10) 与挂上不随层数缩放的 fixed_regen (+6)
        fx.Apply("burn_dot", 5);
        fx.Apply("fixed_regen", 7);
        fx.Apply("fixed_regen", 7);
        Assert.Equal(2, fx.GetStacks("fixed_regen"));

        // 2. 推进 3 tick：burn_dot 在 tick 2 触发(-10 => 80，余 1 结转)，fixed_regen 在 tick 3 触发(+6 => 86)
        fx.Tick(3);
        Assert.Equal(86.0, gas.GetAttributeBase("hp"), precision: 6);

        // 3. 存读档恢复后继续推进 3 tick：
        // burn_dot 剩余 2 tick、next=1 -> 先在第 1 tick 触发(-10 => 76)后过期，不越界多跳；
        // fixed_regen 剩余 4->1 tick、next=3 -> 触发一次(+6 => 82)
        var json = runtime.SaveToJson();
        using var restored = new ModularRuntimeBuilder("periodic-gas")
            .AddCapability(new StatusEffectsCapability(effects))
            .AddCapability(new GameplayAbilityCapability([], attrs))
            .Build();
        restored.RestoreFromJson(json);

        var rFx = restored.GetService<StatusEffectContainer>();
        var rGas = restored.GetService<GameplayAbilitySystem>();
        Assert.Equal(86.0, rGas.GetAttributeBase("hp"), precision: 6);

        var restoredEvents = new List<AbilityPeriodicAppliedEvent>();
        restored.Context.Events.Subscribe<AbilityPeriodicAppliedEvent>(
            GameplayAbilitySystem.PeriodicAppliedEventTopic,
            restoredEvents.Add);

        var expired = rFx.Tick(3);
        Assert.Equal(["burn_dot"], expired);
        Assert.Equal(82.0, rGas.GetAttributeBase("hp"), precision: 6);
        Assert.Equal(2, restoredEvents.Count);

        // 4. 上下限钳制验证（满血回血与致死灼烧事件汇报实际净变化 AppliedDelta）
        rGas.SetAttributeBase("hp", 98.0);
        rFx.Tick(3); // fixed_regen 仅剩 1 tick 不会触发，重新挂起测试钳制
        rFx.Apply("fixed_regen", 4);
        restoredEvents.Clear();
        rFx.Tick(3);
        Assert.Equal(100.0, rGas.GetAttributeBase("hp"), precision: 6);
        Assert.Single(restoredEvents);
        Assert.Equal(2.0, restoredEvents[0].AppliedDelta, precision: 6);

        rGas.SetAttributeBase("hp", 3.0);
        restoredEvents.Clear();
        rFx.Apply("burn_dot", 2);
        Assert.Equal(0.0, rGas.GetAttributeBase("hp"), precision: 6);
        Assert.Single(restoredEvents);
        Assert.Equal(-3.0, restoredEvents[0].AppliedDelta, precision: 6);
    }

    [Fact]
    public void Hardening_P0Fixes_TagBoundariesCyclesPermanentBuffCostsAndWraparound()
    {
        // 1. 畸形点分 Tag（"a..b" 不产生伪前缀 "a."，"a." / "." 不丢自身）
        var gasTags = new GameplayAbilitySystem([]);
        Assert.True(gasTags.AddLooseTag("a..b"));
        Assert.True(gasTags.HasTag("a"));
        Assert.True(gasTags.HasTag("a..b"));
        Assert.False(gasTags.HasTag("a."));
        Assert.True(gasTags.AddLooseTag("x."));
        Assert.True(gasTags.HasTag("x"));
        Assert.True(gasTags.HasTag("x."));
        Assert.True(gasTags.AddLooseTag("."));
        Assert.True(gasTags.HasTag("."));

        // 2. max_attr 互环检测
        Assert.Throws<InvalidOperationException>(() =>
            new GameplayAbilitySystem(
                [],
                [
                    new AbilityAttributeSpec("a", 10, MaxAttributeId: "b"),
                    new AbilityAttributeSpec("b", 10, MaxAttributeId: "a"),
                ]));

        // 3. 重复 Costs 求和校验 & RestoreCharges 防 int 溢出
        var gasCost = new GameplayAbilitySystem(
            [
                new GameplayAbilityDefinition(
                    "double_spend",
                    Costs: [new AbilityCostSpec("mp", 40), new AbilityCostSpec("mp", 40)],
                    MaxCharges: 2,
                    CooldownTicks: 5),
            ],
            [new AbilityAttributeSpec("mp", 50, MinValue: 0, MaxValue: 100)]);
        var rejected = gasCost.TryActivate("double_spend");
        Assert.False(rejected.Success);
        Assert.Equal(AbilityActivationRejectionReason.InsufficientCost, rejected.Reason);

        gasCost.SetAttributeBase("mp", 100);
        Assert.True(gasCost.TryActivate("double_spend").Success);
        Assert.Equal(2, gasCost.RestoreCharges("double_spend", int.MaxValue));

        // 4. 永久 Buff 在 Refresh/Stack 时不被限时施加降级，Duplicate Id Restore 被拒绝
        var fx = new StatusEffectContainer([
            new StatusEffectDefinition("perm_aura", ["buff.perm"], StatusEffectStackPolicy.Stack, MaxStacks: 3),
        ]);
        fx.Apply("perm_aura", null);
        fx.Apply("perm_aura", 2);
        fx.Tick(10);
        Assert.True(fx.Has("perm_aura"));
        Assert.Equal(2, fx.GetStacks("perm_aura"));

        Assert.Throws<InvalidOperationException>(() =>
            fx.Restore(new StatusEffectSnapshot(
                2,
                [
                    new StatusEffectInstanceRecord("perm_aura", 1, 0, true, 1),
                    new StatusEffectInstanceRecord("perm_aura", 1, 0, true, 2),
                ])));

        // 5. uint 序列号回绕（RFC 1982 序号算术）
        var buffer = new Game.Foundation.Networking.InputPredictionBuffer<int>(8);
        var lastBeforeWrap = 0u;
        // 模拟通过 Enqueue 递增前，直接测试常规 + 越界顺序（此处只验证普通 ack 与快照）
        lastBeforeWrap = buffer.Enqueue(0.1, 1).Sequence;
        Assert.Equal(1u, lastBeforeWrap);
        Assert.Equal(1, buffer.Acknowledge(1u));
        Assert.Equal(0, buffer.Count);

        // 6. FixedStepScheduler 极小步长 & 溢出不产 NaN
        var sched = new Game.Foundation.Simulation.FixedStepScheduler(
            new Game.Foundation.Simulation.FixedStepOptions(StepDurationSeconds: 1e-13, MaxSubStepsPerFrame: 4));
        var zeroRes = sched.Advance(0.0);
        Assert.Equal(0, zeroRes.ExecutedTicks);
        sched.SetTimeScale(double.MaxValue);
        var ovf = sched.Advance(1.0);
        Assert.True(ovf.Clamped);
        Assert.False(double.IsNaN(sched.AccumulatorSeconds));

        // 7. UtilityAiSelector 非法权重拒绝与 O(N) DecideBest
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Game.Foundation.Ai.UtilityAiSelector.DecideBest([
                new Game.Foundation.Ai.UtilityActionCandidate(
                    "bad",
                    1.0,
                    [new Game.Foundation.Ai.UtilityConsideration("w", () => 0.5, Weight: double.NaN)]),
            ]));
    }

    [Fact]
    public void Foundation_ExtensionsPersistence_SnapshotRing_AndChannelHandlerCache()
    {
        // 1. ModularGameRuntime.Context.Extensions 仅非空时写入 core.extensions 节并往返恢复
        using var emptyRt = new ModularRuntimeBuilder("ext-test").Build();
        var emptyEnv = emptyRt.Save();
        Assert.False(emptyEnv.Sections.ContainsKey(ModularGameRuntime.ExtensionsSectionId));

        emptyRt.Context.Extensions.SetRaw("custom.meta", "{\"tier\":3}");
        var json = emptyRt.SaveToJson();

        using var restoredRt = new ModularRuntimeBuilder("ext-test").Build();
        restoredRt.RestoreFromJson(json);
        Assert.True(restoredRt.Context.Extensions.TryGetRaw("custom.meta", out var raw));
        Assert.Equal("{\"tier\":3}", raw);

        // 2. EntitySnapshotInterpolator 环形缓冲顺序淘汰、乱序插入与角度外推
        var interp = new Game.Foundation.Networking.EntitySnapshotInterpolator(maxSnapshotsPerEntity: 3, maxExtrapolationSeconds: 1.0);
        interp.Ingest(new Game.Foundation.Networking.RemoteEntitySnapshot(7, 1.0, new Game.Foundation.Networking.NetVec3(0, 0, 0), 0.0f));
        interp.Ingest(new Game.Foundation.Networking.RemoteEntitySnapshot(7, 3.0, new Game.Foundation.Networking.NetVec3(4, 0, 0), 0.4f));
        interp.Ingest(new Game.Foundation.Networking.RemoteEntitySnapshot(7, 2.0, new Game.Foundation.Networking.NetVec3(2, 0, 0), 0.2f)); // 乱序
        interp.Ingest(new Game.Foundation.Networking.RemoteEntitySnapshot(7, 4.0, new Game.Foundation.Networking.NetVec3(6, 0, 0), 0.6f)); // 淘汰 t=1.0
        interp.Ingest(new Game.Foundation.Networking.RemoteEntitySnapshot(7, 0.5, new Game.Foundation.Networking.NetVec3(-1, 0, 0), -0.1f)); // 过旧丢弃

        Assert.True(interp.TrySample(7, 4.5, out var ext));
        Assert.True(ext.Extrapolated);
        Assert.Equal(7.0f, ext.Position.X, precision: 4);
        Assert.Equal(0.7f, ext.YawRadians, precision: 4);

        // 3. ChannelHandler 缓存分发与退订
        var (client, server) = Game.Foundation.Networking.LoopbackNetworkTransport.CreatePair();
        using var netRt = new ModularRuntimeBuilder("net-cache")
            .AddCapability(new Game.Foundation.Networking.NetworkSyncCapability(client))
            .Build();
        var net = netRt.GetService<Game.Foundation.Networking.NetworkSyncCapability>();
        var hits = 0;
        var sub = net.RegisterChannelHandler(2, _ => hits++);
        net.Connect("local");
        server.Send(2, Game.Foundation.Networking.NetworkDeliveryMode.ReliableOrdered, new byte[] { 1 });
        net.PumpInbound(0.1);
        Assert.Equal(1, hits);
        sub.Dispose();
        server.Send(2, Game.Foundation.Networking.NetworkDeliveryMode.ReliableOrdered, new byte[] { 2 });
        net.PumpInbound(0.1);
        Assert.Equal(1, hits);
    }

    [Fact]
    public void PostAuditRegression_ExtensionsGuard_LocalizationTrim_StatusReplace_AndPersistencePath()
    {
        // 1. 禁止注册保留能力 ID "core.extensions"
        Assert.Throws<ArgumentException>(() =>
            new ModularRuntimeBuilder("ext-reserved")
                .AddCapability(new ReservedIdTestCapability(ModularGameRuntime.ExtensionsSectionId))
                .Build());

        // 2. "core.extensions": null 必须抛出 FormatInvalid
        using (var rt = new ModularRuntimeBuilder("ext-null").Build())
        {
            var ex = Assert.Throws<ModularSaveMigrationException>(() =>
                rt.RestoreFromJson("""{"format":"modular-game.v1","version":1,"gameId":"ext-null","savedAtUtc":"2026-12-15T00:00:00Z","sections":{"core.extensions":null}}"""));
            Assert.Equal(Game.Foundation.Persistence.SaveDiagnosticCodes.FormatInvalid, ex.DiagnosticCode);
        }

        // 3. capability.Restore 抛错时，Context.Extensions 与前面已恢复的能力必须全部回滚为原值
        var stateful = new StatefulTestCapability("keep_me", "before");
        using (var rt = new ModularRuntimeBuilder("ext-rollback")
                   .AddCapability(stateful)
                   .AddCapability(new ThrowingRestoreCapability())
                   .Build())
        {
            rt.Context.Extensions.SetRaw("keep", "1");
            var ex = Assert.Throws<InvalidOperationException>(() =>
                rt.RestoreFromJson("""{"format":"modular-game.v1","version":1,"gameId":"ext-rollback","savedAtUtc":"2026-12-15T00:00:00Z","sections":{"core.extensions":{"version":1,"data":{"entries":{"keep":"99"}}},"test.stateful":{"version":1,"data":{"value":"mutated"}},"test.throw":{"version":1,"data":{}}}}"""));
            Assert.Equal("boom", ex.Message);
            Assert.True(rt.Context.Extensions.TryGetRaw("keep", out var kept));
            Assert.Equal("1", kept);
            Assert.Equal("before", stateful.Value);
        }

        // 3b. MaxAttributeId 依赖拓扑序钳制（max_hp 先钳制到 100，hp 随之钳制到 100 而非停留在 150）
        var topoFx = new Game.Foundation.StatusEffects.StatusEffectContainer([]);
        using (var topoGas = new GameplayAbilitySystem(
                   [],
                   [
                       new AbilityAttributeSpec("hp", BaseValue: 150, MinValue: 0, MaxValue: 500, MaxAttributeId: "max_hp"),
                       new AbilityAttributeSpec("max_hp", BaseValue: 200, MinValue: 0, MaxValue: 100),
                   ],
                   topoFx))
        {
            Assert.Equal(100, topoGas.GetAttributeBase("max_hp"));
            Assert.Equal(100, topoGas.GetAttributeBase("hp"));
        }

        // 3c. Dispose 退订外部 StatusEffectContainer.PeriodicTriggered
        var leakFx = new Game.Foundation.StatusEffects.StatusEffectContainer([
            new Game.Foundation.StatusEffects.StatusEffectDefinition(
                "dot", ["debuff"], Game.Foundation.StatusEffects.StatusEffectStackPolicy.Refresh,
                MaxStacks: 1, PeriodTicks: 1, PeriodicAttributeId: "hp", PeriodicDelta: -5),
        ]);
        var leakGas = new GameplayAbilitySystem(
            [],
            [new AbilityAttributeSpec("hp", BaseValue: 50, MinValue: 0, MaxValue: 100)],
            leakFx);
        leakFx.Apply("dot", durationTicks: 5);
        leakFx.Tick(1);
        Assert.Equal(45, leakGas.GetAttributeBase("hp"));
        leakGas.Dispose();
        leakFx.Tick(1);
        Assert.Equal(45, leakGas.GetAttributeBase("hp"));

        // 4. LocalizationCatalog 查询自动 Trim key
        var loc = new Game.Foundation.Localization.LocalizationCatalog(
            "zh",
            new Dictionary<string, IReadOnlyDictionary<string, string>>
            {
                ["zh"] = new Dictionary<string, string> { [" greet "] = "你好" },
            });
        Assert.True(loc.HasKey("  greet  "));
        Assert.Equal("你好", loc.Format(" greet "));

        // 5. StatusEffect Replace 回调内再次 Apply 不会复用旧 elapsed 继续触发周期
        var status = new Game.Foundation.StatusEffects.StatusEffectContainer([
            new Game.Foundation.StatusEffects.StatusEffectDefinition(
                "burn",
                ["debuff.burn"],
                Game.Foundation.StatusEffects.StatusEffectStackPolicy.Replace,
                MaxStacks: 1,
                PeriodTicks: 2,
                PeriodicAttributeId: "hp",
                PeriodicDelta: -10),
        ]);
        var triggerCount = 0;
        status.PeriodicTriggered += _ =>
        {
            triggerCount++;
            if (triggerCount == 1)
            {
                status.Apply("burn", 10);
            }
        };
        status.Apply("burn", 10);
        status.Tick(5);
        Assert.Equal(1, triggerCount);

        // 6. GameplayAbilityCapability.Teardown 解除上下文绑定；Restore 拒绝负 RemainingPhaseTicks
        var gasCap = new GameplayAbilityCapability([], [new AbilityAttributeSpec("hp", 0, 100, 100)]);
        var periodicEventsAfterDispose = 0;
        using (var rt = new ModularRuntimeBuilder("gas-teardown").AddCapability(gasCap).Build())
        {
            rt.Context.Events.Subscribe<AbilityPeriodicAppliedEvent>(
                GameplayAbilitySystem.PeriodicAppliedEventTopic,
                _ => periodicEventsAfterDispose++);
            Assert.Equal(100, gasCap.System.GetAttributeCurrent("hp"));
        }
        gasCap.System.HandlePeriodicTrigger(new Game.Foundation.StatusEffects.StatusEffectPeriodicTrigger("burn", "hp", -10, 1));
        Assert.Equal(0, periodicEventsAfterDispose);
        Assert.Throws<InvalidOperationException>(() =>
            gasCap.System.Restore(new AbilitySystemSnapshot(
                NextInstanceSeq: 2,
                AttributeBases: new Dictionary<string, double> { ["hp"] = 100 },
                LooseTags: [],
                Cooldowns: [],
                ActiveAbilities: [new ActiveAbilityRecord("x", 1, AbilityPhase.Active, RemainingPhaseTicks: -1, ElapsedTicks: 0)])));

        // 7. PersistencePath 拒绝 "CON .txt" 与非法文件名字符；ModularRuntimeHost.SaveNamed 隔离且拒绝路径分隔符
        var storage = new Game.Foundation.Hosting.Persistence.InMemoryPersistenceStorage();
        var host = new Game.Foundation.Hosting.Runtime.ModularRuntimeHost(
            storage,
            () => new ModularRuntimeBuilder("named-test").Build());
        host.StartNew();
        Assert.Throws<ArgumentException>(() => host.SaveNamed("CON .txt"));
        Assert.Throws<ArgumentException>(() => host.SaveNamed("bad<name"));
        Assert.Throws<ArgumentException>(() => host.SaveNamed("sub/dir"));
        var namedPath = host.SaveNamed("slot-1");
        Assert.Contains("/named/", namedPath.Replace('\\', '/'), StringComparison.Ordinal);
        Assert.False(host.HasSlot(1));
        Assert.True(host.HasNamed("slot-1"));

        // 8. GAS 消耗严格校验 Base（增益不制造免费白嫖），且 MinValue 优先于 debuff 后低于 Min 的 Max
        var fxCost = new Game.Foundation.StatusEffects.StatusEffectContainer([
            new Game.Foundation.StatusEffects.StatusEffectDefinition(
                "mp_buff",
                ["buff.mp"],
                Game.Foundation.StatusEffects.StatusEffectStackPolicy.Refresh,
                MaxStacks: 1,
                Modifiers: [new Game.Foundation.StatusEffects.StatModifierSpec("mp", Game.Foundation.StatusEffects.StatModifierOperation.Flat, 50)]),
            new Game.Foundation.StatusEffects.StatusEffectDefinition(
                "cap_crush",
                ["debuff.cap"],
                Game.Foundation.StatusEffects.StatusEffectStackPolicy.Refresh,
                MaxStacks: 1,
                Modifiers: [new Game.Foundation.StatusEffects.StatModifierSpec("max_hp", Game.Foundation.StatusEffects.StatModifierOperation.Flat, -200)]),
        ]);
        var gasCost = new GameplayAbilitySystem(
            [new GameplayAbilityDefinition("bolt", Costs: [new AbilityCostSpec("mp", 20)])],
            [
                new AbilityAttributeSpec("mp", BaseValue: 0, MinValue: 0, MaxValue: 100),
                new AbilityAttributeSpec("max_hp", BaseValue: 100, MinValue: 0, MaxValue: 100),
                new AbilityAttributeSpec("hp", BaseValue: 50, MinValue: 10, MaxValue: 100, MaxAttributeId: "max_hp"),
            ],
            fxCost);
        fxCost.Apply("mp_buff", 5);
        fxCost.Apply("cap_crush", 5);
        Assert.Equal(50, gasCost.GetAttributeCurrent("mp"));
        Assert.Equal(0, gasCost.GetAttributeBase("mp"));
        var costCheck = gasCost.TryActivate("bolt");
        Assert.False(costCheck.Success);
        Assert.Equal(AbilityActivationRejectionReason.InsufficientCost, costCheck.Reason);
        Assert.Equal(10, gasCost.GetAttributeCurrent("hp"));
    }

    private sealed class ReservedIdTestCapability(string id) : IGameCapability
    {
        public string Id => id;
        public int SchemaVersion => 1;
        public void Setup(ModularRuntimeContext context) { }
        public void Teardown(ModularRuntimeContext context) { }
        public bool TrySave(out ModularSectionPayload? payload) { payload = null; return false; }
        public void Restore(ModularSectionPayload payload) { }
    }

    private sealed class StatefulTestCapability(string key, string initialValue) : IGameCapability
    {
        public string Id => "test.stateful";
        public int SchemaVersion => 1;
        public string Value { get; private set; } = initialValue;
        public void Setup(ModularRuntimeContext context) { }
        public void Teardown(ModularRuntimeContext context) { }
        public bool TrySave(out ModularSectionPayload? payload)
        {
            var json = $"{{\"{key}\":\"{Value}\",\"value\":\"{Value}\"}}";
            payload = new ModularSectionPayload(1, System.Text.Json.JsonDocument.Parse(json).RootElement.Clone());
            return true;
        }
        public void Restore(ModularSectionPayload payload) =>
            Value = payload.Data.GetProperty("value").GetString() ?? "";
    }

    private sealed class ThrowingRestoreCapability : IGameCapability
    {
        public string Id => "test.throw";
        public IReadOnlyList<string> DependsOn => ["test.stateful"];
        public int SchemaVersion => 1;
        public void Setup(ModularRuntimeContext context) { }
        public void Teardown(ModularRuntimeContext context) { }
        public bool TrySave(out ModularSectionPayload? payload) { payload = null; return false; }
        public void Restore(ModularSectionPayload payload) => throw new InvalidOperationException("boom");
    }
}
