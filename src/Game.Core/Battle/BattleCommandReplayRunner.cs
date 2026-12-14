using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Model.Skills;

namespace Game.Core.Battle;

public sealed class BattleCommandReplayRunner
{
    private readonly BattleEngine _engine;
    private readonly Func<string, ItemDefinition?>? _itemResolver;

    public BattleCommandReplayRunner(
        BattleEngine? engine = null,
        Func<string, ItemDefinition?>? itemResolver = null)
    {
        _engine = engine ?? new BattleEngine();
        _itemResolver = itemResolver;
    }

    public BattleCommandReplayResult Replay(
        BattleState state,
        IReadOnlyList<BattleCommandTraceEntry> commands)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(commands);

        if (state.CommandTrace.Count != 0)
        {
            return BattleCommandReplayResult.Failed(
                0,
                null,
                "Replay state must not already contain command trace entries.");
        }

        var previousIndex = 0L;
        for (var i = 0; i < commands.Count; i++)
        {
            var command = commands[i];
            if (command.Index <= previousIndex)
            {
                return BattleCommandReplayResult.Failed(
                    i,
                    command,
                    $"Command index '{command.Index}' is not strictly increasing.");
            }

            previousIndex = command.Index;
            var result = ExecuteCommand(state, command);
            if (!result.Success)
            {
                return BattleCommandReplayResult.Failed(i, command, result.Message);
            }

            if (command.Kind == BattleCommandKinds.Surrender && i != commands.Count - 1)
            {
                return BattleCommandReplayResult.Failed(
                    i + 1,
                    commands[i + 1],
                    "Surrender must be the final replay command.");
            }

            if (command.Kind == BattleCommandKinds.Retreat && i != commands.Count - 1)
            {
                return BattleCommandReplayResult.Failed(
                    i + 1,
                    commands[i + 1],
                    "Retreat must be the final replay command.");
            }
        }

        return BattleCommandReplayResult.Completed(commands.Count);
    }

    public BattleCommandReplayResult Replay(
        BattleState state,
        IReadOnlyList<BattleHistoryCommandTrace> commands) =>
        Replay(state, commands.Select(ToCommandTraceEntry).ToArray());

    private BattleActionResult ExecuteCommand(BattleState state, BattleCommandTraceEntry command)
    {
        try
        {
            var beforeTraceCount = state.CommandTrace.Count;
            var actionResult = command.Kind switch
            {
                BattleCommandKinds.Move => ExecuteMove(state, command),
                BattleCommandKinds.RollbackMove => ExecuteRollbackMove(state, command),
                BattleCommandKinds.CastSkill => ExecuteCastSkill(state, command),
                BattleCommandKinds.UseItem => ExecuteUseItem(state, command),
                BattleCommandKinds.Rest => ExecuteRest(state, command),
                BattleCommandKinds.Wait => ExecuteWait(state, command),
                BattleCommandKinds.Guard => ExecuteGuard(state, command),
                BattleCommandKinds.SelectReaction => ExecuteSelectReaction(state, command),
                BattleCommandKinds.Retreat => ExecuteRetreat(state, command),
                BattleCommandKinds.InteractBattleObject => ExecuteInteractBattleObject(state, command),
                BattleCommandKinds.EndAction => ExecuteEndAction(state, command),
                BattleCommandKinds.Surrender => ExecuteSurrender(state, command),
                _ => BattleActionResult.Failed($"Unsupported battle replay command '{command.Kind}'."),
            };

            if (!actionResult.Success)
            {
                return actionResult;
            }

            if (state.CommandTrace.Count != beforeTraceCount + 1)
            {
                return BattleActionResult.Failed(
                    $"Replay command '{command.Kind}' did not produce exactly one command trace entry.");
            }

            var generated = state.CommandTrace[beforeTraceCount];
            var mismatch = FindMismatch(command, generated);
            return mismatch is null
                ? actionResult
                : BattleActionResult.Failed(mismatch);
        }
        catch (ArgumentException exception)
        {
            return BattleActionResult.Failed(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return BattleActionResult.Failed(exception.Message);
        }
    }

    private BattleActionResult ExecuteMove(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        if (!actionValidation.Success)
        {
            return actionValidation;
        }

        var destination = RequirePosition(command.TargetPosition, "move target");
        return _engine.MoveTo(state, command.UnitId, destination);
    }

    private BattleActionResult ExecuteRollbackMove(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        return actionValidation.Success
            ? _engine.RollbackMove(state, command.UnitId)
            : actionValidation;
    }

    private BattleActionResult ExecuteCastSkill(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        if (!actionValidation.Success)
        {
            return actionValidation;
        }

        var skillId = RequireValue(command.SkillId, "skill id");
        var target = RequirePosition(command.TargetPosition, "skill target");
        var unit = state.GetUnit(command.UnitId);
        var skill = FindSkill(unit, skillId);
        return skill is null
            ? BattleActionResult.Failed($"Unit '{unit.Id}' does not have replay skill '{skillId}'.")
            : _engine.CastSkill(state, command.UnitId, skill, target);
    }

    private BattleActionResult ExecuteUseItem(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        if (!actionValidation.Success)
        {
            return actionValidation;
        }

        var itemId = RequireValue(command.ItemId, "item id");
        var targetUnitId = RequireValue(command.TargetUnitId, "item target unit id");
        if (_itemResolver is null)
        {
            return BattleActionResult.Failed("Battle command replay requires an item resolver for use_item commands.");
        }

        var item = _itemResolver(itemId);
        return item is null
            ? BattleActionResult.Failed($"Replay item '{itemId}' was not found.")
            : _engine.UseItem(state, command.UnitId, item, targetUnitId);
    }

    private BattleActionResult ExecuteRest(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        return actionValidation.Success
            ? _engine.Rest(state, command.UnitId)
            : actionValidation;
    }

    private BattleActionResult ExecuteEndAction(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        return actionValidation.Success
            ? _engine.EndAction(state, command.UnitId)
            : actionValidation;
    }

    private BattleActionResult ExecuteWait(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        return actionValidation.Success
            ? _engine.Wait(state, command.UnitId)
            : actionValidation;
    }

    private BattleActionResult ExecuteGuard(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        return actionValidation.Success
            ? _engine.Guard(state, command.UnitId)
            : actionValidation;
    }

    private BattleActionResult ExecuteSelectReaction(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        if (!actionValidation.Success)
        {
            return actionValidation;
        }

        var reactionId = RequireValue(command.ReactionId, "reaction id");
        return _engine.SelectReaction(state, command.UnitId, reactionId);
    }

    private BattleActionResult ExecuteRetreat(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        return actionValidation.Success
            ? _engine.Retreat(state, command.UnitId)
            : actionValidation;
    }

    private BattleActionResult ExecuteInteractBattleObject(BattleState state, BattleCommandTraceEntry command)
    {
        var actionValidation = EnsureAction(state, command);
        if (!actionValidation.Success)
        {
            return actionValidation;
        }

        var objectId = RequireValue(command.BattleObjectId, "battle object id");
        return _engine.InteractBattleObject(state, command.UnitId, objectId);
    }

    private BattleActionResult ExecuteSurrender(BattleState state, BattleCommandTraceEntry command) =>
        _engine.Surrender(state, command.UnitId);

    private BattleActionResult EnsureAction(BattleState state, BattleCommandTraceEntry command)
    {
        if (state.CurrentAction is not null)
        {
            if (!string.Equals(state.CurrentAction.ActingUnitId, command.UnitId, StringComparison.Ordinal))
            {
                return BattleActionResult.Failed(
                    $"Replay expected acting unit '{command.UnitId}', but current acting unit is '{state.CurrentAction.ActingUnitId}'.");
            }

            return state.ActionSerial == command.ActionSerial
                ? BattleActionResult.Succeeded("Action is ready.")
                : BattleActionResult.Failed(
                    $"Replay expected action serial '{command.ActionSerial}', but current action serial is '{state.ActionSerial}'.");
        }

        if (command.ActionSerial != state.ActionSerial + 1)
        {
            return BattleActionResult.Failed(
                $"Replay expected next action serial '{state.ActionSerial + 1}', but command has '{command.ActionSerial}'.");
        }

        var actingUnit = _engine.AdvanceUntilNextAction(state);
        if (!string.Equals(actingUnit.Id, command.UnitId, StringComparison.Ordinal))
        {
            return BattleActionResult.Failed(
                $"Replay expected acting unit '{command.UnitId}', but timeline selected '{actingUnit.Id}'.");
        }

        return BattleActionResult.Succeeded("Action started.");
    }

    private static SkillInstance? FindSkill(BattleUnit unit, string skillId)
    {
        var externalSkills = unit.Character.GetExternalSkills();
        var internalSkills = unit.Character.GetInternalSkills();
        return externalSkills.Cast<SkillInstance>()
            .Concat(internalSkills)
            .Concat(unit.Character.GetSpecialSkills())
            .Concat(externalSkills.SelectMany(static skill => skill.GetFormSkills()))
            .Concat(internalSkills.SelectMany(static skill => skill.GetFormSkills()))
            .FirstOrDefault(skill => string.Equals(skill.Id, skillId, StringComparison.Ordinal));
    }

    private static string? FindMismatch(
        BattleCommandTraceEntry expected,
        BattleCommandTraceEntry actual)
    {
        if (expected.Index != actual.Index)
        {
            return $"Replay command index mismatch. Expected '{expected.Index}', got '{actual.Index}'.";
        }

        if (expected.Tick != actual.Tick)
        {
            return $"Replay command tick mismatch. Expected '{expected.Tick}', got '{actual.Tick}'.";
        }

        if (expected.ActionSerial != actual.ActionSerial)
        {
            return $"Replay command action serial mismatch. Expected '{expected.ActionSerial}', got '{actual.ActionSerial}'.";
        }

        if (!string.Equals(expected.Kind, actual.Kind, StringComparison.Ordinal))
        {
            return $"Replay command kind mismatch. Expected '{expected.Kind}', got '{actual.Kind}'.";
        }

        if (!string.Equals(expected.UnitId, actual.UnitId, StringComparison.Ordinal))
        {
            return $"Replay command unit mismatch. Expected '{expected.UnitId}', got '{actual.UnitId}'.";
        }

        if (expected.SourcePosition != actual.SourcePosition)
        {
            return $"Replay command source mismatch. Expected '{expected.SourcePosition}', got '{actual.SourcePosition}'.";
        }

        if (expected.TargetPosition != actual.TargetPosition)
        {
            return $"Replay command target mismatch. Expected '{expected.TargetPosition}', got '{actual.TargetPosition}'.";
        }

        if (!EqualsOptional(expected.TargetUnitId, actual.TargetUnitId))
        {
            return $"Replay command target unit mismatch. Expected '{expected.TargetUnitId}', got '{actual.TargetUnitId}'.";
        }

        if (!EqualsOptional(expected.SkillId, actual.SkillId))
        {
            return $"Replay command skill mismatch. Expected '{expected.SkillId}', got '{actual.SkillId}'.";
        }

        if (!EqualsOptional(expected.ResolvedSkillId, actual.ResolvedSkillId))
        {
            return $"Replay command resolved skill mismatch. Expected '{expected.ResolvedSkillId}', got '{actual.ResolvedSkillId}'.";
        }

        if (!EqualsOptional(expected.ItemId, actual.ItemId))
        {
            return $"Replay command item mismatch. Expected '{expected.ItemId}', got '{actual.ItemId}'.";
        }

        if (!EqualsOptional(expected.ReactionId, actual.ReactionId))
        {
            return $"Replay command reaction mismatch. Expected '{expected.ReactionId}', got '{actual.ReactionId}'.";
        }

        if (!EqualsOptional(expected.BattleObjectId, actual.BattleObjectId))
        {
            return $"Replay command battle object mismatch. Expected '{expected.BattleObjectId}', got '{actual.BattleObjectId}'.";
        }

        if (!expected.Path.SequenceEqual(actual.Path))
        {
            return "Replay command path mismatch.";
        }

        if (expected.EventStartIndex != actual.EventStartIndex)
        {
            return $"Replay command event start mismatch. Expected '{expected.EventStartIndex}', got '{actual.EventStartIndex}'.";
        }

        return expected.EventCount == actual.EventCount
            ? null
            : $"Replay command event count mismatch. Expected '{expected.EventCount}', got '{actual.EventCount}'.";
    }

    private static BattleCommandTraceEntry ToCommandTraceEntry(BattleHistoryCommandTrace command) =>
        new(
            command.Index,
            command.Tick,
            command.ActionSerial,
            command.Kind,
            command.UnitId,
            command.SourcePosition,
            command.TargetPosition,
            command.TargetUnitId,
            command.SkillId,
            command.ResolvedSkillId,
            command.ItemId,
            command.Path.ToArray(),
            command.EventStartIndex,
            command.EventCount,
            command.ReactionId,
            command.BattleObjectId);

    private static GridPosition RequirePosition(GridPosition? position, string name) =>
        position ?? throw new InvalidOperationException($"Replay command requires {name}.");

    private static string RequireValue(string? value, string name) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Replay command requires {name}.")
            : value.Trim();

    private static bool EqualsOptional(string? first, string? second) =>
        string.Equals(first, second, StringComparison.Ordinal);
}

public sealed record BattleCommandReplayResult(
    bool Success,
    int ExecutedCommandCount,
    BattleCommandTraceEntry? FailedCommand,
    string? Error)
{
    public static BattleCommandReplayResult Completed(int executedCommandCount) =>
        new(true, executedCommandCount, null, null);

    public static BattleCommandReplayResult Failed(
        int executedCommandCount,
        BattleCommandTraceEntry? failedCommand,
        string error) =>
        new(false, executedCommandCount, failedCommand, error);
}
