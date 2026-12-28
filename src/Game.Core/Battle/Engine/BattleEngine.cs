using Game.Foundation.Abstractions;
using Game.Core.Affix;
using Game.Core.Cultivation;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;

namespace Game.Core.Battle;

public sealed partial class BattleEngine
{
    internal const int TimelineTicksPerRound = BattleBuffInstance.TimelineTicksPerRound;
    private const double ActionGaugeThreshold = 100d;

    private readonly BattleDamageCalculator _damageCalculator;
    private readonly BattleHookExecutor _hookExecutor;
    private readonly LegendSkillResolver _legendSkillResolver;
    private readonly Func<IReadOnlyList<LegendSkillDefinition>> _legendSkillsProvider;
    private readonly IRandomService? _randomOverride;
    private readonly Func<string, BuffDefinition> _buffResolver;
    private readonly ICultivationRepository? _cultivationRepo;
    private readonly IReadOnlyDictionary<string, BattleReactionDefinition> _reactionsById;
    private readonly IReadOnlyDictionary<string, BattleChainRuleDefinition> _chainsById;

    public BattleEngine(
        BattleDamageCalculator? damageCalculator = null,
        BattleHookExecutor? hookExecutor = null,
        IRandomService? random = null,
        Func<string, BuffDefinition>? buffResolver = null,
        LegendSkillResolver? legendSkillResolver = null,
        Func<IReadOnlyList<LegendSkillDefinition>>? legendSkillsProvider = null,
        ICultivationRepository? cultivationRepo = null,
        IReadOnlyList<BattleReactionDefinition>? reactions = null,
        IReadOnlyList<BattleChainRuleDefinition>? chains = null)
    {
        _damageCalculator = damageCalculator ?? new BattleDamageCalculator();
        _hookExecutor = hookExecutor ?? new BattleHookExecutor();
        _legendSkillResolver = legendSkillResolver ?? new LegendSkillResolver();
        _legendSkillsProvider = legendSkillsProvider ?? EmptyLegendSkillProvider;
        _randomOverride = random ?? damageCalculator?.Random;
        _buffResolver = buffResolver ?? MissingBuffResolver;
        _cultivationRepo = cultivationRepo;
        _reactionsById = (reactions ?? [])
            .Where(static reaction => !string.IsNullOrWhiteSpace(reaction.Id))
            .GroupBy(static reaction => reaction.Id.Trim(), StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.First(), StringComparer.Ordinal);
        _chainsById = (chains ?? [])
            .Where(static chain => !string.IsNullOrWhiteSpace(chain.Id))
            .GroupBy(static chain => chain.Id.Trim(), StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.First(), StringComparer.Ordinal);
    }

    public IReadOnlyList<BattleReactionDefinition> GetSelectableReactions(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);

        var unit = state.GetUnit(unitId);
        return _reactionsById.Values
            .Where(reaction => CanSelectReaction(unit, reaction))
            .OrderByDescending(static reaction => reaction.Priority)
            .ThenBy(static reaction => reaction.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private static bool CanSelectReaction(BattleUnit unit, BattleReactionDefinition reaction)
    {
        if (!BattleReactionTimings.IsKnown(reaction.Timing))
        {
            return false;
        }

        if (reaction.RequiredTeam is { } requiredTeam && unit.Team != requiredTeam)
        {
            return false;
        }

        return reaction.MaxTriggersPerBattle < 0 ||
               unit.GetReactionTriggerCount(reaction.Id) < reaction.MaxTriggersPerBattle;
    }

    private static BattleActionResult ValidateActingUnit(
        BattleState state,
        string unitId,
        bool requireMainActionAvailable)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);

        if (state.IsEnded)
        {
            return BattleActionResult.Failed($"Battle has ended with outcome '{state.Outcome}'.");
        }

        if (state.CurrentAction is null)
        {
            return BattleActionResult.Failed("No unit is acting.");
        }

        if (!string.Equals(state.CurrentAction.ActingUnitId, unitId, StringComparison.Ordinal))
        {
            return BattleActionResult.Failed("It is not this unit's action.");
        }

        if (state.TryGetUnit(state.CurrentAction.ActingUnitId) is not { IsAlive: true })
        {
            // 行动开始/移动途中被钩子或触发器击杀后，死者不得继续移动/施法/用物品/
            // 休息/结束行动（一处校验覆盖全部行动入口）。
            return BattleActionResult.Failed("The acting unit has been defeated.");
        }

        if (requireMainActionAvailable && state.CurrentAction.HasCommittedMainAction)
        {
            return BattleActionResult.Failed("Main action has already been committed.");
        }

        return BattleActionResult.Succeeded("Valid.");
    }

    /// <summary>
    /// 收束已被击败的行动者的当前行动：清除 CurrentAction、记录 ActionEnded 事件并评估终局。
    /// 与 <see cref="EndActionCore"/> 的区别：死者不再执行 AfterActionEnd 钩子、ActionEnd
    /// 战场触发器与 buff 结算（行动被切断，而非正常结束）。
    /// </summary>
    private static void CollapseDefeatedActingUnit(BattleState state, BattleUnit unit)
    {
        var context = state.CurrentAction;
        if (context is null || context.ActingUnitId != unit.Id || unit.IsAlive)
        {
            return;
        }

        context.HasCommittedMainAction = true;
        state.Phase = BattlePhase.Action;
        unit.ActionGauge = Math.Max(0, unit.ActionGauge - ActionGaugeThreshold);
        state.CurrentAction = null;
        AddEvent(state, new BattleEvent(BattleEventKind.ActionEnded, unit.Id));
        if (!TryCompleteBattle(state))
        {
            state.Phase = BattlePhase.Waiting;
        }
    }

    private void EndActionCore(BattleState state, BattleUnit unit, bool committedMainAction)
    {
        var context = state.CurrentAction;
        if (context is null || context.ActingUnitId != unit.Id)
        {
            throw new InvalidOperationException($"Unit '{unit.Id}' is not acting.");
        }

        context.HasCommittedMainAction = committedMainAction;
        state.Phase = BattlePhase.Action;
        TriggerHooks(state, HookTiming.AfterActionEnd, unit);
        ApplyBattleFieldTriggers(state, unit, BattleFieldTriggerTimings.ActionEnd, unit.Position);
        AdvanceActionEndBuffs(state, unit);
        unit.ActionGauge = Math.Max(0, unit.ActionGauge - ActionGaugeThreshold);
        state.CurrentAction = null;

        AddEvent(state, new BattleEvent(BattleEventKind.ActionEnded, unit.Id));
        if (!TryCompleteBattle(state))
        {
            state.Phase = BattlePhase.Waiting;
        }
    }

    private static bool TryCompleteBattle(BattleState state)
    {
        if (state.Completion is null)
        {
            return false;
        }

        var evaluation = BattleCompletionEvaluator.Evaluate(state.Completion, state, state.PlayerTeam);
        return evaluation.IsCompleted && state.TryEnd(evaluation.Outcome);
    }

    private static void UpdateFacingByMovement(BattleUnit unit, IReadOnlyList<GridPosition> path)
    {
        if (path.Count == 0)
        {
            return;
        }

        UpdateFacingByTarget(unit, path[^1]);
    }

    private static void UpdateFacingByTarget(BattleUnit unit, GridPosition target)
    {
        if (target.X < unit.Position.X)
        {
            unit.Facing = BattleFacing.Left;
        }
        else if (target.X > unit.Position.X)
        {
            unit.Facing = BattleFacing.Right;
        }
    }

    private static void AddEvent(BattleState state, BattleEvent battleEvent) => state.AddEvent(battleEvent);

    private IRandomService GetRandom(BattleState state) => _randomOverride ?? state.Random;

    private static BuffDefinition MissingBuffResolver(string buffId) =>
        throw new InvalidOperationException($"Battle engine cannot resolve buff '{buffId}'.");

    private static IReadOnlyList<LegendSkillDefinition> EmptyLegendSkillProvider() => [];
}
