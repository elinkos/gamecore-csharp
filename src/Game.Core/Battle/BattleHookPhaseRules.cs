using Game.Core.Affix;

namespace Game.Core.Battle;

public static class BattleHookPhaseRules
{
    private static readonly IReadOnlySet<HookTiming> DamageAmountTimings = new HashSet<HookTiming>
    {
        HookTiming.OnDamageTaken,
        HookTiming.BeforeDamageApply,
        HookTiming.BeforeDeath,
        HookTiming.AfterDamageApplied,
    };

    private static readonly IReadOnlySet<HookTiming> BuffContextTimings = new HashSet<HookTiming>
    {
        HookTiming.BeforeBuffApplied,
        HookTiming.OnBuffApplied,
        HookTiming.OnBuffRemoved,
    };

    public static string? GetInvalidReason(HookAffix hook)
    {
        ArgumentNullException.ThrowIfNull(hook);

        foreach (var condition in hook.Conditions)
        {
            if (condition is DamagePositiveBattleHookConditionDefinition && !DamageAmountTimings.Contains(hook.Timing))
            {
                return $"condition '{condition.GetType().Name}' requires a damage phase";
            }
            if (condition is ContextBuffIdBattleHookConditionDefinition && !BuffContextTimings.Contains(hook.Timing))
            {
                return $"condition '{condition.GetType().Name}' requires a buff lifecycle phase";
            }
            if (condition is ContextHitStateBattleHookConditionDefinition && hook.Timing != HookTiming.BeforeHitResolved)
            {
                return $"condition '{condition.GetType().Name}' requires '{HookTiming.BeforeHitResolved}'";
            }
        }

        foreach (var effect in hook.Effects)
        {
            if (effect is ModifyDamageContextBattleHookEffectDefinition && hook.Timing != HookTiming.BeforeDamageCalculation)
            {
                return $"effect '{effect.GetType().Name}' requires '{HookTiming.BeforeDamageCalculation}'";
            }
            if (effect is ModifyMpCostBattleHookEffectDefinition && hook.Timing != HookTiming.BeforeSkillCost)
            {
                return $"effect '{effect.GetType().Name}' requires '{HookTiming.BeforeSkillCost}'";
            }
            if (effect is ModifyDamageBattleHookEffectDefinition && !DamageAmountTimings.Contains(hook.Timing))
            {
                return $"effect '{effect.GetType().Name}' requires a damage phase";
            }
            if (effect is StrengthenContextBuffBattleHookEffectDefinition && hook.Timing != HookTiming.BeforeBuffApplied)
            {
                return $"effect '{effect.GetType().Name}' requires '{HookTiming.BeforeBuffApplied}'";
            }
            if (effect is CancelHitBattleHookEffectDefinition or SetHitSuccessBattleHookEffectDefinition &&
                hook.Timing != HookTiming.BeforeHitResolved)
            {
                return $"effect '{effect.GetType().Name}' requires '{HookTiming.BeforeHitResolved}'";
            }
        }

        return null;
    }

    public static void EnsureValid(HookAffix hook, string owner)
    {
        var reason = GetInvalidReason(hook);
        if (reason is not null)
        {
            throw new InvalidOperationException($"{owner} hook '{hook.Timing}' is invalid: {reason}.");
        }
    }
}
