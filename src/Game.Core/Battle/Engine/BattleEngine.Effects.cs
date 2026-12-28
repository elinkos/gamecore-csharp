using Game.Core.Affix;
using Game.Foundation.Abstractions;
using Game.Core.Cultivation;
using Game.Core.Definitions;
using Game.Core.Items;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Model.Skills;
using Game.Core;

namespace Game.Core.Battle;

public sealed partial class BattleEngine
{
    private readonly record struct BattleSkillHitResolution(bool IsHitConfirmed, int Damage, bool SuppressHitEffects);

    private readonly record struct BattleSkillHitCheck(bool IsCancelled, bool SuppressHitEffects);

    private BattleSkillHitResolution ApplySkillDamage(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        SkillInstance skill,
        double damageMultiplierOverride = 1d,
        int chainDepth = 0,
        string? detailOverride = null)
    {
        var hitCheck = ResolveSkillHit(state, source, target, skill);
        if (hitCheck.IsCancelled)
        {
            AddEvent(state, new BattleEvent(
                BattleEventKind.Damaged,
                target.Id,
                Detail: detailOverride ?? source.Id,
                Damage: new BattleDamageEvent(0, SourceUnitId: source.Id)));
            return new BattleSkillHitResolution(false, 0, hitCheck.SuppressHitEffects);
        }

        var damageCalculation = _damageCalculator.CreateSkillDamageContext(new BattleDamageContext(source, target, skill));
        ConfigureDamageCalculationHooks(state, source, target, skill, damageCalculation);
        var result = _damageCalculator.CalculateSkillDamage(damageCalculation, GetRandom(state));
        var chainMultiplier = double.IsFinite(damageMultiplierOverride)
            ? Math.Max(0d, damageMultiplierOverride)
            : 0d;
        var damageMultiplier = BattleDamageRules.GetSkillDamageMultiplier(source, target) * chainMultiplier;
        var resolvedDamageAmount = (int)Math.Floor(result.Amount * damageMultiplier);
        var hookContext = TriggerHooks(state, HookTiming.OnDamageTaken, target, context =>
        {
            context.Source = source;
            context.Target = target;
            context.Skill = skill;
            context.DamageAmount = resolvedDamageAmount;
        });
        var damage = ApplyDamage(
            state,
            source,
            target,
            Math.Max(0, hookContext.DamageAmount ?? resolvedDamageAmount),
            detailOverride ?? source.Id,
            result.IsCritical,
            skill: skill);
        TryTriggerReactionAfterDamageTaken(state, source, target, skill, damage);
        TryTriggerChains(
            state,
            BattleChainTimings.AfterDamageTaken,
            source,
            target,
            [target],
            skill,
            damage,
            chainDepth);
        return new BattleSkillHitResolution(true, damage, hitCheck.SuppressHitEffects || hookContext.SuppressHitEffects);
    }

    private void TryTriggerReactionAfterDamageTaken(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        SkillInstance skill,
        int damage)
    {
        if (damage <= 0 ||
            !source.IsAlive ||
            !target.IsAlive ||
            !state.AreEnemies(source, target) ||
            string.IsNullOrWhiteSpace(target.SelectedReactionId))
        {
            return;
        }

        var reactionId = target.SelectedReactionId;
        if (!_reactionsById.TryGetValue(reactionId, out var reaction))
        {
            return;
        }

        if (!string.Equals(
                BattleReactionTimings.Normalize(reaction.Timing),
                BattleReactionTimings.AfterDamageTaken,
                StringComparison.Ordinal))
        {
            return;
        }

        if (reaction.RequiredTeam is { } requiredTeam && target.Team != requiredTeam)
        {
            return;
        }

        if (reaction.MaxDistance is { } maxDistance &&
            state.Grid.Topology.GetDistance(target.Position, source.Position) > maxDistance)
        {
            return;
        }

        if (reaction.MaxTriggersPerBattle >= 0 &&
            target.GetReactionTriggerCount(reaction.Id) >= reaction.MaxTriggersPerBattle)
        {
            return;
        }

        if (!Probability.RollPercentage(GetRandom(state), reaction.Chance))
        {
            return;
        }

        target.RegisterReactionTrigger(reaction.Id);
        AddEvent(state, new BattleEvent(
            BattleEventKind.ReactionTriggered,
            target.Id,
            Detail: reaction.Id));
        ApplyUnitTargetedBattleEffects(
            state,
            target,
            [source],
            reaction.Effects,
            $"reaction:{reaction.Id}");

        if (reaction.ClearSelectionOnTrigger)
        {
            target.SelectReaction(null);
        }
    }

    private BattleSkillHitCheck ResolveSkillHit(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        SkillInstance skill)
    {
        var hitState = BattleHitState.Hit;
        var suppressHitEffects = false;

        if (Probability.RollChance(GetRandom(state), target.GetStat(StatType.Evasion)))
        {
            hitState = BattleHitState.Miss;
            suppressHitEffects = true;
        }

        void Configure(BattleHookContext context)
        {
            context.Source = source;
            context.Target = target;
            context.Skill = skill;
            context.HitState = hitState;
            context.SuppressHitEffects = suppressHitEffects;
        }

        void Apply(BattleHookContext context)
        {
            hitState = context.HitState;
            suppressHitEffects = context.SuppressHitEffects;
        }

        Apply(TriggerHooks(state, HookTiming.BeforeHitResolved, target, Configure));
        if (!string.Equals(source.Id, target.Id, StringComparison.Ordinal))
        {
            Apply(TriggerHooks(
                state,
                HookTiming.BeforeHitResolved,
                source,
                Configure,
                hookFilter: static hook => hook.Conditions
                    .OfType<ContextHitStateBattleHookConditionDefinition>()
                    .Any(condition => condition.State == BattleHitState.Miss)));
            Apply(TriggerHooks(
                state,
                HookTiming.BeforeHitResolved,
                source,
                Configure,
                hookFilter: static hook => !hook.Conditions
                    .OfType<ContextHitStateBattleHookConditionDefinition>()
                    .Any()));
        }

        if (hitState == BattleHitState.Miss && Probability.RollChance(GetRandom(state), source.GetStat(StatType.Accuracy)))
        {
            hitState = BattleHitState.Hit;
            suppressHitEffects = false;
        }

        return new BattleSkillHitCheck(hitState == BattleHitState.Miss, suppressHitEffects);
    }

    private void ConfigureDamageCalculationHooks(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        SkillInstance skill,
        BattleDamageCalculationContext damageCalculation)
    {
        void Configure(BattleHookContext context)
        {
            context.Source = source;
            context.Target = target;
            context.Skill = skill;
            context.DamageCalculation = damageCalculation;
        }

        TriggerHooks(state, HookTiming.BeforeDamageCalculation, source, Configure);
        if (!string.Equals(source.Id, target.Id, StringComparison.Ordinal))
        {
            TriggerHooks(state, HookTiming.BeforeDamageCalculation, target, Configure);
        }

        // 境界压制 + 路线克制：在钩子之后注入全局修正
        if (_cultivationRepo is not null)
        {
            ApplyCultivationDamageEffects(source, target, damageCalculation);
        }
    }

    /// <summary>
    /// 应用修炼相关的战斗修正：境界压制 + 路线克制加成。
    /// 境界压制 — 高境界角色对低境界造成额外伤害（每层差 +5%，最多 +20%）
    /// 路线克制 — 克制链路触发额外伤害加成（50%~100% × 境界系数）
    /// </summary>
    private void ApplyCultivationDamageEffects(
        BattleUnit source,
        BattleUnit target,
        BattleDamageCalculationContext damageCalculation)
    {
        // 攻击者最高境界
        var sourceRealmOrder = CultivationBattleHookInjector.GetHighestRealmOrder(
            source.Character.CultivationStates, _cultivationRepo!);
        var targetRealmOrder = CultivationBattleHookInjector.GetHighestRealmOrder(
            target.Character.CultivationStates, _cultivationRepo!);

        // 境界压制：高境界 > 低境界 → 额外伤害（More 乘算）
        if (sourceRealmOrder > 0 && sourceRealmOrder > targetRealmOrder)
        {
            var suppressMult = CultivationBattleHookInjector
                .CalculateRealmSuppressionMultiplier(sourceRealmOrder, targetRealmOrder);
            damageCalculation.AddModifier(
                BattleDamageContextField.FinalDamage,
                ModifierOp.More,
                suppressMult - 1.0);
        }

        // 路线克制：使用双方最高境界的路线判定
        var sourcePath = CultivationBattleHookInjector.GetPrimaryPath(
            source.Character.CultivationStates, _cultivationRepo!);
        var targetPath = CultivationBattleHookInjector.GetPrimaryPath(
            target.Character.CultivationStates, _cultivationRepo!);

        if (sourcePath is not null && targetPath is not null)
        {
            var counterMult = CultivationBattleHookInjector
                .CalculatePathCounterMultiplier(sourcePath, targetPath, _cultivationRepo!, sourceRealmOrder);
            if (counterMult > 1.0)
            {
                damageCalculation.AddModifier(
                    BattleDamageContextField.FinalDamage,
                    ModifierOp.More,
                    counterMult - 1.0);
            }
        }
    }

    private void ApplySkillBuffs(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        IReadOnlyList<SkillBuffDefinition> buffs)
    {
        foreach (var buff in buffs)
        {
            if (!Probability.RollPercentage(GetRandom(state), buff.Chance))
            {
                continue;
            }

            var buffTarget = buff.Buff.IsDebuff ? target : source;
            ApplyBattleBuff(state, source, buffTarget, buff.Buff, buff.Level, buff.Duration, buff.Id);
        }
    }

    private bool ApplyBattleBuff(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        BuffDefinition buffDefinition,
        int level,
        int duration,
        string detail)
    {
        var instance = new BattleBuffInstance(
            buffDefinition,
            level,
            duration,
            source.Id,
            state.ActionSerial);
        var hookContext = TriggerHooks(state, HookTiming.BeforeBuffApplied, source, context =>
        {
            context.Source = source;
            context.Target = target;
            context.Buff = instance;
        });
        if (hookContext.Cancel)
        {
            return false;
        }

        var application = target.ApplyBuff(instance);
        if (application.ReplacedBuffs.Count > 0)
        {
            EmitBuffRemovedEvents(state, source, target, application.ReplacedBuffs, $"replace:{detail}");
        }
        var activeBuff = application.ActiveBuff;
        var applicationDetail = application.IsStacked
            ? $"{detail}:stack:{activeBuff.StackCount}"
            : application.IsRefreshed
                ? $"{detail}:refresh"
                : detail;
        AddEvent(state, new BattleEvent(BattleEventKind.BuffApplied, target.Id, Detail: applicationDetail));
        TriggerHooks(state, HookTiming.OnBuffApplied, target, context =>
        {
            context.Source = source;
            context.Target = target;
            context.Buff = activeBuff;
        });
        return true;
    }

    internal bool ApplyHookBuffEffect(
        BattleHookContext context,
        BattleUnit target,
        ApplyBuffBattleEffectDefinition effect)
    {
        var source = context.Source ?? context.Unit;
        var buffDefinition = effect.Buff ?? _buffResolver(effect.BuffId);
        return ApplyBattleBuff(
            context.State,
            source,
            target,
            buffDefinition,
            effect.Level,
            effect.Duration,
            $"{context.Timing}:{effect.BuffId}");
    }

    internal IReadOnlyList<BattleBuffInstance> RemoveHookBuffById(
        BattleHookContext context,
        BattleUnit target,
        string buffId,
        string? detailPrefix)
    {
        var source = context.Source ?? context.Unit;
        return RemoveBattleBuffs(
            context.State,
            source,
            target,
            buff => string.Equals(buff.Definition.Id, buffId, StringComparison.Ordinal),
            detailPrefix);
    }

    internal IReadOnlyList<BattleBuffInstance> RemoveHookNegativeBuffs(
        BattleHookContext context,
        BattleUnit target,
        string? detailPrefix)
    {
        var source = context.Source ?? context.Unit;
        return RemoveBattleBuffs(
            context.State,
            source,
            target,
            buff => buff.Definition.IsDebuff,
            detailPrefix);
    }

    internal IReadOnlyList<BattleBuffInstance> RemoveHookPositiveBuffs(
        BattleHookContext context,
        BattleUnit target,
        string? detailPrefix)
    {
        var source = context.Source ?? context.Unit;
        return RemoveBattleBuffs(
            context.State,
            source,
            target,
            buff => !buff.Definition.IsDebuff,
            detailPrefix);
    }

    private void ApplySpecialSkillEffects(
        BattleState state,
        BattleUnit source,
        IReadOnlyList<BattleUnit> targets,
        IReadOnlyList<BattleEffectDefinition>? effects)
    {
        ApplyUnitTargetedBattleEffects(state, source, targets, effects, "special_skill");
    }

    private void ApplyBattleObjectEffects(
        BattleState state,
        BattleUnit source,
        BattleObject battleObject)
    {
        ApplyUnitTargetedBattleEffects(
            state,
            source,
            [source],
            battleObject.Effects,
            $"battle_object:{battleObject.Id}");
    }

    private void ApplyBattleFieldTriggers(
        BattleState state,
        BattleUnit source,
        string timing,
        GridPosition position)
    {
        foreach (var trigger in state.GetMatchingTriggers(source, timing, position))
        {
            var detailPrefix = $"battle_trigger:{trigger.Id}";
            ApplyUnitTargetedBattleEffects(
                state,
                source,
                [source],
                trigger.Effects,
                detailPrefix);
            trigger.Consume();
            AddEvent(state, new BattleEvent(
                BattleEventKind.BattleFieldTriggered,
                source.Id,
                Detail: trigger.Id));
            if (!source.IsAlive)
            {
                // 致死触发器后停止同位置后续触发器：死者不再触发/消耗后续机关
                // （与 MoveTo 步进中断对齐）。
                break;
            }
        }
    }

    private void ApplyUnitTargetedBattleEffects(
        BattleState state,
        BattleUnit source,
        IReadOnlyList<BattleUnit> targets,
        IReadOnlyList<BattleEffectDefinition>? effects,
        string detailPrefix)
    {
        if (effects is null || effects.Count == 0)
        {
            return;
        }

        foreach (var effect in effects)
        {
            foreach (var target in SelectBattleEffectTargets(state, source, targets, effect))
            {
                ApplyUnitTargetedBattleEffect(state, source, target, effect, detailPrefix);
            }
        }
    }

    private void ApplyUnitTargetedBattleEffect(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        BattleEffectDefinition effect,
        string detailPrefix)
    {
        switch (effect)
        {
            case RemoveBuffBattleEffectDefinition removeBuff:
                RemoveBattleBuffs(
                    state,
                    source,
                    target,
                    buff => string.Equals(buff.Definition.Id, removeBuff.BuffId, StringComparison.Ordinal),
                    detailPrefix);
                break;
            case RemoveNegativeBuffsBattleEffectDefinition:
                RemoveBattleBuffs(state, source, target, buff => buff.Definition.IsDebuff, detailPrefix);
                break;
            case RemovePositiveBuffsBattleEffectDefinition:
                RemoveBattleBuffs(state, source, target, buff => !buff.Definition.IsDebuff, detailPrefix);
                break;
            case AddRageBattleEffectDefinition rage:
                ChangeRage(state, source, target, rage.Value, detailPrefix);
                break;
            case SetRageBattleEffectDefinition rage:
                SetRage(state, source, target, rage.Value, $"{detailPrefix}:set");
                break;
            case SetActionGaugeBattleEffectDefinition gauge:
                if (target.IsAlive)
                {
                    target.SetActionGauge(gauge.Value);
                }

                break;
            case AddHpBattleEffectDefinition hp:
            {
                ApplyHealing(state, source, target, hp.Value, detailPrefix);
                break;
            }
            case AddMpBattleEffectDefinition mp:
                ChangeMp(state, source, target, mp.Value, detailPrefix);
                break;
            case DamageBattleEffectDefinition damage:
            {
                ApplyDamage(state, source, target, damage.Value, detailPrefix);
                break;
            }
            case ApplyBuffBattleEffectDefinition addBuff:
            {
                var buffDefinition = addBuff.Buff ?? _buffResolver(addBuff.BuffId);
                if (!Probability.RollPercentage(GetRandom(state), addBuff.Chance))
                {
                    break;
                }

                ApplyBattleBuff(
                    state,
                    source,
                    target,
                    buffDefinition,
                    addBuff.Level,
                    addBuff.Duration,
                    addBuff.BuffId);
                break;
            }
            default:
                throw new NotSupportedException($"Unsupported unit-targeted battle effect '{effect.GetType().Name}'.");
        }
    }

    private static IReadOnlyList<BattleUnit> SelectBattleEffectTargets(
        BattleState state,
        BattleUnit source,
        IReadOnlyList<BattleUnit> impactedTargets,
        BattleEffectDefinition effect) =>
        effect switch
        {
            ApplyBuffBattleEffectDefinition applyBuff => SelectBattleEffectTargets(state, source, impactedTargets, applyBuff.Target),
            RemoveBuffBattleEffectDefinition removeBuff => SelectBattleEffectTargets(state, source, impactedTargets, removeBuff.Target),
            RemoveNegativeBuffsBattleEffectDefinition removeNegativeBuffs => SelectBattleEffectTargets(state, source, impactedTargets, removeNegativeBuffs.Target),
            RemovePositiveBuffsBattleEffectDefinition removePositiveBuffs => SelectBattleEffectTargets(state, source, impactedTargets, removePositiveBuffs.Target),
            AddRageBattleEffectDefinition addRage => SelectBattleEffectTargets(state, source, impactedTargets, addRage.Target),
            SetRageBattleEffectDefinition setRage => SelectBattleEffectTargets(state, source, impactedTargets, setRage.Target),
            SetActionGaugeBattleEffectDefinition setActionGauge => SelectBattleEffectTargets(state, source, impactedTargets, setActionGauge.Target),
            AddHpBattleEffectDefinition addHp => SelectBattleEffectTargets(state, source, impactedTargets, addHp.Target),
            AddMpBattleEffectDefinition addMp => SelectBattleEffectTargets(state, source, impactedTargets, addMp.Target),
            DamageBattleEffectDefinition damage => SelectBattleEffectTargets(state, source, impactedTargets, damage.Target),
            _ => throw new NotSupportedException($"Unsupported unit-targeted battle effect '{effect.GetType().Name}'.")
        };

    private static IReadOnlyList<BattleUnit> SelectBattleEffectTargets(
        BattleState state,
        BattleUnit source,
        IReadOnlyList<BattleUnit> impactedTargets,
        BattleTargetSelectorDefinition selector) =>
        selector switch
        {
            SelfBattleTargetSelectorDefinition => [source],
            SourceBattleTargetSelectorDefinition => [source],
            TargetBattleTargetSelectorDefinition => impactedTargets,
            AllAlliesBattleTargetSelectorDefinition allAllies => state.GetLivingUnits()
                .Where(unit => unit.Team == source.Team)
                .Where(unit => allAllies.IncludeSelf || !string.Equals(unit.Id, source.Id, StringComparison.Ordinal))
                .ToList(),
            AllEnemiesBattleTargetSelectorDefinition => state.GetLivingUnits()
                .Where(unit => unit.Team != source.Team)
                .ToList(),
            NearbyAlliesBattleTargetSelectorDefinition nearbyAllies => state.GetLivingUnits()
                .Where(unit => unit.Team == source.Team)
                .Where(unit => nearbyAllies.IncludeSelf || !string.Equals(unit.Id, source.Id, StringComparison.Ordinal))
                .Where(unit => state.Grid.Topology.GetDistance(unit.Position, source.Position) <= nearbyAllies.Radius)
                .ToList(),
            _ => throw new NotSupportedException($"Unsupported battle target selector '{selector.GetType().Name}'.")
        };

    private IReadOnlyList<BattleBuffInstance> RemoveBattleBuffs(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        Func<BattleBuffInstance, bool> predicate,
        string? detailPrefix = null)
    {
        var removedBuffs = target.RemoveBuffs(predicate);
        EmitBuffRemovedEvents(state, source, target, removedBuffs, detailPrefix);
        return removedBuffs;
    }

    private void EmitBuffRemovedEvents(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        IReadOnlyList<BattleBuffInstance> removedBuffs,
        string? detailPrefix = null)
    {
        foreach (var removedBuff in removedBuffs)
        {
            var detail = string.IsNullOrWhiteSpace(detailPrefix)
                ? removedBuff.Definition.Id
                : $"{detailPrefix}:{removedBuff.Definition.Id}";
            AddEvent(state, new BattleEvent(BattleEventKind.BuffRemoved, target.Id, Detail: detail));
            TriggerHooks(state, HookTiming.OnBuffRemoved, target, context =>
            {
                context.Source = source;
                context.Target = target;
                context.Buff = removedBuff;
            });
        }
    }

    private sealed class BattleItemUseEffectContext : IItemUseEffectContext, IItemUsePercentEffectContext
    {
        private readonly BattleEngine _engine;
        private readonly BattleState _state;
        private readonly BattleUnit _source;
        private readonly BattleUnit _target;

        public BattleItemUseEffectContext(
            BattleEngine engine,
            BattleState state,
            BattleUnit source,
            BattleUnit target)
        {
            _engine = engine;
            _state = state;
            _source = source;
            _target = target;
        }

        public int MaxHp => _target.MaxHp;

        public int MaxMp => _target.MaxMp;

        public ItemUseEffectResult RestoreHp(int amount, bool preview)
        {
            if (amount <= 0 || _target.Hp >= _target.MaxHp)
            {
                return ItemUseEffectResult.NoChange("目标气血已满。");
            }

            if (!preview)
            {
                _engine.ApplyHealing(_state, _source, _target, amount, nameof(AddHpItemUseEffectDefinition));
            }
            return ItemUseEffectResult.Applied();
        }

        public ItemUseEffectResult RestoreMp(int amount, bool preview)
        {
            if (amount <= 0 || _target.Mp >= _target.MaxMp)
            {
                return ItemUseEffectResult.NoChange("目标内力已满。");
            }

            if (!preview)
            {
                _engine.ChangeMp(_state, _source, _target, amount, nameof(AddMpItemUseEffectDefinition));
            }
            return ItemUseEffectResult.Applied();
        }

        public ItemUseEffectResult AddMaxHp(int amount, bool preview) =>
            ItemUseEffectResult.Unsupported("提升气血上限的物品不能在战斗中使用。");

        public ItemUseEffectResult AddMaxMp(int amount, bool preview) =>
            ItemUseEffectResult.Unsupported("提升内力上限的物品不能在战斗中使用。");

        public ItemUseEffectResult AddRage(int amount, bool preview)
        {
            if (amount <= 0 || _target.Rage >= BattleUnit.MaxRage)
            {
                return ItemUseEffectResult.NoChange("目标怒气已满。");
            }

            if (!preview)
            {
                _engine.ChangeRage(_state, _source, _target, amount, nameof(AddRageItemUseEffectDefinition));
            }
            return ItemUseEffectResult.Applied();
        }

        public ItemUseEffectResult AddBuff(AddBuffItemUseEffectDefinition effect, bool preview)
        {
            var definition = _engine._buffResolver(effect.BuffId);
            if (!preview)
            {
                _engine.ApplyBattleBuff(
                    _state,
                    _source,
                    _target,
                    definition,
                    effect.Level,
                    effect.Duration,
                    effect.BuffId);
            }
            return ItemUseEffectResult.Applied();
        }

        public ItemUseEffectResult Detoxify(DetoxifyItemUseEffectDefinition effect, bool preview)
        {
            var poisonBuffs = _target.Buffs
                .Where(buff => string.Equals(buff.Definition.Id, BattleContentIds.Poison, StringComparison.Ordinal))
                .ToArray();
            if (poisonBuffs.Length == 0)
            {
                return ItemUseEffectResult.NoChange("目标没有中毒。");
            }

            if (!preview)
            {
                _engine.RemoveBattleBuffs(
                    _state,
                    _source,
                    _target,
                    buff => string.Equals(buff.Definition.Id, BattleContentIds.Poison, StringComparison.Ordinal),
                    "detoxify");
            }
            return ItemUseEffectResult.Applied();
        }

        public ItemUseEffectResult ApplyCustom(ItemUseEffectDefinition effect, bool preview) =>
            ItemUseEffectResult.Unsupported($"效果 {effect.GetType().Name} 不能在战斗中使用。");
    }

    private void AdvanceBuffTimelines(BattleState state, BattleUnit unit)
    {
        foreach (var buff in unit.Buffs
                     .Where(static buff => !buff.IsExpired)
                     .Where(static buff => buff.Definition.DurationTiming == BuffDurationTimings.TimelineRound)
                     .ToArray())
        {
            if (!buff.AdvanceTimeline())
            {
                continue;
            }

            ApplyPeriodicBuffEffect(state, unit, buff);
            buff.ConsumeRound();
        }

        var expired = unit.RemoveExpiredBuffs();
        foreach (var buff in expired)
        {
            var source = state.TryGetUnit(buff.SourceUnitId) ?? unit;
            EmitBuffRemovedEvents(state, source, unit, [buff]);
        }
    }

    private void AdvanceActionEndBuffs(BattleState state, BattleUnit unit)
    {
        foreach (var buff in unit.Buffs
                     .Where(static buff => !buff.IsExpired)
                     .Where(static buff => buff.Definition.DurationTiming == BuffDurationTimings.TargetActionEnd)
                     .Where(buff => buff.AppliedAtActionSerial < state.ActionSerial)
                     .ToArray())
        {
            ApplyPeriodicBuffEffect(state, unit, buff);
            buff.ConsumeRound();
        }

        var expired = unit.RemoveExpiredBuffs();
        foreach (var buff in expired)
        {
            var source = state.TryGetUnit(buff.SourceUnitId) ?? unit;
            EmitBuffRemovedEvents(state, source, unit, [buff]);
        }
    }

    private void ApplyPeriodicBuffEffect(BattleState state, BattleUnit unit, BattleBuffInstance buff)
    {
        switch (buff.Definition.Id)
        {
            case BattleContentIds.Poison:
                ApplyPoisonTick(state, unit, buff);
                break;
            case BattleContentIds.Recovery:
                ApplyRecoveryTick(state, unit, buff);
                break;
            case BattleContentIds.InternalInjury:
                ApplyInternalInjuryTick(state, unit, buff);
                break;
            case BattleContentIds.Burn:
                ApplyBurnTick(state, unit, buff);
                break;
            case BattleContentIds.Frostbite:
                ApplyFrostbiteTick(state, unit, buff);
                break;
            case BattleContentIds.Charge:
                ApplyChargeTick(state, unit, buff);
                break;
        }
    }

    private void ApplyPoisonTick(BattleState state, BattleUnit unit, BattleBuffInstance buff)
    {
        var dingli = Math.Min(unit.GetStat(StatType.Dingli), 200d);
        var resistanceFactor = 1d - dingli / 200d * 0.5d;
        var roll = 0.5d + GetRandom(state).NextDouble() * 0.5d;
        var damage = Math.Max(1, (int)(35d * buff.EffectiveLevel * resistanceFactor * roll));
        if (unit.Hp - damage < 1)
        {
            damage = Math.Max(0, unit.Hp - 1);
        }

        if (unit.Character.HasEffectiveTalent(BattleContentIds.PoisonResistance))
        {
            damage /= 2;
        }

        if (damage <= 0)
        {
            return;
        }

        var source = state.TryGetUnit(buff.SourceUnitId) ?? unit;
        ApplyDamage(state, source, unit, damage, buff.Definition.Id, nonLethal: true);
    }

    private void ApplyRecoveryTick(BattleState state, BattleUnit unit, BattleBuffInstance buff)
    {
        var roll = 1d + GetRandom(state).NextDouble() * 0.5d;
        var amount = Math.Max(1, (int)(unit.GetStat(StatType.Gengu) / 3d * buff.EffectiveLevel * roll));
        var source = state.TryGetUnit(buff.SourceUnitId) ?? unit;
        ApplyHealing(state, source, unit, amount, buff.Definition.Id);
    }

    private void ApplyInternalInjuryTick(BattleState state, BattleUnit unit, BattleBuffInstance buff)
    {
        var baseValue = Math.Max(0d, (150d - unit.GetStat(StatType.Dingli)) / 4d);
        var roll = 1d + GetRandom(state).NextDouble() * 0.5d;
        var amount = Math.Max(1, (int)(baseValue * buff.EffectiveLevel * roll));
        var source = state.TryGetUnit(buff.SourceUnitId) ?? unit;
        ChangeMp(state, source, unit, -amount, buff.Definition.Id);
    }

    private void ApplyBurnTick(BattleState state, BattleUnit unit, BattleBuffInstance buff)
    {
        var resistMultiplier = BattleDamageCalculator.ResolveElementResistMultiplier(unit, DamageCategory.Fire);
        var roll = 0.5d + GetRandom(state).NextDouble() * 0.5d;
        var damage = Math.Max(1, (int)(unit.Hp * 0.03d * buff.EffectiveLevel * resistMultiplier * roll));
        if (unit.Hp - damage < 1)
        {
            damage = Math.Max(0, unit.Hp - 1);
        }

        if (damage <= 0)
        {
            return;
        }

        var source = state.TryGetUnit(buff.SourceUnitId) ?? unit;
        ApplyDamage(state, source, unit, damage, buff.Definition.Id, nonLethal: true);
    }

    private void ApplyFrostbiteTick(BattleState state, BattleUnit unit, BattleBuffInstance buff)
    {
        var resistMultiplier = BattleDamageCalculator.ResolveElementResistMultiplier(unit, DamageCategory.Frost);
        var roll = 0.5d + GetRandom(state).NextDouble() * 0.5d;
        var fixedDamage = 12d * buff.EffectiveLevel;
        var percentDamage = unit.MaxHp * 0.015d * buff.EffectiveLevel;
        var damage = Math.Max(1, (int)((fixedDamage + percentDamage) * resistMultiplier * roll));
        if (unit.Hp - damage < 1)
        {
            damage = Math.Max(0, unit.Hp - 1);
        }

        if (damage <= 0)
        {
            return;
        }

        var source = state.TryGetUnit(buff.SourceUnitId) ?? unit;
        ApplyDamage(state, source, unit, damage, buff.Definition.Id, nonLethal: true);
    }

    private void ApplyChargeTick(BattleState state, BattleUnit unit, BattleBuffInstance buff)
    {
        var chance = 0.15d + 0.2d * buff.EffectiveLevel;
        if (!Probability.RollChance(GetRandom(state), chance))
        {
            return;
        }

        var source = state.TryGetUnit(buff.SourceUnitId) ?? unit;
        ChangeRage(state, source, unit, 1, buff.Definition.Id);
    }

    private void TryGainRageFromAttack(BattleState state, BattleUnit unit)
    {
        ChangeRage(state, unit, unit, 2, "attack");
    }

    private void TryGainRageFromTakingDamage(BattleState state, BattleUnit source, BattleUnit target, int damage)
    {
        if (damage <= 0 || !state.AreEnemies(source, target) || !RollRageGain(state, target))
        {
            return;
        }

        ChangeRage(state, source, target, 1, "damaged");
    }

    private bool RollRageGain(BattleState state, BattleUnit unit)
    {
        var chance = 0.5d + unit.GetStat(StatType.Fuyuan) / 1000d;
        return Probability.RollChance(GetRandom(state), chance);
    }
}
