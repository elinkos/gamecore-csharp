using Game.Core.Affix;
using Game.Core.Definitions;

namespace Game.Core.Battle;

public sealed partial class BattleEngine
{
    public BattleActionContext BeginAction(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);

        if (state.IsEnded)
        {
            throw new InvalidOperationException($"Battle has ended with outcome '{state.Outcome}'.");
        }

        if (state.CurrentAction is not null)
        {
            throw new InvalidOperationException("A unit is already acting.");
        }

        var unit = state.GetUnit(unitId);
        if (!unit.IsAlive)
        {
            throw new InvalidOperationException($"Unit '{unit.Id}' is defeated.");
        }

        if (unit.ActionGauge < ActionGaugeThreshold)
        {
            throw new InvalidOperationException($"Unit '{unit.Id}' is not ready to act.");
        }

        var context = new BattleActionContext(unit);
        unit.SetGuarding(false);
        state.CurrentAction = context;
        state.Phase = BattlePhase.Movement;
        state.ActionSerial++;
        AddEvent(state, new BattleEvent(BattleEventKind.ActionStarted, unit.Id));
        TriggerHooks(state, HookTiming.BeforeActionStart, unit);
        ApplyBattleFieldTriggers(state, unit, BattleFieldTriggerTimings.ActionStart, unit.Position);
        if (!unit.IsAlive)
        {
            // 行动开始钩子/触发器致死：收束该行动（事件照记、终局评估），不进入移动阶段，
            // 避免死者继续行动或卡住时间轴。
            CollapseDefeatedActingUnit(state, unit);
        }

        return context;
    }

    public BattleUnit AdvanceUntilNextAction(BattleState state, int maxTicks = 100_000)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTicks, 1);

        if (state.IsEnded)
        {
            throw new InvalidOperationException($"Battle has ended with outcome '{state.Outcome}'.");
        }

        if (state.CurrentAction is not null)
        {
            throw new InvalidOperationException("Cannot advance timeline while a unit is acting.");
        }

        for (var i = 0; i < maxTicks; i++)
        {
            var ready = SelectReadyUnit(state);
            if (ready is not null)
            {
                BeginAction(state, ready.Id);
                if (!ready.IsAlive)
                {
                    // 行动开始钩子/触发器致死：行动已被收束。终局已定则把死亡事实交还
                    // 调用方（编排层重评终局）；否则继续在时间轴上选择下一个存活单位，
                    // 不让死者卡住推进。
                    if (state.IsEnded)
                    {
                        return ready;
                    }

                    continue;
                }

                return ready;
            }

            state.Tick++;
            AdvanceTimelineTick(state);
        }

        throw new InvalidOperationException("No unit became actionable before maxTicks was reached.");
    }

    private static BattleUnit? SelectReadyUnit(BattleState state) =>
        state.GetLivingUnits()
            .Where(static unit => unit.ActionGauge >= ActionGaugeThreshold)
            .OrderByDescending(static unit => unit.ActionGauge)
            .ThenByDescending(static unit => unit.ActionSpeed)
            .ThenBy(static unit => unit.Id, StringComparer.Ordinal)
            .FirstOrDefault();

    private void AdvanceTimelineTick(BattleState state)
    {
        foreach (var unit in state.GetLivingUnits())
        {
            AdvanceBuffTimelines(state, unit);
        }

        if (state.Tick % TimelineTicksPerRound == 0)
        {
            RecoverCooldowns(state);
        }

        foreach (var unit in state.GetLivingUnits())
        {
            unit.ActionGauge += unit.ActionSpeed;
        }
    }

    private static void RecoverCooldowns(BattleState state)
    {
        foreach (var unit in state.Units)
        {
            foreach (var skill in unit.Character.GetExternalSkills())
            {
                if (skill.CurrentCooldown > 0)
                {
                    skill.CurrentCooldown--;
                }

                foreach (var formSkill in skill.GetFormSkills())
                {
                    if (formSkill.CurrentCooldown > 0)
                    {
                        formSkill.CurrentCooldown--;
                    }
                }
            }

            foreach (var skill in unit.Character.GetInternalSkills())
            {
                if (skill.CurrentCooldown > 0)
                {
                    skill.CurrentCooldown--;
                }

                foreach (var formSkill in skill.GetFormSkills())
                {
                    if (formSkill.CurrentCooldown > 0)
                    {
                        formSkill.CurrentCooldown--;
                    }
                }
            }

            foreach (var skill in unit.Character.GetSpecialSkills())
            {
                if (skill.CurrentCooldown > 0)
                {
                    skill.CurrentCooldown--;
                }
            }

            unit.RecoverItemCooldown();
        }
    }
}
