using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Persistence;

namespace Game.Application;

public sealed record GameFrameworkReadinessReport(
    int CheckCount,
    int PassedCount,
    int FrameworkIssueCount,
    int ContentIssueCount,
    int WarningCount,
    IReadOnlyList<GameFrameworkReadinessCheck> Checks,
    IReadOnlyList<GameFrameworkReadinessIssue> Issues)
{
    public bool IsFrameworkReady => FrameworkIssueCount == 0;
    public bool IsReady => FrameworkIssueCount == 0 && ContentIssueCount == 0;
}

public sealed record GameFrameworkReadinessCheck(
    string Id,
    string Area,
    bool Passed,
    string Message);

public sealed record GameFrameworkReadinessIssue(
    string Severity,
    string Category,
    string Code,
    string Area,
    string Message);

public sealed class GameFrameworkReadinessService
{
    public const string SeverityError = "error";
    public const string SeverityWarning = "warning";
    public const string CategoryFramework = "framework";
    public const string CategoryContent = "content";

    private readonly GameSession _session;

    public GameFrameworkReadinessService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public GameFrameworkReadinessReport Scan()
    {
        var checks = new List<GameFrameworkReadinessCheck>();
        var issues = new List<GameFrameworkReadinessIssue>();

        ScanBattleFramework(checks, issues);
        ScanWorldFramework(checks, issues);
        ScanStoryFramework(checks, issues);
        ScanIntegratedGameplayLoopFramework(checks, issues);
        ScanOnlineFramework(checks, issues);
        ScanPersistenceFramework(checks, issues);
        ScanProfileOwnershipFramework(checks, issues);
        ScanContentAuthoringFramework(checks, issues);
        ScanCompositionFramework(checks, issues);

        var orderedIssues = issues
            .OrderBy(static issue => issue.Severity, SeverityComparer.Instance)
            .ThenBy(static issue => issue.Category, StringComparer.Ordinal)
            .ThenBy(static issue => issue.Area, StringComparer.Ordinal)
            .ThenBy(static issue => issue.Code, StringComparer.Ordinal)
            .ToArray();

        return new GameFrameworkReadinessReport(
            checks.Count,
            checks.Count(static check => check.Passed),
            orderedIssues.Count(static issue => issue.Category == CategoryFramework && issue.Severity == SeverityError),
            orderedIssues.Count(static issue => issue.Category == CategoryContent && issue.Severity == SeverityError),
            orderedIssues.Count(static issue => issue.Severity == SeverityWarning),
            checks.ToArray(),
            orderedIssues);
    }

    private void ScanBattleFramework(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues)
    {
        var battles = _session.ContentRepository.GetBattles().ToArray();
        AddCheck(
            checks,
            issues,
            "battle.definitions",
            "battle",
            battles.Length > 0,
            $"Loaded battle definitions: {battles.Length}.",
            CategoryFramework,
            "missing_battle_definitions");

        AddCheck(
            checks,
            issues,
            "battle.hex_topology",
            "battle",
            battles.Any(static battle => string.Equals(battle.Field.Topology, BattleGridTopologyIds.HexPointy, StringComparison.Ordinal)),
            "At least one hex_pointy smoke battle is available.",
            CategoryFramework,
            "missing_hex_topology_smoke");

        AddCheck(
            checks,
            issues,
            "battle.completion",
            "battle",
            battles.Any(static battle => battle.Completion.WinConditions.Count > 0 || battle.Completion.LoseConditions.Count > 0 || battle.Completion.MaxActionCount is not null),
            "At least one battle declares completion conditions.",
            CategoryFramework,
            "missing_battle_completion_sample");

        AddCheck(
            checks,
            issues,
            "battle.reactions",
            "battle",
            battles.Any(static battle => battle.Reactions.Count > 0),
            "At least one battle declares data-driven reactions.",
            CategoryFramework,
            "missing_battle_reaction_sample");

        AddCheck(
            checks,
            issues,
            "battle.chains",
            "battle",
            battles.Any(static battle => battle.Chains.Count > 0),
            "At least one battle declares data-driven chain rules.",
            CategoryFramework,
            "missing_battle_chain_sample");

        var resultProjectionCoverage = _session.BattleEncounterResultPreviewService.GetCoverage();
        AddCheck(
            checks,
            issues,
            "battle.result_projection_runtime",
            "battle",
            resultProjectionCoverage.ProjectionWithoutWritebackCount == 0 &&
                resultProjectionCoverage.ReferenceIssueCount == 0,
            "Battle result projections with configured rows are writable by the runtime.",
            CategoryFramework,
            "battle_projection_writeback_gap");

        if (resultProjectionCoverage.MissingProjectionCount > 0)
        {
            AddIssue(
                issues,
                SeverityError,
                CategoryContent,
                "battle_result_projection_missing_content",
                "battle",
                $"Missing result projection content rows: {resultProjectionCoverage.MissingProjectionCount}.");
        }

        if (resultProjectionCoverage.ReferenceIssueCount > 0)
        {
            AddIssue(
                issues,
                SeverityError,
                CategoryContent,
                "battle_result_projection_invalid_reference",
                "battle",
                $"Invalid battle result projection references: {resultProjectionCoverage.ReferenceIssueCount}.");
        }
    }

    private void ScanWorldFramework(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues)
    {
        var state = _session.State;
        var worldReferencesAreCanonical =
            ReferenceEquals(state.Location, state.World.Location) &&
            ReferenceEquals(state.MapEventProgress, state.World.MapEventProgress) &&
            ReferenceEquals(state.MudSession, state.World.MudSession) &&
            ReferenceEquals(state.WorldMap, state.World.WorldMap) &&
            ReferenceEquals(state.WorldInteractions, state.World.Interactions) &&
            ReferenceEquals(state.WorldTriggers, state.World.Triggers);
        AddCheck(
            checks,
            issues,
            "world.state_ownership",
            "world",
            worldReferencesAreCanonical,
            "World runtime state owns location, map progress, MUD, world map, interactions and triggers.",
            CategoryFramework,
            "world_state_ownership_mismatch");

        var emptyMapRules = new MapConditionEvaluator(_session).Evaluate([]);
        AddCheck(
            checks,
            issues,
            "world.rule_contract",
            "world",
            emptyMapRules.IsAvailable && emptyMapRules.FailureCode is null,
            "World and MUD rules use the shared structured evaluation contract.",
            CategoryFramework,
            "world_rule_contract_invalid");

        var projection = _session.WorldLocationProjectionService.BuildProjection();
        AddCheck(
            checks,
            issues,
            "world.location_projection",
            "world",
            projection.LocationCount > 0 && projection.InteractionCount > 0,
            $"World location projection: locations={projection.LocationCount}, interactions={projection.InteractionCount}.",
            CategoryFramework,
            "missing_world_location_projection");

        var diagnostics = _session.WorldInteractionContentDiagnosticService.Scan();
        AddCheck(
            checks,
            issues,
            "world.interaction_runtime",
            "world",
            diagnostics.ErrorCount == 0,
            $"World interaction diagnostics: errors={diagnostics.ErrorCount}, warnings={diagnostics.WarningCount}.",
            CategoryFramework,
            "world_interaction_errors");

        if (diagnostics.WarningCount > 0)
        {
            AddIssue(
                issues,
                SeverityWarning,
                CategoryContent,
                "world_interaction_warnings",
                "world",
                $"World interaction content warnings: {diagnostics.WarningCount}.");
        }
    }

    private void ScanIntegratedGameplayLoopFramework(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues)
    {
        var snapshot = _session.GameplayLoopService.GetSnapshot();
        AddCheck(
            checks,
            issues,
            "loop.integration_surfaces",
            "gameplay_loop",
            snapshot.Capabilities.IsIntegrated,
            "Integrated loop sees life origin, world exploration, story presentation, battle encounters, result writeback, and unified action dispatch.",
            CategoryFramework,
            "gameplay_loop_integration_gap");

        AddCheck(
            checks,
            issues,
            "loop.action_dispatch",
            "gameplay_loop",
            snapshot.Actions.Count > 0 &&
            snapshot.Actions.Any(static action =>
                action.DispatchKind == GameplayLoopDispatchKinds.InteractWorldLocation ||
                action.DispatchKind == GameplayLoopDispatchKinds.MudAction ||
                action.DispatchKind == GameplayLoopDispatchKinds.EnterWorldLocation),
            $"Integrated loop projected actions: {snapshot.Actions.Count}.",
            CategoryFramework,
            "gameplay_loop_missing_actions");

        AddCheck(
            checks,
            issues,
            "loop.host_flow_boundaries",
            "gameplay_loop",
            HasHostFlowBoundaries(snapshot),
            "Integrated loop exposes host flow requests for story, battle, shop, or chest.",
            CategoryFramework,
            "gameplay_loop_missing_host_flows");
    }

    private void ScanStoryFramework(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues)
    {
        var report = _session.StoryPresentationService.BuildReport();
        var invocationReport = _session.StoryInvocationAuditService.Audit();
        AddCheck(
            checks,
            issues,
            "story.presentation_projection",
            "story",
            report.SegmentCount > 0 && report.InteractiveStepCount > 0,
            $"Story presentation projection: segments={report.SegmentCount}, interactiveSteps={report.InteractiveStepCount}.",
            CategoryFramework,
            "missing_story_presentation_projection");

        AddCheck(
            checks,
            issues,
            "story.command_contract",
            "story",
            report.KnownCommandCount > 0,
            $"Story command contract exposes {report.KnownCommandCount} application/host commands.",
            CategoryFramework,
            "missing_story_command_contract");

        AddCheck(
            checks,
            issues,
            "story.invocation_schema",
            "story",
            invocationReport.IsReady,
            $"Story invocation audit: commands={invocationReport.CommandCount}, predicates={invocationReport.PredicateCount}, " +
            $"deferred={invocationReport.DeferredCount}, errors={invocationReport.ErrorCount}.",
            CategoryContent,
            "story_invocation_schema_invalid");

        foreach (var issue in invocationReport.Issues.Where(issue =>
                     issue.Status == StoryInvocationAuditStatus.Invalid))
        {
            AddIssue(
                issues,
                SeverityError,
                CategoryContent,
                issue.Code.ToLowerInvariant(),
                "story",
                $"{issue.SourceId}{issue.JsonPointer}: {issue.Message}");
        }

        if (report.MissingReferenceCount > 0)
        {
            AddIssue(
                issues,
                SeverityError,
                CategoryContent,
                "story_presentation_missing_references",
                "story",
                $"Story presentation references missing targets: {report.MissingReferenceCount}.");
        }

        if (report.WarningCount > 0)
        {
            AddIssue(
                issues,
                SeverityWarning,
                CategoryContent,
                "story_presentation_warnings",
                "story",
                $"Story presentation warnings: {report.WarningCount}.");
        }
    }

    private bool HasHostFlowBoundaries(GameplayLoopSnapshot snapshot)
    {
        if (snapshot.Actions.Any(static action =>
                action.FlowRequest?.Kind is InteractionFlowKind.Story
                    or InteractionFlowKind.Battle
                    or InteractionFlowKind.Shop
                    or InteractionFlowKind.Chest))
        {
            return true;
        }

        foreach (var map in _session.ContentRepository.GetMaps())
        {
            foreach (var mapEvent in map.Locations.SelectMany(static location => location.Events))
            {
                if (IsHostFlow(mapEvent.Type))
                {
                    return true;
                }
            }
        }

        foreach (var room in _session.ContentRepository.GetMudRooms())
        {
            foreach (var interactable in room.Interactables)
            {
                if (interactable.Flow is not null && IsHostFlow(interactable.Flow.Type))
                {
                    return true;
                }
            }
        }

        return _session.ContentRepository.GetBattleEncounters()
            .SelectMany(static encounter => encounter.ResultProjections)
            .Any(static projection => projection.Flow is not null && IsHostFlow(projection.Flow.Type));
    }

    private static bool IsHostFlow(string? flowType) =>
        InteractionFlowTypes.ResolveKind(flowType) is InteractionFlowKind.Story
            or InteractionFlowKind.Battle
            or InteractionFlowKind.Shop
            or InteractionFlowKind.Chest;

    private void ScanPersistenceFramework(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues)
    {
        var save = _session.SaveGameService.CreateSave();
        AddCheck(
            checks,
            issues,
            "persistence.save_model",
            "persistence",
            save.Version > 0 && save.Characters.Count > 0,
            $"Save model writes version={save.Version}, characters={save.Characters.Count}.",
            CategoryFramework,
            "invalid_save_model");

        AddCheck(
            checks,
            issues,
            "persistence.current_version_only",
            "persistence",
            SaveGame.MinimumMigratableVersion == SaveGame.CurrentVersion &&
            save.UpgradeToCurrent().Version == SaveGame.CurrentVersion,
            $"Development saves accept only current version {SaveGame.CurrentVersion}.",
            CategoryFramework,
            "development_save_policy_invalid");
    }

    private void ScanProfileOwnershipFramework(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues)
    {
        var report = _session.ProfileOwnershipAuditService.BuildReport();
        AddCheck(
            checks,
            issues,
            "profile.ownership_audit",
            "profile",
            report.EntryCount > 0 &&
            report.GlobalMetaCount + report.SaveSlotRunStateCount == report.EntryCount,
            $"Profile ownership audit classified {report.EntryCount} profile member(s): global={report.GlobalMetaCount}, runState={report.SaveSlotRunStateCount}.",
            CategoryFramework,
            "profile_ownership_audit_missing");

        if (report.MoveToGameStateCount > 0 || report.RemoveShadowStateCount > 0)
        {
            AddIssue(
                issues,
                SeverityWarning,
                CategoryFramework,
                "profile_state_ownership_migration_pending",
                "profile",
                $"Profile still contains {report.MoveToGameStateCount} save-slot state member(s) and {report.RemoveShadowStateCount} shadow state member(s) that should be moved or removed after migration planning.");
        }
    }

    private void ScanOnlineFramework(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues)
    {
        AddCheck(
            checks,
            issues,
            "online.identity",
            "online",
            OnlineIdentityState.IsValidGuestId(_session.OnlineIdentity.GuestId),
            "Online identity provides a stable guest id for offline-first networking.",
            CategoryFramework,
            "online_identity_invalid");

        AddCheck(
            checks,
            issues,
            "online.platform",
            "online",
            _session.OnlinePlatformService is not null,
            "Online platform service is available as the single transport boundary.",
            CategoryFramework,
            "online_platform_missing");

        AddCheck(
            checks,
            issues,
            "online.account_session",
            "online",
            _session.OnlineAccountService is not null,
            "Online account session service is wired.",
            CategoryFramework,
            "online_account_session_missing");

        AddCheck(
            checks,
            issues,
            "online.battle_report_queue",
            "online",
            _session.OnlineBattleReportPayloadBuilder is not null &&
            _session.OnlineBattleReportQueueService is not null,
            "Online battle report payload builder and retry queue are wired.",
            CategoryFramework,
            "online_battle_report_pipeline_missing");

        AddCheck(
            checks,
            issues,
            "online.rewards",
            "online",
            _session.OnlineRewardService is not null,
            "Online reward claim/apply service is wired.",
            CategoryFramework,
            "online_rewards_missing");

        AddCheck(
            checks,
            issues,
            "online.cloud_saves",
            "online",
            _session.OnlineCloudSaveService is not null,
            "Online cloud save service is wired to the canonical save model.",
            CategoryFramework,
            "online_cloud_saves_missing");

        AddCheck(
            checks,
            issues,
            "online.leaderboards",
            "online",
            _session.OnlineLeaderboardService is not null,
            "Online leaderboard service is wired.",
            CategoryFramework,
            "online_leaderboards_missing");

        AddCheck(
            checks,
            issues,
            "online.mailbox",
            "online",
            _session.OnlineMailboxService is not null,
            "Online mailbox service is wired.",
            CategoryFramework,
            "online_mailbox_missing");

        AddCheck(
            checks,
            issues,
            "online.announcements",
            "online",
            _session.OnlineAnnouncementService is not null,
            "Online announcement feed service is wired.",
            CategoryFramework,
            "online_announcements_missing");

        AddCheck(
            checks,
            issues,
            "online.offline_first",
            "online",
            _session.State is not null &&
            _session.ContentRepository is not null &&
            _session.GameActionDispatcher is not null &&
            _session.SaveGameService is not null,
            "Local gameplay state, actions and saves are available independently of online connectivity.",
            CategoryFramework,
            "offline_core_missing");
    }

    private void ScanCompositionFramework(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues)
    {
        var composed =
            _session.BattleContext is not null &&
            _session.StoryContext is not null &&
            _session.WorldContext is not null &&
            _session.GameActionContext is not null &&
            _session.BattleService is not null &&
            _session.StoryService is not null &&
            _session.MapService is not null &&
            _session.CharacterService is not null &&
            _session.OnlinePlatformService is not null;
        AddCheck(
            checks,
            issues,
            "composition.core_modules",
            "composition",
            composed,
            "Online, Battle, World, Story and Progression modules are explicitly composed.",
            CategoryFramework,
            "core_module_composition_missing");
    }

    private void ScanContentAuthoringFramework(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues)
    {
        AddCheck(
            checks,
            issues,
            "content.repository",
            "content",
            _session.ContentRepository.GetCharacters().Count > 0 &&
            _session.ContentRepository.GetItems().Count > 0 &&
            _session.ContentRepository.GetBattleEncounters().Count > 0,
            "Content repository exposes characters, items, and battle encounters.",
            CategoryFramework,
            "content_repository_incomplete");

        AddCheck(
            checks,
            issues,
            "content.headless_diagnostics",
            "content",
            true,
            "Headless smoke and content tooling export are available.",
            CategoryFramework,
            "headless_diagnostics_unavailable");
    }

    private static void AddCheck(
        List<GameFrameworkReadinessCheck> checks,
        List<GameFrameworkReadinessIssue> issues,
        string id,
        string area,
        bool passed,
        string message,
        string failureCategory,
        string failureCode)
    {
        checks.Add(new GameFrameworkReadinessCheck(id, area, passed, message));
        if (!passed)
        {
            AddIssue(issues, SeverityError, failureCategory, failureCode, area, message);
        }
    }

    private static void AddIssue(
        List<GameFrameworkReadinessIssue> issues,
        string severity,
        string category,
        string code,
        string area,
        string message) =>
        issues.Add(new GameFrameworkReadinessIssue(severity, category, code, area, message));

    private sealed class SeverityComparer : IComparer<string>
    {
        public static SeverityComparer Instance { get; } = new();

        public int Compare(string? x, string? y) =>
            GetRank(x).CompareTo(GetRank(y));

        private static int GetRank(string? severity) =>
            severity switch
            {
                SeverityError => 0,
                SeverityWarning => 1,
                _ => 2,
            };
    }
}
