using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Model.Skills;

namespace Game.Application;

public sealed class BattleAiTurnService
{
    private readonly GameSession _session;

    public BattleAiTurnService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public BattleAiTurnExecution ExecuteTurn(
        BattleState state,
        BattleEngine engine,
        string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);

        var decision = PlanTurn(state, engine, unitId);
        var unit = state.GetUnit(unitId);
        var move = ExecutePlannedMove(state, engine, decision);
        var mainAction = ExecutePlannedMainAction(state, engine, decision);

        return new BattleAiTurnExecution(
            unitId,
            decision.Profile.Id,
            decision,
            move,
            mainAction,
            BuildSummary(unit, decision.Profile, decision, move, mainAction));
    }

    public BattleAiDecision PlanTurn(BattleState state, BattleEngine engine, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);

        var unit = state.GetUnit(unitId);
        var profile = ResolveProfile(unit);
        var controller = new BattleAiController(new BattleTurnCandidateGenerator(engine));
        return controller.Decide(state, unitId, profile);
    }

    public BattleAiActionExecution? ExecutePlannedMove(
        BattleState state,
        BattleEngine engine,
        BattleAiDecision decision)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(decision);

        var unit = state.GetUnit(decision.Plan.UnitId);
        return ExecuteMoveIfNeeded(state, engine, unit, decision.Plan.MoveDestination);
    }

    public BattleAiActionExecution ExecutePlannedMainAction(
        BattleState state,
        BattleEngine engine,
        BattleAiDecision decision)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(decision);

        var unit = state.GetUnit(decision.Plan.UnitId);
        return ExecuteMainAction(state, engine, unit, decision.Plan.MainAction);
    }

    private BattleAiProfileDefinition ResolveProfile(BattleUnit unit)
    {
        var profileId = string.IsNullOrWhiteSpace(unit.AiProfileId)
            ? BattleAiProfileIds.Default
            : unit.AiProfileId!;
        return _session.ContentRepository.TryGetBattleAiProfile(profileId, out var profile)
            ? profile
            : _session.ContentRepository.GetBattleAiProfile(BattleAiProfileIds.Default);
    }

    private static BattleAiActionExecution? ExecuteMoveIfNeeded(
        BattleState state,
        BattleEngine engine,
        BattleUnit unit,
        GridPosition destination)
    {
        if (destination == unit.Position)
        {
            return null;
        }

        var eventStart = state.Events.Count;
        var commandStart = state.CommandTrace.Count;
        var result = engine.MoveTo(state, unit.Id, destination);
        var movementPath = result.Success && state.CurrentAction is not null
            ? state.CurrentAction.MovementTrace.ToArray()
            : Array.Empty<GridPosition>();
        return new BattleAiActionExecution(
            BattleCommandKinds.Move,
            result,
            eventStart,
            state.Events.Count - eventStart,
            commandStart,
            state.CommandTrace.Count - commandStart,
            movementPath);
    }

    private static BattleAiActionExecution ExecuteMainAction(
        BattleState state,
        BattleEngine engine,
        BattleUnit unit,
        BattleMainActionPlan plan)
    {
        switch (plan.Kind)
        {
            case BattleMainActionKind.CastSkill
                when plan.TargetPosition is { } targetPosition &&
                    TryResolveSkill(unit, plan.SkillId) is { } resolvedSkill:
                var skillAction = ExecuteCastSkill(state, engine, unit, resolvedSkill, targetPosition);
                if (skillAction.Result.Success)
                {
                    return skillAction;
                }
                break;
            case BattleMainActionKind.Wait:
                return ExecuteWait(state, engine, unit);
            case BattleMainActionKind.Guard:
                return ExecuteGuard(state, engine, unit);
            case BattleMainActionKind.SelectReaction:
                return string.IsNullOrWhiteSpace(plan.ReactionId)
                    ? ExecuteGuard(state, engine, unit)
                    : ExecuteSelectReaction(state, engine, unit, plan.ReactionId);
            case BattleMainActionKind.Retreat:
                return ExecuteRetreat(state, engine, unit);
            case BattleMainActionKind.InteractBattleObject:
                if (!string.IsNullOrWhiteSpace(plan.BattleObjectId))
                {
                    return ExecuteInteractBattleObject(state, engine, unit, plan.BattleObjectId);
                }
                break;
        }

        return ExecuteRest(state, engine, unit);
    }

    private static BattleAiActionExecution ExecuteCastSkill(
        BattleState state,
        BattleEngine engine,
        BattleUnit unit,
        SkillInstance skill,
        GridPosition targetPosition)
    {
        var eventStart = state.Events.Count;
        var commandStart = state.CommandTrace.Count;
        var result = engine.CastSkill(state, unit.Id, skill, targetPosition);
        return new BattleAiActionExecution(
            BattleCommandKinds.CastSkill,
            result,
            eventStart,
            state.Events.Count - eventStart,
            commandStart,
            state.CommandTrace.Count - commandStart,
            MovementPath: []);
    }

    private static BattleAiActionExecution ExecuteRest(BattleState state, BattleEngine engine, BattleUnit unit)
    {
        var eventStart = state.Events.Count;
        var commandStart = state.CommandTrace.Count;
        var result = engine.Rest(state, unit.Id);
        return new BattleAiActionExecution(
            BattleCommandKinds.Rest,
            result,
            eventStart,
            state.Events.Count - eventStart,
            commandStart,
            state.CommandTrace.Count - commandStart,
            MovementPath: []);
    }

    private static BattleAiActionExecution ExecuteWait(BattleState state, BattleEngine engine, BattleUnit unit) =>
        ExecuteSimpleMainAction(state, engine, unit, BattleCommandKinds.Wait, () => engine.Wait(state, unit.Id));

    private static BattleAiActionExecution ExecuteGuard(BattleState state, BattleEngine engine, BattleUnit unit) =>
        ExecuteSimpleMainAction(state, engine, unit, BattleCommandKinds.Guard, () => engine.Guard(state, unit.Id));

    private static BattleAiActionExecution ExecuteSelectReaction(
        BattleState state,
        BattleEngine engine,
        BattleUnit unit,
        string reactionId) =>
        ExecuteSimpleMainAction(
            state,
            engine,
            unit,
            BattleCommandKinds.SelectReaction,
            () => engine.SelectReaction(state, unit.Id, reactionId));

    private static BattleAiActionExecution ExecuteRetreat(BattleState state, BattleEngine engine, BattleUnit unit) =>
        ExecuteSimpleMainAction(state, engine, unit, BattleCommandKinds.Retreat, () => engine.Retreat(state, unit.Id));

    private static BattleAiActionExecution ExecuteInteractBattleObject(
        BattleState state,
        BattleEngine engine,
        BattleUnit unit,
        string battleObjectId) =>
        ExecuteSimpleMainAction(
            state,
            engine,
            unit,
            BattleCommandKinds.InteractBattleObject,
            () => engine.InteractBattleObject(state, unit.Id, battleObjectId));

    private static BattleAiActionExecution ExecuteSimpleMainAction(
        BattleState state,
        BattleEngine engine,
        BattleUnit unit,
        string kind,
        Func<BattleActionResult> execute)
    {
        _ = engine;
        _ = unit;
        var eventStart = state.Events.Count;
        var commandStart = state.CommandTrace.Count;
        var result = execute();
        return new BattleAiActionExecution(
            kind,
            result,
            eventStart,
            state.Events.Count - eventStart,
            commandStart,
            state.CommandTrace.Count - commandStart,
            MovementPath: []);
    }

    private static SkillInstance? TryResolveSkill(BattleUnit actingUnit, string? skillId)
    {
        if (string.IsNullOrWhiteSpace(skillId))
        {
            return null;
        }

        return BattleSkillCatalog.CollectSelectableSkills(actingUnit)
            .FirstOrDefault(skill => string.Equals(skill.Id, skillId, StringComparison.Ordinal));
    }

    private static string BuildSummary(
        BattleUnit unit,
        BattleAiProfileDefinition profile,
        BattleAiDecision decision,
        BattleAiActionExecution? move,
        BattleAiActionExecution mainAction)
    {
        var movement = move is null
            ? "stay"
            : move.Result.Success ? $"move:{move.MovementPath.Count}" : "move_failed";
        var action = mainAction.Kind;
        var score = decision.SelectedCandidate is null
            ? "fallback"
            : decision.SelectedCandidate.Score.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return $"AI {unit.Id} profile={profile.Id} candidates={decision.Candidates.Count} score={score} {movement} action={action}";
    }
}

public sealed record BattleAiTurnExecution(
    string UnitId,
    string ProfileId,
    BattleAiDecision Decision,
    BattleAiActionExecution? Move,
    BattleAiActionExecution MainAction,
    string Summary);

public sealed record BattleAiActionExecution(
    string Kind,
    BattleActionResult Result,
    int EventStartIndex,
    int EventCount,
    int CommandStartIndex,
    int CommandCount,
    IReadOnlyList<GridPosition> MovementPath);
