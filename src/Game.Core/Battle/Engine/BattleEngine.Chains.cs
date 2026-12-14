using Game.Core.Definitions;
using Game.Core.Model.Skills;

namespace Game.Core.Battle;

public sealed partial class BattleEngine
{
    private const int DefaultChainMaxDepth = 4;

    private sealed record BattleChainTriggerContext(
        BattleState State,
        string Timing,
        BattleUnit Source,
        BattleUnit? Target,
        IReadOnlyList<BattleUnit> Targets,
        SkillInstance? Skill,
        int Damage,
        int Depth,
        string? ParentChainId);

    private void TryTriggerChains(
        BattleState state,
        string timing,
        BattleUnit source,
        BattleUnit? target,
        IReadOnlyList<BattleUnit> targets,
        SkillInstance? skill,
        int damage,
        int depth,
        string? parentChainId = null)
    {
        if (_chainsById.Count == 0 || depth >= DefaultChainMaxDepth)
        {
            return;
        }

        var context = new BattleChainTriggerContext(
            state,
            BattleChainTimings.Normalize(timing),
            source,
            target,
            targets,
            skill,
            damage,
            depth,
            parentChainId);

        foreach (var chain in _chainsById.Values
            .Where(chain => string.Equals(BattleChainTimings.Normalize(chain.Timing), context.Timing, StringComparison.Ordinal))
            .OrderByDescending(static chain => chain.Priority)
            .ThenBy(static chain => chain.Id, StringComparer.Ordinal))
        {
            TryTriggerChain(context, chain);
        }
    }

    private void TryTriggerChain(BattleChainTriggerContext context, BattleChainRuleDefinition chain)
    {
        if (!BattleChainKinds.IsKnown(chain.Kind) ||
            !BattleChainTimings.IsKnown(chain.Timing) ||
            chain.MaxDepth >= 0 && context.Depth >= chain.MaxDepth ||
            chain.RequiredSourceTeam is { } sourceTeam && context.Source.Team != sourceTeam ||
            chain.RequiredTargetTeam is { } targetTeam && (context.Target is null || context.Target.Team != targetTeam) ||
            chain.MaxDistance is { } maxDistance &&
                context.Target is { } target &&
                context.State.Grid.Topology.GetDistance(context.Source.Position, target.Position) > maxDistance)
        {
            return;
        }

        var actors = SelectChainActors(context, chain)
            .Where(static actor => actor.IsAlive)
            .DistinctBy(static actor => actor.Id)
            .OrderBy(actor => context.State.Grid.Topology.GetDistance(actor.Position, context.Source.Position))
            .ThenBy(static actor => actor.Id, StringComparer.Ordinal)
            .ToArray();
        foreach (var actor in actors)
        {
            if (!CanTriggerChainForActor(context.State, actor, chain))
            {
                continue;
            }

            if (chain.Conditions.Any(condition => !EvaluateChainCondition(context, actor, condition)))
            {
                continue;
            }

            if (!Probability.RollPercentage(GetRandom(context.State), chain.Chance))
            {
                continue;
            }

            var selectedTargets = SelectChainTargets(context, actor, chain.Target)
                .Where(static target => target.IsAlive)
                .DistinctBy(static target => target.Id)
                .ToArray();
            if (selectedTargets.Length == 0)
            {
                continue;
            }

            actor.RegisterChainTrigger(chain.Id);
            context.State.CurrentAction?.RegisterChainTrigger(actor.Id, chain.Id);
            AddEvent(context.State, new BattleEvent(
                BattleEventKind.ChainTriggered,
                actor.Id,
                Detail: $"{chain.Kind}:{chain.Id}"));
            if (chain.SkillHit is { } skillHit)
            {
                ApplyChainSkillHits(context, chain, actor, selectedTargets, skillHit);
            }

            ApplyUnitTargetedBattleEffects(
                context.State,
                actor,
                selectedTargets,
                chain.Effects,
                $"chain:{chain.Id}");
        }
    }

    private static bool CanTriggerChainForActor(BattleState state, BattleUnit actor, BattleChainRuleDefinition chain)
    {
        if (chain.MaxTriggersPerBattle >= 0 &&
            actor.GetChainTriggerCount(chain.Id) >= chain.MaxTriggersPerBattle)
        {
            return false;
        }

        if (chain.MaxTriggersPerAction < 0)
        {
            return true;
        }

        return (state.CurrentAction?.GetChainTriggerCount(actor.Id, chain.Id) ?? 0) < chain.MaxTriggersPerAction;
    }

    private IReadOnlyList<BattleUnit> SelectChainActors(
        BattleChainTriggerContext context,
        BattleChainRuleDefinition chain) =>
        chain.Actor switch
        {
            SourceBattleChainActorSelectorDefinition => [context.Source],
            TargetBattleChainActorSelectorDefinition => context.Target is null ? [] : [context.Target],
            NearbyAlliesOfSourceBattleChainActorSelectorDefinition nearby =>
                SelectNearbyAllies(context.State, context.Source, context.Source, nearby.Radius, nearby.IncludeSource),
            NearbyAlliesOfTargetBattleChainActorSelectorDefinition nearby when context.Target is { } target =>
                SelectNearbyAllies(context.State, target, target, nearby.Radius, nearby.IncludeTarget),
            NearbyAlliesOfTargetBattleChainActorSelectorDefinition => [],
            CharacterBattleChainActorSelectorDefinition character => SelectCharacterChainActors(context, character),
            _ => throw new NotSupportedException($"Unsupported battle chain actor selector '{chain.Actor.GetType().Name}'.")
        };

    private static IReadOnlyList<BattleUnit> SelectNearbyAllies(
        BattleState state,
        BattleUnit anchor,
        BattleUnit excluded,
        int radius,
        bool includeExcluded) =>
        state.GetLivingUnits()
            .Where(unit => unit.Team == anchor.Team)
            .Where(unit => includeExcluded || !string.Equals(unit.Id, excluded.Id, StringComparison.Ordinal))
            .Where(unit => state.Grid.Topology.GetDistance(unit.Position, anchor.Position) <= radius)
            .ToArray();

    private static IReadOnlyList<BattleUnit> SelectCharacterChainActors(
        BattleChainTriggerContext context,
        CharacterBattleChainActorSelectorDefinition selector)
    {
        var ids = selector.CharacterIds.ToHashSet(StringComparer.Ordinal);
        return context.State.GetLivingUnits()
            .Where(unit => ids.Contains(unit.Character.Id))
            .Where(unit => selector.Team is null || unit.Team == selector.Team)
            .Where(unit => selector.RadiusFromSource is null ||
                           context.State.Grid.Topology.GetDistance(unit.Position, context.Source.Position) <= selector.RadiusFromSource)
            .Where(unit => selector.RadiusFromTarget is null ||
                           context.Target is not null &&
                           context.State.Grid.Topology.GetDistance(unit.Position, context.Target.Position) <= selector.RadiusFromTarget)
            .ToArray();
    }

    private static IReadOnlyList<BattleUnit> SelectChainTargets(
        BattleChainTriggerContext context,
        BattleUnit actor,
        BattleChainTargetSelectorDefinition selector) =>
        selector switch
        {
            TriggerSourceBattleChainTargetSelectorDefinition => [context.Source],
            TriggerTargetBattleChainTargetSelectorDefinition => context.Target is null ? [] : [context.Target],
            TriggerTargetsBattleChainTargetSelectorDefinition => context.Targets,
            ActorBattleChainTargetSelectorDefinition => [actor],
            AllEnemiesOfActorBattleChainTargetSelectorDefinition => context.State.GetLivingUnits()
                .Where(unit => unit.Team != actor.Team)
                .ToArray(),
            NearbyEnemiesOfActorBattleChainTargetSelectorDefinition nearby => context.State.GetLivingUnits()
                .Where(unit => unit.Team != actor.Team)
                .Where(unit => context.State.Grid.Topology.GetDistance(unit.Position, actor.Position) <= nearby.Radius)
                .ToArray(),
            _ => throw new NotSupportedException($"Unsupported battle chain target selector '{selector.GetType().Name}'.")
        };

    private static bool EvaluateChainCondition(
        BattleChainTriggerContext context,
        BattleUnit actor,
        BattleChainConditionDefinition condition)
    {
        switch (condition)
        {
            case DamagePositiveBattleChainConditionDefinition:
                return context.Damage > 0;
            case SkillIdBattleChainConditionDefinition skillId:
                return context.Skill is not null &&
                       skillId.SkillIds.Any(id => string.Equals(id, context.Skill.Id, StringComparison.Ordinal));
            case ActorHpRatioBattleChainConditionDefinition hpRatio:
                return IsChainActorHpRatio(actor, hpRatio);
            case ActorEffectiveTalentBattleChainConditionDefinition talent:
                return talent.TalentIds.Any(actor.Character.HasEffectiveTalent);
            case ActorSelectableSkillBattleChainConditionDefinition selectableSkill:
                var skillIds = selectableSkill.SkillIds.ToHashSet(StringComparer.Ordinal);
                return BattleSkillCatalog.CollectSelectableSkills(actor)
                    .Any(skill => skillIds.Contains(skill.Id));
            default:
                throw new NotSupportedException($"Unsupported battle chain condition '{condition.GetType().Name}'.");
        }
    }

    private static bool IsChainActorHpRatio(
        BattleUnit actor,
        ActorHpRatioBattleChainConditionDefinition condition)
    {
        var ratio = actor.MaxHp <= 0 ? 0d : (double)actor.Hp / actor.MaxHp;
        if (condition.MinInclusive is { } minInclusive && ratio < minInclusive)
        {
            return false;
        }

        if (condition.MinExclusive is { } minExclusive && ratio <= minExclusive)
        {
            return false;
        }

        if (condition.MaxInclusive is { } maxInclusive && ratio > maxInclusive)
        {
            return false;
        }

        if (condition.MaxExclusive is { } maxExclusive && ratio >= maxExclusive)
        {
            return false;
        }

        return true;
    }

    private void ApplyChainSkillHits(
        BattleChainTriggerContext context,
        BattleChainRuleDefinition chain,
        BattleUnit actor,
        IReadOnlyList<BattleUnit> targets,
        BattleChainSkillHitDefinition skillHit)
    {
        var resolvedSkill = ResolveChainSkill(context, actor, skillHit);
        if (resolvedSkill is null)
        {
            return;
        }

        if (skillHit.RequireSkillAvailable &&
            !EvaluateSkillAvailabilityCore(context.State, actor, resolvedSkill).IsAvailable)
        {
            return;
        }

        if (skillHit.ConsumeResources)
        {
            var mpCost = ResolveSkillMpCostExecute(context.State, actor, resolvedSkill);
            if (actor.Mp < mpCost || actor.Rage < resolvedSkill.RageCost)
            {
                return;
            }

            if (mpCost > 0)
            {
                actor.SpendMp(mpCost);
                AddEvent(context.State, new BattleEvent(
                    BattleEventKind.ResourceChanged,
                    actor.Id,
                    Detail: $"chain:{chain.Id}",
                    Resource: new BattleResourceChange(BattleResourceKinds.Mp, -mpCost, actor.Mp, actor.Id)));
            }
            if (resolvedSkill.RageCost > 0)
            {
                actor.SpendRage(resolvedSkill.RageCost);
                AddEvent(context.State, new BattleEvent(
                    BattleEventKind.RageChanged,
                    actor.Id,
                    Detail: $"chain:{chain.Id}",
                    Resource: new BattleResourceChange(BattleResourceKinds.Rage, -resolvedSkill.RageCost, actor.Rage, actor.Id)));
            }
        }

        if (skillHit.ApplyCooldown)
        {
            resolvedSkill.CurrentCooldown = resolvedSkill.Cooldown;
        }

        var hitCount = Math.Max(1, skillHit.HitCount);
        for (var hitIndex = 0; hitIndex < hitCount; hitIndex++)
        {
            foreach (var target in targets.Where(static target => target.IsAlive).ToArray())
            {
                var hit = ApplySkillDamage(
                    context.State,
                    actor,
                    target,
                    resolvedSkill,
                    damageMultiplierOverride: skillHit.DamageMultiplier,
                    chainDepth: context.Depth + 1,
                    detailOverride: $"chain:{chain.Id}");
                if (skillHit.GainRage)
                {
                    TryGainRageFromTakingDamage(context.State, actor, target, hit.Damage);
                }

                if (hit.IsHitConfirmed && skillHit.ApplyBuffs && !hit.SuppressHitEffects)
                {
                    ApplySkillBuffs(context.State, actor, target, resolvedSkill.Buffs);
                }

                if (skillHit.TriggerNestedChains)
                {
                    TryTriggerChains(
                        context.State,
                        BattleChainTimings.AfterSkillHit,
                        actor,
                        target,
                        [target],
                        resolvedSkill,
                        hit.Damage,
                        context.Depth + 1,
                        chain.Id);
                }
            }
        }
    }

    private static SkillInstance? ResolveChainSkill(
        BattleChainTriggerContext context,
        BattleUnit actor,
        BattleChainSkillHitDefinition skillHit)
    {
        if (!string.IsNullOrWhiteSpace(skillHit.SkillId))
        {
            return BattleSkillCatalog.CollectSelectableSkills(actor)
                .FirstOrDefault(skill => string.Equals(skill.Id, skillHit.SkillId, StringComparison.Ordinal));
        }

        return context.Skill;
    }
}
