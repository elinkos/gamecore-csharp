using Game.Core.Affix;
using Game.Core.Definitions;
using Game.Core.Model;

namespace Game.Core.Battle;

public sealed partial class BattleEngine
{
    public IReadOnlyDictionary<GridPosition, BattleMovementOption> GetReachableMovementOptions(
        BattleState state,
        string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);

        var unit = state.GetUnit(unitId);
        if (!unit.IsAlive)
        {
            // 预览与执行共享合法性：被击败单位不再提供移动预览（MoveTo 侧由
            // ValidateActingUnit 的存活校验拒绝执行）。
            return new Dictionary<GridPosition, BattleMovementOption>();
        }

        var movePower = state.CurrentAction?.ActingUnitId == unit.Id
            ? state.CurrentAction.RemainingMovePower
            : unit.GetMovePower();
        var start = state.CurrentAction?.ActingUnitId == unit.Id
            ? state.CurrentAction.CurrentPosition
            : unit.Position;
        var reachable = FindReachable(state, unit, start, movePower);
        return reachable.Costs.ToDictionary(
            static pair => pair.Key,
            pair => new BattleMovementOption(
                pair.Key,
                pair.Value,
                RebuildPath(reachable.Previous, start, pair.Key)));
    }

    public IReadOnlyDictionary<GridPosition, int> GetReachablePositions(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);

        return GetReachableMovementOptions(state, unitId)
            .ToDictionary(static pair => pair.Key, static pair => pair.Value.Cost);
    }

    public BattleActionResult MoveTo(BattleState state, string unitId, GridPosition destination)
    {
        ArgumentNullException.ThrowIfNull(state);
        var validation = ValidateActingUnit(state, unitId, requireMainActionAvailable: false);
        if (!validation.Success)
        {
            return validation;
        }

        var unit = state.GetUnit(unitId);
        var context = state.CurrentAction!;
        var sourcePosition = unit.Position;
        var eventStartIndex = state.Events.Count;
        if (context.HasCommittedMainAction)
        {
            return BattleActionResult.Failed("Main action has already been committed.");
        }

        var reachable = FindReachable(state, unit, context.CurrentPosition, context.RemainingMovePower);
        if (!reachable.Costs.TryGetValue(destination, out var cost))
        {
            return BattleActionResult.Failed("Destination is not reachable.");
        }

        var path = RebuildPath(reachable.Previous, context.CurrentPosition, destination);
        TriggerHooks(state, HookTiming.BeforeMove, unit);
        context.RemainingMovePower -= cost;
        context.CurrentPosition = destination;
        context.HasMoved = context.HasMoved || destination != context.StartPosition;
        context.SetMovementTrace(path);
        UpdateFacingByMovement(unit, path);
        unit.Position = destination;

        var battleEvent = new BattleEvent(BattleEventKind.Moved, unit.Id, Detail: $"{destination.X},{destination.Y}");
        AddEvent(state, battleEvent);
        foreach (var step in path)
        {
            ApplyBattleFieldTriggers(state, unit, BattleFieldTriggerTimings.OnEnter, step);
            if (!unit.IsAlive)
            {
                // 行动者移动途中被触发器击杀：停止后续步触发器与 AfterMove 钩子，
                // 收束该行动（事件照记、终局评估）；移动本身已发生，命令照常记录。
                break;
            }
        }

        if (unit.IsAlive)
        {
            TriggerHooks(state, HookTiming.AfterMove, unit);
        }

        if (HasIrreversibleSideEffects(state, eventStartIndex))
        {
            // 触发器/钩子已产生治疗/伤害/怒气/MP/buff 或一次性机关消耗等不可逆效果：
            // RollbackMove 无法可靠逆放（trigger.Consume 不可逆、buff 含内部回合状态），
            // 置位后撤销被拒绝，而不是做只恢复位置的半吊子回滚。
            context.MarkIrreversibleEffects();
        }

        if (!unit.IsAlive)
        {
            CollapseDefeatedActingUnit(state, unit);
        }

        state.RecordCommand(
            BattleCommandKinds.Move,
            unit.Id,
            sourcePosition,
            destination,
            path: path,
            eventStartIndex: eventStartIndex,
            eventCount: state.Events.Count - eventStartIndex);
        return BattleActionResult.Succeeded(
            unit.IsAlive ? "Moved." : "Moved; the acting unit was defeated during movement.",
            [unit.Id],
            [battleEvent]);
    }

    /// <summary>
    /// 判定 eventStartIndex 之后是否新增了移动本体（Moved）与播报（SpeechRequested）以外的
    /// 事件。战场触发器命中必记 <see cref="BattleEventKind.BattleFieldTriggered"/>（含一次性机关
    /// 消耗），治疗/伤害/怒气/MP/buff/死亡各自有独立事件；钩子执行记 HooksTriggered 且其效果
    /// 事件伴随出现。保守策略：任何此类事件都令移动不可撤销。
    /// </summary>
    private static bool HasIrreversibleSideEffects(BattleState state, int eventStartIndex)
    {
        for (var i = eventStartIndex; i < state.Events.Count; i++)
        {
            if (state.Events[i].Kind is not (BattleEventKind.Moved or BattleEventKind.SpeechRequested))
            {
                return true;
            }
        }

        return false;
    }

    public BattleActionResult RollbackMove(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        var validation = ValidateActingUnit(state, unitId, requireMainActionAvailable: false);
        if (!validation.Success)
        {
            return validation;
        }

        var unit = state.GetUnit(unitId);
        var context = state.CurrentAction!;
        var sourcePosition = unit.Position;
        var rollbackPath = sourcePosition == context.StartPosition
            ? []
            : context.MovementTrace
                .Reverse()
                .Skip(1)
                .Append(context.StartPosition)
                .ToArray();
        var eventStartIndex = state.Events.Count;
        if (context.HasCommittedMainAction)
        {
            return BattleActionResult.Failed("Cannot rollback movement after main action.");
        }

        if (context.HasIrreversibleEffects)
        {
            return BattleActionResult.Failed(
                "Battlefield trigger effects applied during this action cannot be rolled back.");
        }

        unit.Position = context.StartPosition;
        unit.Facing = context.StartFacing;
        context.CurrentPosition = context.StartPosition;
        context.RemainingMovePower = unit.GetMovePower();
        context.HasMoved = false;
        context.ClearMovementTrace();

        var battleEvent = new BattleEvent(BattleEventKind.MovementRolledBack, unit.Id);
        AddEvent(state, battleEvent);
        state.RecordCommand(
            BattleCommandKinds.RollbackMove,
            unit.Id,
            sourcePosition,
            context.StartPosition,
            path: rollbackPath,
            eventStartIndex: eventStartIndex,
            eventCount: state.Events.Count - eventStartIndex);
        return BattleActionResult.Succeeded("Movement rolled back.", [unit.Id], [battleEvent]);
    }

    private static Reachability FindReachable(
        BattleState state,
        BattleUnit unit,
        GridPosition start,
        int movePower)
    {
        var costs = new Dictionary<GridPosition, int>
        {
            [start] = 0,
        };
        var steps = new Dictionary<GridPosition, int>
        {
            [start] = 0,
        };
        var pathKeys = new Dictionary<GridPosition, string>
        {
            [start] = FormatPathKey(start),
        };
        var previous = new Dictionary<GridPosition, GridPosition>();
        var queue = new PriorityQueue<GridPosition, int>();
        queue.Enqueue(start, 0);

        while (queue.TryDequeue(out var current, out var currentCost))
        {
            if (currentCost != costs[current])
            {
                continue;
            }

            foreach (var next in state.Grid.Topology.GetNeighbors(current))
            {
                if (!state.Grid.IsWalkable(next) || state.IsOccupied(next, unit.Id))
                {
                    continue;
                }

                var nextCost = currentCost + GetStepCost(state, unit, next);
                if (nextCost > movePower)
                {
                    continue;
                }

                var nextSteps = steps[current] + 1;
                var nextPathKey = $"{pathKeys[current]}>{FormatPathKey(next)}";
                if (costs.TryGetValue(next, out var knownCost) &&
                    !ShouldReplacePath(knownCost, steps[next], pathKeys[next], nextCost, nextSteps, nextPathKey))
                {
                    continue;
                }

                costs[next] = nextCost;
                steps[next] = nextSteps;
                pathKeys[next] = nextPathKey;
                previous[next] = current;
                queue.Enqueue(next, nextCost);
            }
        }

        return new Reachability(costs, previous);
    }

    private static bool ShouldReplacePath(
        int knownCost,
        int knownSteps,
        string knownPathKey,
        int candidateCost,
        int candidateSteps,
        string candidatePathKey)
    {
        if (candidateCost != knownCost)
        {
            return candidateCost < knownCost;
        }

        if (candidateSteps != knownSteps)
        {
            return candidateSteps < knownSteps;
        }

        return string.CompareOrdinal(candidatePathKey, knownPathKey) < 0;
    }

    private static string FormatPathKey(GridPosition position) =>
        $"{position.Y:D4},{position.X:D4}";

    private static int GetStepCost(BattleState state, BattleUnit unit, GridPosition destination)
    {
        var cost = state.Grid.GetMovementCost(destination);
        if (unit.HasTrait(TraitId.IgnoreZoneOfControl))
        {
            return cost;
        }

        var entersEnemyZone = state.Grid.Topology.GetNeighbors(destination)
            .Select(neighbor => state.GetUnitAt(neighbor, unit.Id))
            .Any(other => other is not null && state.AreEnemies(unit, other));
        return entersEnemyZone
            ? cost + Math.Max(state.Grid.MovementRule.EnemyZoneOfControlExtraCost, 0)
            : cost;
    }

    private static IReadOnlyList<GridPosition> RebuildPath(
        IReadOnlyDictionary<GridPosition, GridPosition> previous,
        GridPosition start,
        GridPosition destination)
    {
        if (destination == start)
        {
            return [];
        }

        var path = new List<GridPosition>();
        var current = destination;
        path.Add(current);
        while (current != start)
        {
            current = previous[current];
            if (current != start)
            {
                path.Add(current);
            }
        }

        path.Reverse();
        return path;
    }

    private sealed record Reachability(
        IReadOnlyDictionary<GridPosition, int> Costs,
        IReadOnlyDictionary<GridPosition, GridPosition> Previous);
}

public sealed record BattleMovementOption(
    GridPosition Destination,
    int Cost,
    IReadOnlyList<GridPosition> Path);
