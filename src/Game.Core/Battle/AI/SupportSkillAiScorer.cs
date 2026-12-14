using Game.Core.Definitions;
using Game.Core.Model.Skills;

namespace Game.Core.Battle;

public sealed class SupportSkillAiScorer : IBattleSkillAiScorer
{
    public bool CanScore(SkillInstance skill) =>
        skill is SpecialSkillInstance || skill.Power <= 0d && skill.Buffs.Count > 0;

    public BattleSkillAiEvaluation Score(BattleSkillAiContext context)
    {
        var healing = 0;
        var control = 0;
        var support = 0;

        if (context.Skill is SpecialSkillInstance special)
        {
            foreach (var effect in special.Definition.Effects ?? [])
            {
                foreach (var target in ResolveTargets(context, effect))
                {
                    switch (effect)
                    {
                        case AddHpBattleEffectDefinition hp when !context.State.AreEnemies(context.Source, target):
                            healing += Math.Min(hp.Value, target.MaxHp - target.Hp);
                            break;
                        case AddMpBattleEffectDefinition mp when !context.State.AreEnemies(context.Source, target):
                            support += Math.Min(mp.Value, target.MaxMp - target.Mp);
                            break;
                        case AddRageBattleEffectDefinition rage when !context.State.AreEnemies(context.Source, target):
                            support += Math.Min(rage.Value, BattleUnit.MaxRage - target.Rage) * 20;
                            break;
                        case ApplyBuffBattleEffectDefinition buff:
                            if (buff.Buff.IsDebuff && context.State.AreEnemies(context.Source, target))
                            {
                                control += Math.Max(1, buff.Level);
                            }
                            else if (!buff.Buff.IsDebuff && !context.State.AreEnemies(context.Source, target))
                            {
                                support += Math.Max(1, buff.Level);
                            }
                            break;
                        case RemoveNegativeBuffsBattleEffectDefinition when
                            !context.State.AreEnemies(context.Source, target) &&
                            target.GetActiveBuffs().Any(static buff => buff.Definition.IsDebuff):
                            support += target.GetActiveBuffs().Count(static buff => buff.Definition.IsDebuff);
                            break;
                    }
                }
            }
        }

        foreach (var target in context.Targets)
        {
            foreach (var buff in context.Skill.Buffs)
            {
                if (buff.Buff.IsDebuff && context.State.AreEnemies(context.Source, target))
                {
                    control += Math.Max(1, buff.Level);
                }
                else if (!buff.Buff.IsDebuff && !context.State.AreEnemies(context.Source, target))
                {
                    support += Math.Max(1, buff.Level);
                }
            }
        }

        return new BattleSkillAiEvaluation(0, 0, 0, 0, 0, healing, control, support);
    }

    private static IReadOnlyList<BattleUnit> ResolveTargets(
        BattleSkillAiContext context,
        BattleEffectDefinition effect)
    {
        var selector = effect switch
        {
            AddHpBattleEffectDefinition hp => hp.Target,
            AddMpBattleEffectDefinition mp => mp.Target,
            AddRageBattleEffectDefinition rage => rage.Target,
            ApplyBuffBattleEffectDefinition buff => buff.Target,
            RemoveNegativeBuffsBattleEffectDefinition remove => remove.Target,
            _ => null,
        };
        return selector switch
        {
            SelfBattleTargetSelectorDefinition => [context.Source],
            SourceBattleTargetSelectorDefinition => [context.Source],
            TargetBattleTargetSelectorDefinition => context.Targets,
            AllAlliesBattleTargetSelectorDefinition allies => context.State.GetLivingUnits()
                .Where(unit => unit.Team == context.Source.Team)
                .Where(unit => allies.IncludeSelf || unit.Id != context.Source.Id)
                .ToArray(),
            AllEnemiesBattleTargetSelectorDefinition => context.State.GetLivingUnits()
                .Where(unit => unit.Team != context.Source.Team)
                .ToArray(),
            NearbyAlliesBattleTargetSelectorDefinition nearby => context.State.GetLivingUnits()
                .Where(unit => unit.Team == context.Source.Team)
                .Where(unit => nearby.IncludeSelf || unit.Id != context.Source.Id)
                .Where(unit => context.State.Grid.Topology.GetDistance(context.MoveDestination, unit.Position) <= nearby.Radius)
                .ToArray(),
            _ => [],
        };
    }
}
