using Game.Core.Affix;
using Game.Core.Model.Skills;

namespace Game.Core.Battle;

public sealed partial class BattleEngine
{
    internal int ApplyDamage(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        int amount,
        string? detail = null,
        bool isCritical = false,
        bool nonLethal = false,
        HookTiming? timing = null,
        SkillInstance? skill = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegative(amount);

        var wasAlive = target.IsAlive;
        var applyContext = TriggerHooks(state, HookTiming.BeforeDamageApply, target, context =>
        {
            context.Source = source;
            context.Target = target;
            context.Skill = skill;
            context.DamageAmount = amount;
        });
        var resolved = applyContext.Cancel ? 0 : Math.Max(0, applyContext.DamageAmount ?? amount);
        if (nonLethal)
        {
            resolved = Math.Min(resolved, Math.Max(0, target.Hp - 1));
        }

        if (wasAlive && resolved >= target.Hp + target.Aegis)
        {
            var deathContext = TriggerHooks(state, HookTiming.BeforeDeath, target, context =>
            {
                context.Source = source;
                context.Target = target;
                context.Skill = skill;
                context.DamageAmount = resolved;
            });
            if (deathContext.Cancel)
            {
                resolved = Math.Max(0, target.Hp - 1);
            }
        }

        var dealt = target.TakeDamage(resolved);
        AddEvent(state, new BattleEvent(
            BattleEventKind.Damaged,
            target.Id,
            timing,
            Detail: detail,
            Damage: new BattleDamageEvent(dealt, isCritical, source.Id),
            Resource: new BattleResourceChange(BattleResourceKinds.Hp, -dealt, target.Hp, source.Id)));
        if (wasAlive && !target.IsAlive)
        {
            AddEvent(state, new BattleEvent(BattleEventKind.UnitDefeated, target.Id, Detail: source.Id));
            AddEvent(state, new BattleEvent(BattleEventKind.UnitKilled, source.Id, Detail: target.Id));
        }

        TriggerHooks(state, HookTiming.AfterDamageApplied, target, context =>
        {
            context.Source = source;
            context.Target = target;
            context.Skill = skill;
            context.DamageAmount = dealt;
        });
        return dealt;
    }

    internal int ApplyHealing(
        BattleState state,
        BattleUnit source,
        BattleUnit target,
        int amount,
        string? detail = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (!target.IsAlive)
        {
            // 死亡不可逆（引擎无复活机制）：对死亡目标治疗为 no-op，
            // 不再借行动结束治疗触发器/钩子/反应复活死者。
            return 0;
        }

        var context = TriggerHooks(state, HookTiming.BeforeHealResolve, target, hook =>
        {
            hook.Source = source;
            hook.Target = target;
            hook.ResourceAmount = amount;
        });
        var resolved = context.Cancel ? 0 : Math.Max(0, context.ResourceAmount ?? amount);
        var restored = target.RestoreHp(resolved);
        var resolvedDetail = string.IsNullOrWhiteSpace(detail) ? restored.ToString() : $"{detail}:{restored}";
        AddEvent(state, new BattleEvent(
            BattleEventKind.Healed,
            target.Id,
            Detail: resolvedDetail,
            Resource: new BattleResourceChange(BattleResourceKinds.Hp, restored, target.Hp, source.Id)));
        TriggerHooks(state, HookTiming.AfterHealApplied, target, hook =>
        {
            hook.Source = source;
            hook.Target = target;
            hook.ResourceAmount = restored;
        });
        return restored;
    }

    internal int ChangeMp(BattleState state, BattleUnit source, BattleUnit target, int delta, string? detail = null)
    {
        if (!target.IsAlive)
        {
            // 死亡不可逆：对死者施加/扣除 MP 为 no-op（与 ApplyHealing 死亡守卫同型）。
            return 0;
        }

        var changed = delta >= 0 ? target.RestoreMp(delta) : -target.DamageMp(-delta);
        var resolvedDetail = string.IsNullOrWhiteSpace(detail) ? Math.Abs(changed).ToString() : $"{detail}:{Math.Abs(changed)}";
        AddEvent(state, new BattleEvent(
            delta >= 0 ? BattleEventKind.ResourceChanged : BattleEventKind.MpDamaged,
            target.Id,
            Detail: resolvedDetail,
            Resource: new BattleResourceChange(BattleResourceKinds.Mp, changed, target.Mp, source.Id)));
        return Math.Abs(changed);
    }

    internal int ChangeRage(BattleState state, BattleUnit source, BattleUnit target, int delta, string? detail = null)
    {
        if (!target.IsAlive)
        {
            // 死亡不可逆：对死者施加/消耗怒气为 no-op。
            return 0;
        }

        var before = target.Rage;
        if (delta >= 0) target.AddRage(delta);
        else target.SpendRage(Math.Min(-delta, target.Rage));
        var changed = target.Rage - before;
        var resolvedDetail = string.IsNullOrWhiteSpace(detail) ? changed.ToString() : $"{detail}:{changed}";
        AddEvent(state, new BattleEvent(
            BattleEventKind.RageChanged,
            target.Id,
            Detail: resolvedDetail,
            Resource: new BattleResourceChange(BattleResourceKinds.Rage, changed, target.Rage, source.Id)));
        return changed;
    }

    internal int SetRage(BattleState state, BattleUnit source, BattleUnit target, int value, string? detail = null)
    {
        if (!target.IsAlive)
        {
            // 死亡不可逆：对死者设置怒气为 no-op。
            return 0;
        }

        var before = target.Rage;
        target.SetRage(value);
        var changed = target.Rage - before;
        var resolvedDetail = string.IsNullOrWhiteSpace(detail) ? changed.ToString() : $"{detail}:{target.Rage}";
        AddEvent(state, new BattleEvent(
            BattleEventKind.RageChanged,
            target.Id,
            Detail: resolvedDetail,
            Resource: new BattleResourceChange(BattleResourceKinds.Rage, changed, target.Rage, source.Id)));
        return changed;
    }
}
