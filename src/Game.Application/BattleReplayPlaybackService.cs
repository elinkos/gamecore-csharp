using Game.Core.Battle;
using Game.Core.Model;

namespace Game.Application;

public static class BattleReplayPlaybackActionKinds
{
    public const string ActionStarted = "action_started";
    public const string Move = "move";
    public const string RollbackMove = "rollback_move";
    public const string SkillCast = "skill_cast";
    public const string UseItem = "item_use";
    public const string Rest = "rest";
    public const string Wait = "wait";
    public const string Guard = "guard";
    public const string ReactionSelected = "reaction_selected";
    public const string ReactionTriggered = "reaction_triggered";
    public const string ChainTriggered = "chain_triggered";
    public const string Retreat = "retreat";
    public const string BattleObjectInteract = "battle_object_interact";
    public const string BattleFieldTrigger = "battle_field_trigger";
    public const string ActionEnded = "action_ended";
    public const string Damage = "damage";
    public const string Heal = "heal";
    public const string MpDamage = "mp_damage";
    public const string BuffApplied = "buff_applied";
    public const string BuffRemoved = "buff_removed";
    public const string RageChanged = "rage_changed";
    public const string Speech = "speech";
    public const string Hooks = "hooks";
    public const string Surrender = "surrender";
    public const string Command = "command";
    public const string Event = "event";
}

public static class BattleReplayPlaybackTextKinds
{
    public const string Info = "info";
    public const string Skill = "skill";
    public const string Damage = "damage";
    public const string CriticalDamage = "critical_damage";
    public const string Heal = "heal";
    public const string Mp = "mp";
    public const string State = "state";
    public const string Speech = "speech";
}

public sealed record BattleReplayPlaybackView(
    string RunId,
    string BattleId,
    string Outcome,
    bool HasSession,
    bool IsComplete,
    string CompletenessReason,
    BattleReplayPlaybackBoardView Board,
    IReadOnlyList<BattleReplayPlaybackUnitView> InitialUnits,
    IReadOnlyList<BattleReplayPlaybackUnitView> FinalUnits,
    IReadOnlyList<BattleReplayPlaybackFrame> Frames,
    IReadOnlyList<string> Warnings);

public sealed record BattleReplayPlaybackBoardView(
    int Width,
    int Height,
    string Topology);

public sealed record BattleReplayPlaybackUnitView(
    string UnitId,
    string CharacterId,
    string Name,
    int Team,
    GridPosition Position,
    string Facing,
    int MaxHp,
    int Hp,
    int MaxMp,
    int Mp,
    int Rage,
    bool IsAlive,
    double ActionGauge,
    IReadOnlyList<string> BuffIds);

public sealed record BattleReplayPlaybackFrame(
    int Index,
    long? CommandIndex,
    string? CommandKind,
    int? EventIndex,
    string Kind,
    string UnitId,
    GridPosition? SourcePosition,
    GridPosition? TargetPosition,
    IReadOnlyList<GridPosition> Path,
    string? TargetUnitId,
    string? SkillId,
    string? SkillName,
    string? ItemId,
    string? BattleObjectId,
    int? Amount,
    bool IsCritical,
    string? Text,
    string TextKind,
    double DelaySeconds,
    double DurationSeconds);

public sealed class BattleReplayPlaybackService
{
    private const double CommandDelaySeconds = 0.08d;
    private const double EventDelaySeconds = 0.18d;
    private const double DefaultDurationSeconds = 0.48d;
    private const double MoveDurationPerStepSeconds = 0.16d;

    private readonly GameSession _session;

    public BattleReplayPlaybackService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public BattleReplayPlaybackView GetPlayback(string runId) =>
        Build(_session.BattleReportService.GetReport(runId));

    public BattleReplayPlaybackView Build(BattleReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var session = report.Session;
        if (session is null)
        {
            return new BattleReplayPlaybackView(
                report.RunId,
                report.BattleId,
                report.Outcome,
                HasSession: false,
                IsComplete: false,
                CompletenessReason: "Battle report does not contain a session summary.",
                new BattleReplayPlaybackBoardView(0, 0, string.Empty),
                InitialUnits: [],
                FinalUnits: [],
                Frames: [],
                Warnings:
                [
                    "Battle session summary is missing; playback cannot be built.",
                ]);
        }

        var frames = new List<BattleReplayPlaybackFrame>();
        var warnings = new List<string>();
        var eventsByIndex = session.EventTrace.ToDictionary(static trace => trace.Index);
        var consumedEvents = new HashSet<int>();
        var frameIndex = 1;

        if (session.CommandTrace.Count == 0 && session.EventCount > 0)
        {
            warnings.Add("Battle session has no command trace.");
        }

        if (session.EventTrace.Count < session.EventCount)
        {
            warnings.Add(
                $"Battle event trace is partial: stored {session.EventTrace.Count} of {session.EventCount} events.");
        }

        foreach (var command in session.CommandTrace.OrderBy(static command => command.Index))
        {
            if (TryCreateCommandFrame(frameIndex, command, out var commandFrame))
            {
                frames.Add(commandFrame);
                frameIndex++;
            }

            var start = command.EventStartIndex;
            var end = command.EventStartIndex + command.EventCount - 1;
            if (command.EventCount <= 0)
            {
                continue;
            }

            for (var eventIndex = start; eventIndex <= end; eventIndex++)
            {
                if (!eventsByIndex.TryGetValue(eventIndex, out var trace))
                {
                    warnings.Add(
                        $"Command #{command.Index} references event #{eventIndex}, but that event is not stored in the trace.");
                    continue;
                }

                frames.Add(CreateEventFrame(frameIndex++, command, trace));
                consumedEvents.Add(eventIndex);
            }
        }

        foreach (var trace in session.EventTrace
            .Where(trace => !consumedEvents.Contains(trace.Index))
            .OrderBy(static trace => trace.Index))
        {
            frames.Add(CreateEventFrame(frameIndex++, command: null, trace));
        }

        var isComplete = session.CommandTrace.Count > 0 &&
                         session.EventTrace.Count == session.EventCount &&
                         warnings.Count == 0;
        var completenessReason = isComplete
            ? "Battle event trace is complete."
            : ResolveCompletenessReason(session, warnings);

        return new BattleReplayPlaybackView(
            report.RunId,
            report.BattleId,
            report.Outcome,
            HasSession: true,
            isComplete,
            completenessReason,
            new BattleReplayPlaybackBoardView(
                session.GridWidth,
                session.GridHeight,
                session.Topology),
            session.InitialUnits.Select(ToUnitView).ToArray(),
            session.FinalUnits.Select(ToUnitView).ToArray(),
            frames,
            warnings);
    }

    private static bool TryCreateCommandFrame(
        int frameIndex,
        BattleHistoryCommandTrace command,
        out BattleReplayPlaybackFrame frame)
    {
        var kind = command.Kind switch
        {
            BattleCommandKinds.Move => BattleReplayPlaybackActionKinds.Move,
            BattleCommandKinds.RollbackMove => BattleReplayPlaybackActionKinds.RollbackMove,
            BattleCommandKinds.CastSkill => BattleReplayPlaybackActionKinds.SkillCast,
            BattleCommandKinds.UseItem => BattleReplayPlaybackActionKinds.UseItem,
            BattleCommandKinds.Rest => BattleReplayPlaybackActionKinds.Rest,
            BattleCommandKinds.Wait => BattleReplayPlaybackActionKinds.Wait,
            BattleCommandKinds.Guard => BattleReplayPlaybackActionKinds.Guard,
            BattleCommandKinds.SelectReaction => BattleReplayPlaybackActionKinds.ReactionSelected,
            BattleCommandKinds.Retreat => BattleReplayPlaybackActionKinds.Retreat,
            BattleCommandKinds.InteractBattleObject => BattleReplayPlaybackActionKinds.BattleObjectInteract,
            BattleCommandKinds.EndAction => BattleReplayPlaybackActionKinds.ActionEnded,
            BattleCommandKinds.Surrender => BattleReplayPlaybackActionKinds.Surrender,
            _ => BattleReplayPlaybackActionKinds.Command,
        };

        frame = new BattleReplayPlaybackFrame(
            frameIndex,
            command.Index,
            command.Kind,
            EventIndex: null,
            kind,
            command.UnitId,
            command.SourcePosition,
            command.TargetPosition,
            command.Path.ToArray(),
            command.TargetUnitId,
            command.ResolvedSkillId ?? command.SkillId,
            SkillName: null,
            command.ItemId,
            command.BattleObjectId,
            Amount: null,
            IsCritical: false,
            ResolveCommandText(command),
            BattleReplayPlaybackTextKinds.Info,
            CommandDelaySeconds,
            ResolveCommandDuration(command));
        return true;
    }

    private static BattleReplayPlaybackFrame CreateEventFrame(
        int frameIndex,
        BattleHistoryCommandTrace? command,
        BattleHistoryEventTrace trace)
    {
        var kind = ResolveEventActionKind(trace.Kind);
        var text = ResolveEventText(trace);
        return new BattleReplayPlaybackFrame(
            frameIndex,
            command?.Index,
            command?.Kind,
            trace.Index,
            kind,
            trace.UnitId,
            command?.SourcePosition,
            command?.TargetPosition,
            command?.Path.ToArray() ?? [],
            command?.TargetUnitId,
            trace.SkillId ?? command?.ResolvedSkillId ?? command?.SkillId,
            trace.SkillName,
            command?.ItemId,
            command?.BattleObjectId,
            ResolveEventAmount(trace),
            trace.IsCritical,
            text,
            ResolveEventTextKind(trace),
            EventDelaySeconds,
            ResolveEventDuration(trace));
    }

    private static string ResolveEventActionKind(string eventKind) =>
        eventKind switch
        {
            nameof(BattleEventKind.ActionStarted) => BattleReplayPlaybackActionKinds.ActionStarted,
            nameof(BattleEventKind.Moved) => BattleReplayPlaybackActionKinds.Move,
            nameof(BattleEventKind.MovementRolledBack) => BattleReplayPlaybackActionKinds.RollbackMove,
            nameof(BattleEventKind.SkillCast) => BattleReplayPlaybackActionKinds.SkillCast,
            nameof(BattleEventKind.Damaged) => BattleReplayPlaybackActionKinds.Damage,
            nameof(BattleEventKind.ItemUsed) => BattleReplayPlaybackActionKinds.UseItem,
            nameof(BattleEventKind.Rested) => BattleReplayPlaybackActionKinds.Rest,
            nameof(BattleEventKind.Waited) => BattleReplayPlaybackActionKinds.Wait,
            nameof(BattleEventKind.Guarded) => BattleReplayPlaybackActionKinds.Guard,
            nameof(BattleEventKind.ReactionSelected) => BattleReplayPlaybackActionKinds.ReactionSelected,
            nameof(BattleEventKind.ReactionTriggered) => BattleReplayPlaybackActionKinds.ReactionTriggered,
            nameof(BattleEventKind.ChainTriggered) => BattleReplayPlaybackActionKinds.ChainTriggered,
            nameof(BattleEventKind.Retreated) => BattleReplayPlaybackActionKinds.Retreat,
            nameof(BattleEventKind.BattleObjectInteracted) => BattleReplayPlaybackActionKinds.BattleObjectInteract,
            nameof(BattleEventKind.BattleFieldTriggered) => BattleReplayPlaybackActionKinds.BattleFieldTrigger,
            nameof(BattleEventKind.ActionEnded) => BattleReplayPlaybackActionKinds.ActionEnded,
            nameof(BattleEventKind.BuffApplied) => BattleReplayPlaybackActionKinds.BuffApplied,
            nameof(BattleEventKind.BuffRemoved) => BattleReplayPlaybackActionKinds.BuffRemoved,
            nameof(BattleEventKind.HooksTriggered) => BattleReplayPlaybackActionKinds.Hooks,
            nameof(BattleEventKind.Healed) => BattleReplayPlaybackActionKinds.Heal,
            nameof(BattleEventKind.MpDamaged) => BattleReplayPlaybackActionKinds.MpDamage,
            nameof(BattleEventKind.RageChanged) => BattleReplayPlaybackActionKinds.RageChanged,
            nameof(BattleEventKind.SpeechRequested) => BattleReplayPlaybackActionKinds.Speech,
            _ => BattleReplayPlaybackActionKinds.Event,
        };

    private static string? ResolveEventText(BattleHistoryEventTrace trace)
    {
        if (trace.Damage is { } damage)
        {
            return damage <= 0
                ? "MISS"
                : trace.IsCritical ? $"Critical -{damage}" : $"-{damage}";
        }

        if (trace.RestoredHp is { } hp && trace.RestoredMp is { } mp)
        {
            return $"+{hp} HP +{mp} MP";
        }

        if (trace.RestoredHp is { } restoredHp)
        {
            return $"+{restoredHp} HP";
        }

        if (trace.RestoredMp is { } restoredMp)
        {
            return $"+{restoredMp} MP";
        }

        if (!string.IsNullOrWhiteSpace(trace.SkillName))
        {
            return trace.SkillName;
        }

        return trace.Detail;
    }

    private static string ResolveEventTextKind(BattleHistoryEventTrace trace) =>
        trace.Kind switch
        {
            nameof(BattleEventKind.SkillCast) => BattleReplayPlaybackTextKinds.Skill,
            nameof(BattleEventKind.Damaged) when trace.IsCritical => BattleReplayPlaybackTextKinds.CriticalDamage,
            nameof(BattleEventKind.Damaged) => BattleReplayPlaybackTextKinds.Damage,
            nameof(BattleEventKind.Healed) => BattleReplayPlaybackTextKinds.Heal,
            nameof(BattleEventKind.MpDamaged) => BattleReplayPlaybackTextKinds.Mp,
            nameof(BattleEventKind.Rested) => BattleReplayPlaybackTextKinds.Heal,
            nameof(BattleEventKind.BuffApplied) => BattleReplayPlaybackTextKinds.State,
            nameof(BattleEventKind.BuffRemoved) => BattleReplayPlaybackTextKinds.State,
            nameof(BattleEventKind.SpeechRequested) => BattleReplayPlaybackTextKinds.Speech,
            _ => BattleReplayPlaybackTextKinds.Info,
        };

    private static int? ResolveEventAmount(BattleHistoryEventTrace trace) =>
        trace.Damage ?? trace.RestoredHp ?? trace.RestoredMp;

    private static double ResolveCommandDuration(BattleHistoryCommandTrace command) =>
        command.Kind is BattleCommandKinds.Move or BattleCommandKinds.RollbackMove
            ? Math.Max(DefaultDurationSeconds, command.Path.Count * MoveDurationPerStepSeconds)
            : DefaultDurationSeconds;

    private static double ResolveEventDuration(BattleHistoryEventTrace trace) =>
        trace.Kind switch
        {
            nameof(BattleEventKind.SkillCast) => 0.7d,
            nameof(BattleEventKind.SpeechRequested) => 1.2d,
            nameof(BattleEventKind.Damaged) when trace.IsCritical => 0.62d,
            _ => DefaultDurationSeconds,
        };

    private static string? ResolveCommandText(BattleHistoryCommandTrace command) =>
        command.Kind switch
        {
            BattleCommandKinds.Move => "move",
            BattleCommandKinds.RollbackMove => "rollback",
            BattleCommandKinds.Wait => "wait",
            BattleCommandKinds.Guard => "guard",
            BattleCommandKinds.SelectReaction => "reaction",
            BattleCommandKinds.Retreat => "retreat",
            BattleCommandKinds.InteractBattleObject => string.IsNullOrWhiteSpace(command.BattleObjectId)
                ? "interact"
                : $"interact:{command.BattleObjectId}",
            BattleCommandKinds.Surrender => "surrender",
            BattleCommandKinds.EndAction => "end",
            _ => null,
        };

    private static string ResolveCompletenessReason(
        BattleHistorySessionSummary session,
        IReadOnlyList<string> warnings)
    {
        if (session.EventTrace.Count < session.EventCount)
        {
            return $"Battle event trace is partial: stored {session.EventTrace.Count} of {session.EventCount} events.";
        }

        return warnings.Count > 0
            ? "Battle command trace references events that are not stored."
            : "Battle playback is diagnostic only.";
    }

    private static BattleReplayPlaybackUnitView ToUnitView(BattleHistoryUnitSnapshot unit) =>
        new(
            unit.UnitId,
            unit.CharacterId,
            unit.Name,
            unit.Team,
            unit.Position,
            unit.Facing,
            unit.MaxHp,
            unit.Hp,
            unit.MaxMp,
            unit.Mp,
            unit.Rage,
            unit.IsAlive,
            unit.ActionGauge,
            unit.BuffIds.ToArray());

    private static readonly BattleReplayPlaybackFrame EmptyFrame = new(
        Index: 0,
        CommandIndex: null,
        CommandKind: null,
        EventIndex: null,
        Kind: string.Empty,
        UnitId: string.Empty,
        SourcePosition: null,
        TargetPosition: null,
        Path: [],
        TargetUnitId: null,
        SkillId: null,
        SkillName: null,
        ItemId: null,
        BattleObjectId: null,
        Amount: null,
        IsCritical: false,
        Text: null,
        TextKind: BattleReplayPlaybackTextKinds.Info,
            DelaySeconds: 0d,
            DurationSeconds: 0d);
}
