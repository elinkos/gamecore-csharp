using Game.Core.Definitions;
using Game.Core.Model;

namespace Game.Core.Battle;

public sealed record BattleCompletionEvaluation(
    bool IsCompleted,
    string Outcome)
{
    public bool IsWin => string.Equals(Outcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal);

    public static BattleCompletionEvaluation Pending { get; } =
        new(IsCompleted: false, BattleResultProjectionOutcomes.Lose);
}

public static class BattleCompletionEvaluator
{
    public static BattleCompletionEvaluation Evaluate(
        BattleCompletionDefinition completion,
        BattleState state,
        int playerTeam)
    {
        ArgumentNullException.ThrowIfNull(completion);
        ArgumentNullException.ThrowIfNull(state);

        if (state.Units.Any(unit => unit.Team == playerTeam && unit.HasRetreated))
        {
            return new BattleCompletionEvaluation(IsCompleted: true, BattleResultProjectionOutcomes.Retreat);
        }

        if (completion.WinConditions.Count > 0 &&
            completion.WinConditions.All(condition => IsConditionMet(condition, state, playerTeam)))
        {
            return new BattleCompletionEvaluation(IsCompleted: true, BattleResultProjectionOutcomes.Win);
        }

        if (completion.LoseConditions.Count > 0 &&
            completion.LoseConditions.Any(condition => IsConditionMet(condition, state, playerTeam)))
        {
            return new BattleCompletionEvaluation(IsCompleted: true, BattleResultProjectionOutcomes.Lose);
        }

        if (completion.MaxActionCount is { } maxActionCount &&
            maxActionCount >= 0 &&
            state.ActionSerial >= maxActionCount)
        {
            var timeoutOutcome = BattleResultProjectionOutcomes.Normalize(completion.TimeoutOutcome);
            return new BattleCompletionEvaluation(
                IsCompleted: true,
                BattleResultProjectionOutcomes.IsKnown(timeoutOutcome)
                    ? timeoutOutcome
                    : BattleResultProjectionOutcomes.Timeout);
        }

        return BattleCompletionEvaluation.Pending;
    }

    public static bool IsConditionMet(
        BattleCompletionConditionDefinition condition,
        BattleState state,
        int playerTeam)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(state);

        return BattleCompletionConditionKinds.Normalize(condition.Kind) switch
        {
            BattleCompletionConditionKinds.AllEnemiesDefeated =>
                state.Units.Where(unit => unit.Team != playerTeam).All(static unit => !unit.IsAlive),
            BattleCompletionConditionKinds.PlayerTeamDefeated =>
                state.Units.Where(unit => unit.Team == playerTeam).All(static unit => !unit.IsAlive),
            BattleCompletionConditionKinds.TeamDefeated when condition.Team is { } team =>
                state.Units.Where(unit => unit.Team == team).All(static unit => !unit.IsAlive),
            BattleCompletionConditionKinds.TeamAlive when condition.Team is { } team =>
                state.Units.Any(unit => unit.Team == team && unit.IsAlive),
            BattleCompletionConditionKinds.CharacterDefeated when !string.IsNullOrWhiteSpace(condition.CharacterId) =>
                AreMatchingUnitsDefeated(
                    state,
                    unit => string.Equals(unit.Character.Id, condition.CharacterId, StringComparison.Ordinal)),
            BattleCompletionConditionKinds.CharacterAlive when !string.IsNullOrWhiteSpace(condition.CharacterId) =>
                state.Units.Any(unit =>
                    string.Equals(unit.Character.Id, condition.CharacterId, StringComparison.Ordinal) &&
                    unit.IsAlive),
            BattleCompletionConditionKinds.UnitDefeated when !string.IsNullOrWhiteSpace(condition.UnitId) =>
                AreMatchingUnitsDefeated(
                    state,
                    unit => string.Equals(unit.Id, condition.UnitId, StringComparison.Ordinal)),
            BattleCompletionConditionKinds.UnitAlive when !string.IsNullOrWhiteSpace(condition.UnitId) =>
                state.Units.Any(unit =>
                    string.Equals(unit.Id, condition.UnitId, StringComparison.Ordinal) &&
                    unit.IsAlive),
            BattleCompletionConditionKinds.CharacterReachedPosition
                when !string.IsNullOrWhiteSpace(condition.CharacterId) && condition.Position is { } position =>
                state.Units.Any(unit =>
                    string.Equals(unit.Character.Id, condition.CharacterId, StringComparison.Ordinal) &&
                    IsLivingUnitAtPosition(state, unit, position, condition.Radius)),
            BattleCompletionConditionKinds.UnitReachedPosition
                when !string.IsNullOrWhiteSpace(condition.UnitId) && condition.Position is { } position =>
                state.Units.Any(unit =>
                    string.Equals(unit.Id, condition.UnitId, StringComparison.Ordinal) &&
                    IsLivingUnitAtPosition(state, unit, position, condition.Radius)),
            BattleCompletionConditionKinds.TeamAnyReachedPosition
                when condition.Team is { } team && condition.Position is { } position =>
                state.Units.Any(unit =>
                    unit.Team == team &&
                    IsLivingUnitAtPosition(state, unit, position, condition.Radius)),
            BattleCompletionConditionKinds.TeamAllReachedPosition
                when condition.Team is { } team && condition.Position is { } position =>
                AreAllLivingTeamUnitsAtPosition(state, team, position, condition.Radius),
            BattleCompletionConditionKinds.ActionCountReached when condition.ActionCount is { } actionCount =>
                state.ActionSerial >= actionCount,
            _ => false,
        };
    }

    private static bool AreMatchingUnitsDefeated(
        BattleState state,
        Func<BattleUnit, bool> predicate)
    {
        var units = state.Units.Where(predicate).ToArray();
        return units.Length > 0 && units.All(static unit => !unit.IsAlive);
    }

    private static bool AreAllLivingTeamUnitsAtPosition(
        BattleState state,
        int team,
        GridPosition position,
        int? radius)
    {
        var units = state.Units
            .Where(unit => unit.Team == team && unit.IsAlive)
            .ToArray();
        return units.Length > 0 &&
            units.All(unit => IsLivingUnitAtPosition(state, unit, position, radius));
    }

    private static bool IsLivingUnitAtPosition(
        BattleState state,
        BattleUnit unit,
        GridPosition position,
        int? radius)
    {
        if (!unit.IsAlive)
        {
            return false;
        }

        var resolvedRadius = Math.Max(radius ?? 0, 0);
        return resolvedRadius == 0
            ? unit.Position == position
            : state.Grid.Topology.GetDistance(unit.Position, position) <= resolvedRadius;
    }
}
