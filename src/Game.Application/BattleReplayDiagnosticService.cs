using Game.Core.Battle;
using Game.Core.Model;

namespace Game.Application;

public sealed record BattleReplayDiagnosticReport(
    string RunId,
    bool HasSession,
    bool HasCommandTrace,
    bool IsReplayable,
    int CommandCount,
    int IssueCount,
    int WarningCount,
    IReadOnlyList<BattleReplayDiagnosticIssue> Issues,
    IReadOnlyList<string> SummaryLines);

public sealed record BattleReplayDiagnosticIssue(
    string Severity,
    string Code,
    long? CommandIndex,
    string? CommandKind,
    string Message);

public sealed class BattleReplayDiagnosticService
{
    public const string SeverityError = "error";
    public const string SeverityWarning = "warning";

    private readonly Func<string, BattleReport> _getReport;

    // 只读按 runId 查询：BattleReportService 反向调用本服务生成详情文本（BattleReportService.cs:162），
    // 直接注入 BattleReportService 会形成构造环，故以单个显式委托收窄为只读依赖。
    public BattleReplayDiagnosticService(Func<string, BattleReport> getReport)
    {
        ArgumentNullException.ThrowIfNull(getReport);
        _getReport = getReport;
    }

    public BattleReplayDiagnosticReport InspectReport(string runId) =>
        Inspect(_getReport(runId));

    public BattleReplayDiagnosticReport Inspect(BattleReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var issues = new List<BattleReplayDiagnosticIssue>();
        var session = report.Session;
        if (session is null)
        {
            issues.Add(CreateIssue(
                SeverityWarning,
                "missing_session",
                null,
                "Battle history entry does not contain a battle session summary."));
            return BuildReport(report.RunId, session, issues);
        }

        ValidateSession(session, issues);
        ValidateCommands(session, issues);
        ValidateUnitSnapshots(session, issues);
        return BuildReport(report.RunId, session, issues);
    }

    private static void ValidateSession(
        BattleHistorySessionSummary session,
        List<BattleReplayDiagnosticIssue> issues)
    {
        if (session.GridWidth <= 0)
        {
            issues.Add(CreateIssue(SeverityError, "invalid_grid_width", null, "Grid width must be greater than 0."));
        }

        if (session.GridHeight <= 0)
        {
            issues.Add(CreateIssue(SeverityError, "invalid_grid_height", null, "Grid height must be greater than 0."));
        }

        if (!BattleGridTopologyCatalog.TryGetDescriptor(session.Topology, out var descriptor))
        {
            issues.Add(CreateIssue(
                SeverityError,
                "unknown_topology",
                null,
                $"Battle topology '{session.Topology}' is not registered."));
        }
        else if (!descriptor.IsImplemented)
        {
            issues.Add(CreateIssue(
                SeverityError,
                "unsupported_topology",
                null,
                $"Battle topology '{descriptor.Id}' is not implemented."));
        }

        if (session.Tick < 0)
        {
            issues.Add(CreateIssue(SeverityError, "invalid_tick", null, "Battle tick must be non-negative."));
        }

        if (session.ActionCount < 0)
        {
            issues.Add(CreateIssue(SeverityError, "invalid_action_count", null, "Action count must be non-negative."));
        }

        if (session.EventCount < 0)
        {
            issues.Add(CreateIssue(SeverityError, "invalid_event_count", null, "Event count must be non-negative."));
        }

        if (session.EventTrace.Count > session.EventCount)
        {
            issues.Add(CreateIssue(
                SeverityError,
                "event_trace_exceeds_event_count",
                null,
                "Event trace count cannot exceed total event count."));
        }

        if (session.EventCounts.Sum(static count => count.Count) != session.EventCount)
        {
            issues.Add(CreateIssue(
                SeverityWarning,
                "event_count_summary_mismatch",
                null,
                "Event kind counts do not add up to total event count."));
        }
    }

    private static void ValidateCommands(
        BattleHistorySessionSummary session,
        List<BattleReplayDiagnosticIssue> issues)
    {
        var previousIndex = 0L;
        var previousActionSerial = 0L;
        var commandKinds = new HashSet<string>(StringComparer.Ordinal)
        {
            BattleCommandKinds.Move,
            BattleCommandKinds.RollbackMove,
            BattleCommandKinds.CastSkill,
            BattleCommandKinds.UseItem,
            BattleCommandKinds.Rest,
            BattleCommandKinds.Wait,
            BattleCommandKinds.Guard,
            BattleCommandKinds.SelectReaction,
            BattleCommandKinds.Retreat,
            BattleCommandKinds.InteractBattleObject,
            BattleCommandKinds.EndAction,
            BattleCommandKinds.Surrender,
        };

        foreach (var (command, index) in session.CommandTrace.Select(static (command, index) => (command, index)))
        {
            if (command.Index <= previousIndex)
            {
                issues.Add(CreateIssue(
                    SeverityError,
                    "command_index_not_increasing",
                    command,
                    "Command indices must be strictly increasing."));
            }

            previousIndex = command.Index;

            if (!commandKinds.Contains(command.Kind))
            {
                issues.Add(CreateIssue(
                    SeverityError,
                    "unknown_command_kind",
                    command,
                    $"Command kind '{command.Kind}' is not supported."));
            }

            if (command.ActionSerial < previousActionSerial)
            {
                issues.Add(CreateIssue(
                    SeverityError,
                    "action_serial_regressed",
                    command,
                    "Command action serial must not move backwards."));
            }

            previousActionSerial = command.ActionSerial;

            if (command.ActionSerial > session.ActionCount)
            {
                issues.Add(CreateIssue(
                    SeverityError,
                    "action_serial_exceeds_session",
                    command,
                    "Command action serial cannot exceed session action count."));
            }

            if (command.Tick > session.Tick)
            {
                issues.Add(CreateIssue(
                    SeverityError,
                    "command_tick_exceeds_session",
                    command,
                    "Command tick cannot exceed final session tick."));
            }

            if (command.EventStartIndex > session.EventCount)
            {
                issues.Add(CreateIssue(
                    SeverityError,
                    "command_event_start_exceeds_session",
                    command,
                    "Command event start index cannot exceed total event count."));
            }

            if (command.EventStartIndex + command.EventCount > session.EventCount)
            {
                issues.Add(CreateIssue(
                    SeverityError,
                    "command_event_range_exceeds_session",
                    command,
                    "Command event range cannot exceed total event count."));
            }

            ValidateCommandShape(session, command, issues);

            if (command.Kind == BattleCommandKinds.Surrender && index != session.CommandTrace.Count - 1)
            {
                issues.Add(CreateIssue(
                    SeverityError,
                    "surrender_not_final",
                    command,
                    "Surrender must be the final command."));
            }
        }

        if (session.CommandTrace.Count == 0 && session.ActionCount > 0)
        {
            issues.Add(CreateIssue(
                SeverityWarning,
                "empty_command_trace",
                null,
                "Session has actions but no accepted command trace."));
        }
    }

    private static void ValidateCommandShape(
        BattleHistorySessionSummary session,
        BattleHistoryCommandTrace command,
        List<BattleReplayDiagnosticIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(command.UnitId))
        {
            issues.Add(CreateIssue(SeverityError, "missing_command_unit", command, "Command unit id is required."));
        }

        ValidatePosition(session, command.SourcePosition, command, "source_position_out_of_bounds", "Source position", issues);
        ValidatePosition(session, command.TargetPosition, command, "target_position_out_of_bounds", "Target position", issues);
        foreach (var step in command.Path)
        {
            ValidatePosition(session, step, command, "path_position_out_of_bounds", "Path position", issues);
        }

        switch (command.Kind)
        {
            case BattleCommandKinds.Move:
            case BattleCommandKinds.RollbackMove:
                if (command.TargetPosition is null)
                {
                    issues.Add(CreateIssue(
                        SeverityError,
                        "missing_move_target",
                        command,
                        "Movement command requires a target position."));
                }

                if (command.Path.Count == 0 && command.SourcePosition != command.TargetPosition)
                {
                    issues.Add(CreateIssue(
                        SeverityWarning,
                        "empty_move_path",
                        command,
                        "Movement command should contain a path when source and target differ."));
                }
                break;

            case BattleCommandKinds.CastSkill:
                if (command.TargetPosition is null)
                {
                    issues.Add(CreateIssue(
                        SeverityError,
                        "missing_skill_target",
                        command,
                        "Skill command requires a target position."));
                }

                if (string.IsNullOrWhiteSpace(command.SkillId))
                {
                    issues.Add(CreateIssue(
                        SeverityError,
                        "missing_skill_id",
                        command,
                        "Skill command requires a skill id."));
                }
                break;

            case BattleCommandKinds.UseItem:
                if (string.IsNullOrWhiteSpace(command.TargetUnitId))
                {
                    issues.Add(CreateIssue(
                        SeverityError,
                        "missing_item_target",
                        command,
                        "Item command requires a target unit id."));
                }

                if (string.IsNullOrWhiteSpace(command.ItemId))
                {
                    issues.Add(CreateIssue(
                        SeverityError,
                        "missing_item_id",
                        command,
                        "Item command requires an item id."));
                }
                break;

            case BattleCommandKinds.SelectReaction:
                if (string.IsNullOrWhiteSpace(command.ReactionId))
                {
                    issues.Add(CreateIssue(
                        SeverityError,
                        "missing_reaction_id",
                        command,
                        "Reaction command requires a reaction id."));
                }
                break;

            case BattleCommandKinds.InteractBattleObject:
                if (string.IsNullOrWhiteSpace(command.BattleObjectId))
                {
                    issues.Add(CreateIssue(
                        SeverityError,
                        "missing_battle_object_id",
                        command,
                        "Battle object interaction command requires a battle object id."));
                }

                if (command.TargetPosition is null)
                {
                    issues.Add(CreateIssue(
                        SeverityError,
                        "missing_battle_object_target",
                        command,
                        "Battle object interaction command requires a target position."));
                }
                break;
        }
    }

    private static void ValidateUnitSnapshots(
        BattleHistorySessionSummary session,
        List<BattleReplayDiagnosticIssue> issues)
    {
        if (session.InitialUnits.Count == 0)
        {
            issues.Add(CreateIssue(SeverityError, "missing_initial_units", null, "Initial unit snapshots are required."));
        }

        if (session.FinalUnits.Count == 0)
        {
            issues.Add(CreateIssue(SeverityError, "missing_final_units", null, "Final unit snapshots are required."));
        }

        ValidateUnitSnapshotPositions(session, session.InitialUnits, "initial_unit_out_of_bounds", issues);
        ValidateUnitSnapshotPositions(session, session.FinalUnits, "final_unit_out_of_bounds", issues);

        var initialByUnitId = session.InitialUnits.ToDictionary(static unit => unit.UnitId, StringComparer.Ordinal);
        var finalByUnitId = session.FinalUnits.ToDictionary(static unit => unit.UnitId, StringComparer.Ordinal);
        foreach (var command in session.CommandTrace)
        {
            if (!initialByUnitId.ContainsKey(command.UnitId) && !finalByUnitId.ContainsKey(command.UnitId))
            {
                issues.Add(CreateIssue(
                    SeverityWarning,
                    "command_unit_missing_from_snapshots",
                    command,
                    $"Command unit '{command.UnitId}' is not present in initial or final unit snapshots."));
            }
        }
    }

    private static void ValidateUnitSnapshotPositions(
        BattleHistorySessionSummary session,
        IReadOnlyList<BattleHistoryUnitSnapshot> units,
        string code,
        List<BattleReplayDiagnosticIssue> issues)
    {
        foreach (var unit in units)
        {
            if (!IsInsideGrid(session, unit.Position))
            {
                issues.Add(CreateIssue(
                    SeverityError,
                    code,
                    null,
                    $"Unit '{unit.UnitId}' position '{unit.Position}' is outside the battle grid."));
            }
        }
    }

    private static void ValidatePosition(
        BattleHistorySessionSummary session,
        GridPosition? position,
        BattleHistoryCommandTrace command,
        string code,
        string label,
        List<BattleReplayDiagnosticIssue> issues)
    {
        if (position is null || IsInsideGrid(session, position.Value))
        {
            return;
        }

        issues.Add(CreateIssue(
            SeverityError,
            code,
            command,
            $"{label} '{position.Value}' is outside the battle grid."));
    }

    private static bool IsInsideGrid(BattleHistorySessionSummary session, GridPosition position) =>
        position.X >= 0 &&
        position.Y >= 0 &&
        position.X < session.GridWidth &&
        position.Y < session.GridHeight;

    private static BattleReplayDiagnosticReport BuildReport(
        string runId,
        BattleHistorySessionSummary? session,
        IReadOnlyList<BattleReplayDiagnosticIssue> issues)
    {
        var errorCount = issues.Count(static issue => issue.Severity == SeverityError);
        var warningCount = issues.Count(static issue => issue.Severity == SeverityWarning);
        var commandCount = session?.CommandTrace.Count ?? 0;
        var isReplayable = session is not null &&
                           commandCount > 0 &&
                           errorCount == 0;
        var summaryLines = BuildSummaryLines(session, commandCount, errorCount, warningCount, isReplayable);

        return new BattleReplayDiagnosticReport(
            runId,
            HasSession: session is not null,
            HasCommandTrace: commandCount > 0,
            isReplayable,
            commandCount,
            issues.Count,
            warningCount,
            issues.ToArray(),
            summaryLines);
    }

    private static IReadOnlyList<string> BuildSummaryLines(
        BattleHistorySessionSummary? session,
        int commandCount,
        int errorCount,
        int warningCount,
        bool isReplayable)
    {
        if (session is null)
        {
            return ["Replay diagnostics: no session summary was recorded."];
        }

        var lines = new List<string>
        {
            $"Replay diagnostics: commands={commandCount}, actions={session.ActionCount}, events={session.EventCount}, status={(isReplayable ? "replayable" : "diagnostic_only")}.",
            $"Grid: {session.GridWidth}x{session.GridHeight}, topology={session.Topology}, tick={session.Tick}.",
        };

        if (errorCount > 0 || warningCount > 0)
        {
            lines.Add($"Issues: errors={errorCount}, warnings={warningCount}.");
        }
        else
        {
            lines.Add("Issues: none.");
        }

        if (commandCount > 0)
        {
            var commandSummary = session.CommandTrace
                .GroupBy(static command => command.Kind, StringComparer.Ordinal)
                .OrderBy(static group => group.Key, StringComparer.Ordinal)
                .Select(static group => $"{group.Key} x{group.Count()}");
            lines.Add("Commands: " + string.Join(", ", commandSummary));
        }

        return lines;
    }

    private static BattleReplayDiagnosticIssue CreateIssue(
        string severity,
        string code,
        BattleHistoryCommandTrace? command,
        string message) =>
        new(
            severity,
            code,
            command?.Index,
            command?.Kind,
            message);
}
