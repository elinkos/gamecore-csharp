using Game.Core.Model;

namespace Game.Core.Battle;

public static class BattleSessionSummaryBuilder
{
    public const int DefaultEventTraceLimit = 64;
    private const int MaxDetailLength = 200;

    public static BattleHistorySessionSummary Build(
        BattleState state,
        int eventTraceLimit = DefaultEventTraceLimit)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentOutOfRangeException.ThrowIfNegative(eventTraceLimit);

        return new BattleHistorySessionSummary(
            state.Grid.Width,
            state.Grid.Height,
            BattleGridTopologyCatalog.GetStableId(state.Grid.Topology.Kind),
            state.Tick,
            state.ActionSerial,
            state.Events.Count,
            state.InitialUnits.Select(ToHistoryUnitSnapshot).ToArray(),
            state.Units
                .Select(BattleState.CaptureUnitState)
                .Select(ToHistoryUnitSnapshot)
                .ToArray(),
            state.Events
                .GroupBy(static battleEvent => FormatEventKind(battleEvent.Kind))
                .OrderBy(static group => group.Key, StringComparer.Ordinal)
                .Select(static group => new BattleHistoryEventCount(group.Key, group.Count()))
                .ToArray(),
            state.Events
                .Take(eventTraceLimit)
                .Select(static (battleEvent, index) => ToHistoryEventTrace(index + 1, battleEvent))
                .ToArray(),
            state.CommandTrace
                .Select(static command => ToHistoryCommandTrace(command))
                .ToArray(),
            state.RandomSeed);
    }

    private static BattleHistoryUnitSnapshot ToHistoryUnitSnapshot(BattleUnitStateSnapshot snapshot) =>
        new(
            snapshot.UnitId,
            snapshot.CharacterId,
            snapshot.Name,
            snapshot.Team,
            snapshot.Position,
            FormatFacing(snapshot.Facing),
            snapshot.MaxHp,
            snapshot.Hp,
            snapshot.MaxMp,
            snapshot.Mp,
            snapshot.Rage,
            snapshot.IsAlive,
            snapshot.ActionGauge,
            snapshot.BuffIds.ToArray(),
            snapshot.IsGuarding,
            snapshot.HasRetreated,
            snapshot.SelectedReactionId);

    private static BattleHistoryEventTrace ToHistoryEventTrace(int index, BattleEvent battleEvent) =>
        new(
            index,
            FormatEventKind(battleEvent.Kind),
            battleEvent.UnitId,
            Truncate(battleEvent.Detail),
            battleEvent.Timing?.ToString(),
            battleEvent.SkillCast?.ResolvedSkillId,
            battleEvent.SkillCast?.ResolvedSkillName,
            battleEvent.Damage?.Amount,
            battleEvent.Damage?.IsCritical == true,
            battleEvent.Rest?.Hp,
            battleEvent.Rest?.Mp);

    private static BattleHistoryCommandTrace ToHistoryCommandTrace(BattleCommandTraceEntry command) =>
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

    private static string FormatFacing(BattleFacing facing) =>
        facing switch
        {
            BattleFacing.Left => "left",
            BattleFacing.Right => "right",
            _ => facing.ToString(),
        };

    private static string FormatEventKind(BattleEventKind kind) => kind.ToString();

    private static string? Truncate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= MaxDetailLength
            ? trimmed
            : trimmed[..MaxDetailLength];
    }
}
