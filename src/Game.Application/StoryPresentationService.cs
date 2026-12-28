using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Core.Story;
using StoryDsl;
using RuntimeBranchStep = StoryDsl.BranchStep;
using RuntimeChoiceStep = StoryDsl.ChoiceStep;
using RuntimeCommandStep = StoryDsl.CommandStep;
using RuntimeDialogueStep = StoryDsl.DialogueStep;
using RuntimeJumpStep = StoryDsl.JumpStep;

namespace Game.Application;

public static class StoryPresentationStepKinds
{
    public const string Dialogue = "dialogue";
    public const string Choice = "choice";
    public const string Command = "command";
    public const string Battle = "battle";
    public const string Branch = "branch";
    public const string Jump = "jump";
}

public static class StoryPresentationIssueSeverities
{
    public const string Error = "error";
    public const string Warning = "warning";
}

public sealed record StoryPresentationReport(
    int ScriptCount,
    int SegmentCount,
    int DialogueCount,
    int ChoiceCount,
    int ChoiceOptionCount,
    int CommandCount,
    int BattleCount,
    int BranchCount,
    int JumpCount,
    int KnownCommandCount,
    int UnsupportedCommandCount,
    int MissingReferenceCount,
    int WarningCount,
    IReadOnlyList<StoryPresentationSegmentView> Segments,
    IReadOnlyList<StoryPresentationCommandUsageView> CommandUsages,
    IReadOnlyList<StoryPresentationBattleUsageView> BattleUsages,
    IReadOnlyList<StoryPresentationIssue> Issues)
{
    public int InteractiveStepCount => DialogueCount + ChoiceCount + CommandCount + BattleCount;
    public int IssueCount => Issues.Count;
    public int ErrorCount => Issues.Count(static issue => issue.Severity == StoryPresentationIssueSeverities.Error);
    public bool IsStructurallyReady => SegmentCount > 0 && InteractiveStepCount > 0 && ErrorCount == 0;
}

public sealed record StoryPresentationSegmentView(
    string SegmentId,
    string ScriptId,
    int StepCount,
    int DialogueCount,
    int ChoiceCount,
    int ChoiceOptionCount,
    int CommandCount,
    int BattleCount,
    int BranchCount,
    int JumpCount,
    IReadOnlyList<string> Speakers,
    IReadOnlyList<string> Commands,
    IReadOnlyList<string> BattleEncounterIds,
    IReadOnlyList<string> JumpTargets);

public sealed record StoryPresentationCommandUsageView(
    string Name,
    int UsageCount,
    bool IsKnown);

public sealed record StoryPresentationBattleUsageView(
    string EncounterId,
    int UsageCount,
    bool CanResolve,
    bool AppliesResultProjection);

public sealed record StoryPresentationIssue(
    string Severity,
    string Code,
    string SegmentId,
    string StepKind,
    string? TargetId,
    string Message);

public sealed class StoryPresentationService
{
    public const string IssueStoryBattleProjectionDuplicateWriteback = "story_battle_projection_duplicate_writeback";

    private readonly GameSession _session;

    public StoryPresentationService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private IContentRepository ContentRepository => _session.ContentRepository;

    public StoryPresentationReport BuildReport()
    {
        var knownCommands = BuildKnownCommandNames();
        var segments = ContentRepository.GetStorySegments()
            .OrderBy(static entry => entry.Id, StringComparer.Ordinal)
            .ToArray();
        var segmentIds = segments
            .Select(static entry => entry.Id)
            .ToHashSet(StringComparer.Ordinal);
        var issues = new List<StoryPresentationIssue>();
        var segmentViews = new List<StoryPresentationSegmentView>(segments.Length);
        var commandUsages = new Dictionary<string, int>(StringComparer.Ordinal);
        var battleUsages = new Dictionary<string, StoryBattleUsageAccumulator>(StringComparer.Ordinal);

        foreach (var entry in segments)
        {
            var accumulator = new StorySegmentAccumulator(entry.Id, entry.ScriptId);
            VisitSteps(
                entry.Segment.Steps,
                entry.Id,
                segmentIds,
                knownCommands,
                accumulator,
                commandUsages,
                battleUsages,
                issues);
            segmentViews.Add(accumulator.ToView());
        }

        var orderedIssues = issues
            .OrderBy(static issue => issue.Severity, StoryPresentationIssueSeverityComparer.Instance)
            .ThenBy(static issue => issue.SegmentId, StringComparer.Ordinal)
            .ThenBy(static issue => issue.Code, StringComparer.Ordinal)
            .ThenBy(static issue => issue.TargetId ?? "", StringComparer.Ordinal)
            .ToArray();
        var orderedCommandUsages = commandUsages
            .OrderBy(static entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new StoryPresentationCommandUsageView(
                entry.Key,
                entry.Value,
                knownCommands.Contains(entry.Key)))
            .ToArray();
        var orderedBattleUsages = battleUsages
            .OrderBy(static entry => entry.Key, StringComparer.Ordinal)
            .Select(static entry => new StoryPresentationBattleUsageView(
                entry.Key,
                entry.Value.UsageCount,
                entry.Value.CanResolve,
                entry.Value.AppliesResultProjection))
            .ToArray();

        return new StoryPresentationReport(
            ContentRepository.GetStoryPrograms().Count,
            segmentViews.Count,
            segmentViews.Sum(static segment => segment.DialogueCount),
            segmentViews.Sum(static segment => segment.ChoiceCount),
            segmentViews.Sum(static segment => segment.ChoiceOptionCount),
            segmentViews.Sum(static segment => segment.CommandCount),
            segmentViews.Sum(static segment => segment.BattleCount),
            segmentViews.Sum(static segment => segment.BranchCount),
            segmentViews.Sum(static segment => segment.JumpCount),
            knownCommands.Count,
            orderedCommandUsages.Count(static usage => !usage.IsKnown),
            orderedIssues.Count(static issue =>
                issue.Severity == StoryPresentationIssueSeverities.Error &&
                (issue.Code == "story_missing_jump_target" || issue.Code == "story_missing_battle_encounter")),
            orderedIssues.Count(static issue => issue.Severity == StoryPresentationIssueSeverities.Warning),
            segmentViews
                .OrderBy(static segment => segment.SegmentId, StringComparer.Ordinal)
                .ToArray(),
            orderedCommandUsages,
            orderedBattleUsages,
            orderedIssues);
    }

    private void VisitSteps(
        IReadOnlyList<StoryStep> steps,
        string segmentId,
        IReadOnlySet<string> segmentIds,
        IReadOnlySet<string> knownCommands,
        StorySegmentAccumulator segment,
        Dictionary<string, int> commandUsages,
        Dictionary<string, StoryBattleUsageAccumulator> battleUsages,
        List<StoryPresentationIssue> issues)
    {
        foreach (var step in steps)
        {
            segment.StepCount += 1;
            switch (step)
            {
                case RuntimeDialogueStep dialogue:
                    segment.DialogueCount += 1;
                    segment.AddSpeaker(dialogue.Speaker);
                    break;
                case RuntimeCommandStep command:
                    VisitCommand(command, segmentId, knownCommands, segment, commandUsages, issues);
                    break;
                case RuntimeJumpStep jump:
                    VisitJump(jump, segmentId, segmentIds, segment, issues);
                    break;
                case RuntimeChoiceStep choice:
                    VisitChoice(choice, segmentId, segmentIds, knownCommands, segment, commandUsages, battleUsages, issues);
                    break;
                case InteractionStep { Kind: "battle" } battle:
                    VisitBattle(battle, segmentId, segmentIds, knownCommands, segment, commandUsages, battleUsages, issues);
                    break;
                case RuntimeBranchStep branch:
                    VisitBranch(branch, segmentId, segmentIds, knownCommands, segment, commandUsages, battleUsages, issues);
                    break;
                default:
                    AddIssue(
                        issues,
                        StoryPresentationIssueSeverities.Error,
                        "story_unsupported_step",
                        segmentId,
                        "unknown",
                        step.GetType().Name,
                        $"Unsupported story step type '{step.GetType().Name}'.");
                    break;
            }
        }
    }

    private static void VisitCommand(
        RuntimeCommandStep command,
        string segmentId,
        IReadOnlySet<string> knownCommands,
        StorySegmentAccumulator segment,
        Dictionary<string, int> commandUsages,
        List<StoryPresentationIssue> issues)
    {
        var commandName = NormalizeId(command.Name);
        segment.CommandCount += 1;
        segment.AddCommand(commandName);
        Increment(commandUsages, commandName);
        if (!knownCommands.Contains(commandName))
        {
            AddIssue(
                issues,
                StoryPresentationIssueSeverities.Warning,
                "story_unknown_command",
                segmentId,
                StoryPresentationStepKinds.Command,
                commandName,
                $"Story command '{commandName}' is not declared by the application or host presentation contract.");
        }
    }

    private static void VisitJump(
        RuntimeJumpStep jump,
        string segmentId,
        IReadOnlySet<string> segmentIds,
        StorySegmentAccumulator segment,
        List<StoryPresentationIssue> issues)
    {
        var targetId = NormalizeId(jump.Target);
        segment.JumpCount += 1;
        segment.AddJumpTarget(targetId);
        if (!segmentIds.Contains(targetId))
        {
            AddIssue(
                issues,
                StoryPresentationIssueSeverities.Error,
                "story_missing_jump_target",
                segmentId,
                StoryPresentationStepKinds.Jump,
                targetId,
                $"Story jump references missing segment '{targetId}'.");
        }
    }

    private void VisitChoice(
        RuntimeChoiceStep choice,
        string segmentId,
        IReadOnlySet<string> segmentIds,
        IReadOnlySet<string> knownCommands,
        StorySegmentAccumulator segment,
        Dictionary<string, int> commandUsages,
        Dictionary<string, StoryBattleUsageAccumulator> battleUsages,
        List<StoryPresentationIssue> issues)
    {
        segment.ChoiceCount += 1;
        segment.ChoiceOptionCount += choice.Options.Count;
        segment.AddSpeaker(choice.Prompt.Speaker);

        if (choice.Options.Count == 0)
        {
            AddIssue(
                issues,
                StoryPresentationIssueSeverities.Error,
                "story_choice_without_options",
                segmentId,
                StoryPresentationStepKinds.Choice,
                null,
                "Story choice has no options.");
        }

        foreach (var option in choice.Options)
        {
            VisitSteps(
                option.Steps,
                segmentId,
                segmentIds,
                knownCommands,
                segment,
                commandUsages,
                battleUsages,
                issues);
        }
    }

    private void VisitBattle(
        InteractionStep battle,
        string segmentId,
        IReadOnlySet<string> segmentIds,
        IReadOnlySet<string> knownCommands,
        StorySegmentAccumulator segment,
        Dictionary<string, int> commandUsages,
        Dictionary<string, StoryBattleUsageAccumulator> battleUsages,
        List<StoryPresentationIssue> issues)
    {
        var encounterId = GetBattleEncounterId(battle);
        var applyResultProjection = GetBattleApplyResultProjection(battle);
        segment.BattleCount += 1;
        segment.AddBattleEncounterId(encounterId);

        var canResolve = _session.BattleEncounterService.TryResolve(encounterId, out var request, out var failureReason);
        AddBattleUsage(battleUsages, encounterId, canResolve, applyResultProjection);
        if (!canResolve)
        {
            AddIssue(
                issues,
                StoryPresentationIssueSeverities.Error,
                "story_missing_battle_encounter",
                segmentId,
                StoryPresentationStepKinds.Battle,
                encounterId,
                failureReason ?? $"Story battle references missing encounter '{encounterId}'.");
        }

        if (battle.Outcomes.Count == 0)
        {
            AddIssue(
                issues,
                StoryPresentationIssueSeverities.Error,
                "story_battle_without_outcomes",
                segmentId,
                StoryPresentationStepKinds.Battle,
                encounterId,
                $"Story battle '{encounterId}' has no outcome branches.");
        }

        DiagnoseBattleProjectionOutcomeWritebacks(battle, request?.Encounter, segmentId, issues);

        foreach (var (_, outcomeSteps) in battle.Outcomes)
        {
            VisitSteps(
                outcomeSteps,
                segmentId,
                segmentIds,
                knownCommands,
                segment,
                commandUsages,
                battleUsages,
                issues);
        }
    }

    private static void DiagnoseBattleProjectionOutcomeWritebacks(
        InteractionStep battle,
        BattleEncounterDefinition? encounter,
        string segmentId,
        List<StoryPresentationIssue> issues)
    {
        if (!GetBattleApplyResultProjection(battle) || encounter is null)
        {
            return;
        }

        var encounterId = GetBattleEncounterId(battle);
        foreach (var (outcome, outcomeSteps) in battle.Outcomes.OrderBy(static entry => entry.Key))
        {
            var projectionOutcome = BattleResultProjectionOutcomes.Normalize(outcome);
            var projection = encounter.ResultProjections.FirstOrDefault(candidate =>
                string.Equals(
                    BattleResultProjectionOutcomes.Normalize(candidate.Outcome),
                    projectionOutcome,
                    StringComparison.Ordinal));
            if (projection is null)
            {
                continue;
            }

            var projectionWritebacks = GetProjectionWritebackKinds(projection);
            if (projectionWritebacks.Count == 0)
            {
                continue;
            }

            var outcomeWritebacks = CollectOutcomeWritebackKinds(outcomeSteps);
            foreach (var writeback in projectionWritebacks.OrderBy(static value => value, StringComparer.Ordinal))
            {
                if (!outcomeWritebacks.Contains(writeback))
                {
                    continue;
                }

                AddIssue(
                    issues,
                    StoryPresentationIssueSeverities.Warning,
                    IssueStoryBattleProjectionDuplicateWriteback,
                    segmentId,
                    StoryPresentationStepKinds.Battle,
                    $"{encounterId}:{projectionOutcome}",
                    $"Story battle '{encounterId}' applies result projection for outcome '{projectionOutcome}' while its outcome branch also writes {DescribeProjectionWritebackKind(writeback)}.");
            }
        }
    }

    private static IReadOnlySet<string> GetProjectionWritebackKinds(BattleResultProjectionDefinition projection)
    {
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(projection.JournalLog))
        {
            kinds.Add(ProjectionWritebackKinds.Journal);
        }

        if (projection.Flow is not null)
        {
            AddProjectionFlowWritebackKind(kinds, projection.Flow);
        }

        foreach (var effect in projection.Effects)
        {
            switch (effect)
            {
                case BattleResultCurrencyEffectDefinition currency:
                    AddCurrencyWritebackKind(kinds, currency.Currency);
                    break;
                case BattleResultItemEffectDefinition:
                    kinds.Add(ProjectionWritebackKinds.Item);
                    break;
                case BattleResultSetStoryFlagEffectDefinition:
                case BattleResultClearStoryFlagEffectDefinition:
                    kinds.Add(ProjectionWritebackKinds.StoryFlag);
                    break;
            }
        }

        return kinds;
    }

    private static IReadOnlySet<string> CollectOutcomeWritebackKinds(IReadOnlyList<StoryStep> steps)
    {
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        CollectOutcomeWritebackKinds(steps, kinds);
        return kinds;
    }

    private static void CollectOutcomeWritebackKinds(IReadOnlyList<StoryStep> steps, HashSet<string> kinds)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case RuntimeCommandStep command:
                    AddCommandWritebackKind(kinds, command.Name);
                    break;
                case RuntimeJumpStep:
                    kinds.Add(ProjectionWritebackKinds.FlowStory);
                    break;
                case RuntimeChoiceStep choice:
                    foreach (var option in choice.Options)
                    {
                        CollectOutcomeWritebackKinds(option.Steps, kinds);
                    }

                    break;
                case RuntimeBranchStep branch:
                    foreach (var branchCase in branch.Cases)
                    {
                        CollectOutcomeWritebackKinds(branchCase.Steps, kinds);
                    }

                    if (branch.Fallback is not null)
                    {
                        CollectOutcomeWritebackKinds(branch.Fallback, kinds);
                    }

                    break;
                case InteractionStep { Kind: "battle" }:
                    kinds.Add(ProjectionWritebackKinds.FlowBattle);
                    break;
            }
        }
    }

    private static void AddProjectionFlowWritebackKind(HashSet<string> kinds, InteractionFlowDefinition flow)
    {
        switch (InteractionFlowTypes.ResolveKind(flow.Type))
        {
            case InteractionFlowKind.Map:
                kinds.Add(ProjectionWritebackKinds.FlowMap);
                break;
            case InteractionFlowKind.Story:
                kinds.Add(ProjectionWritebackKinds.FlowStory);
                break;
            case InteractionFlowKind.Shop:
                kinds.Add(ProjectionWritebackKinds.FlowShop);
                break;
            case InteractionFlowKind.Chest:
                kinds.Add(ProjectionWritebackKinds.FlowChest);
                break;
            case InteractionFlowKind.Battle:
                kinds.Add(ProjectionWritebackKinds.FlowBattle);
                break;
        }
    }

    private static void AddCurrencyWritebackKind(HashSet<string> kinds, string currency)
    {
        switch (BattleResultProjectionCurrencies.Normalize(currency))
        {
            case BattleResultProjectionCurrencies.Silver:
                kinds.Add(ProjectionWritebackKinds.CurrencySilver);
                break;
            case BattleResultProjectionCurrencies.Gold:
                kinds.Add(ProjectionWritebackKinds.CurrencyGold);
                break;
        }
    }

    private static void AddCommandWritebackKind(HashSet<string> kinds, string commandName)
    {
        switch (NormalizeId(commandName))
        {
            case "item":
            case "cost_item":
                kinds.Add(ProjectionWritebackKinds.Item);
                break;
            case "get_money":
            case "cost_money":
                kinds.Add(ProjectionWritebackKinds.CurrencySilver);
                break;
            case "yuanbao":
                kinds.Add(ProjectionWritebackKinds.CurrencyGold);
                break;
            case "set_flag":
            case "clear_flag":
                kinds.Add(ProjectionWritebackKinds.StoryFlag);
                break;
            case "log":
                kinds.Add(ProjectionWritebackKinds.Journal);
                break;
            case "map":
            case "set_map":
            case "tutorial":
                kinds.Add(ProjectionWritebackKinds.FlowMap);
                break;
            case "shop":
                kinds.Add(ProjectionWritebackKinds.FlowShop);
                break;
            case "battle":
                kinds.Add(ProjectionWritebackKinds.FlowBattle);
                break;
        }
    }

    private static string GetBattleEncounterId(InteractionStep battle) =>
        battle.Properties.TryGetValue("encounterId", out var value) && value.Kind == StoryValueKind.String
            ? NormalizeId(value.Text ?? "")
            : "";

    private static bool GetBattleApplyResultProjection(InteractionStep battle) =>
        battle.Properties.TryGetValue("applyResultProjection", out var value) &&
        value.Kind == StoryValueKind.Boolean &&
        value.Boolean;

    private static string DescribeProjectionWritebackKind(string kind) =>
        kind switch
        {
            ProjectionWritebackKinds.CurrencySilver => "silver rewards or costs",
            ProjectionWritebackKinds.CurrencyGold => "gold rewards or costs",
            ProjectionWritebackKinds.Item => "item rewards or costs",
            ProjectionWritebackKinds.StoryFlag => "story flags",
            ProjectionWritebackKinds.Journal => "journal logs",
            ProjectionWritebackKinds.FlowMap => "map follow-up flow",
            ProjectionWritebackKinds.FlowStory => "story follow-up flow",
            ProjectionWritebackKinds.FlowShop => "shop follow-up flow",
            ProjectionWritebackKinds.FlowChest => "chest follow-up flow",
            ProjectionWritebackKinds.FlowBattle => "battle follow-up flow",
            _ => kind,
        };

    private static class ProjectionWritebackKinds
    {
        public const string CurrencySilver = "currency_silver";
        public const string CurrencyGold = "currency_gold";
        public const string Item = "item";
        public const string StoryFlag = "story_flag";
        public const string Journal = "journal";
        public const string FlowMap = "flow_map";
        public const string FlowStory = "flow_story";
        public const string FlowShop = "flow_shop";
        public const string FlowChest = "flow_chest";
        public const string FlowBattle = "flow_battle";
    }

    private void VisitBranch(
        RuntimeBranchStep branch,
        string segmentId,
        IReadOnlySet<string> segmentIds,
        IReadOnlySet<string> knownCommands,
        StorySegmentAccumulator segment,
        Dictionary<string, int> commandUsages,
        Dictionary<string, StoryBattleUsageAccumulator> battleUsages,
        List<StoryPresentationIssue> issues)
    {
        segment.BranchCount += 1;
        if (branch.Cases.Count == 0)
        {
            AddIssue(
                issues,
                StoryPresentationIssueSeverities.Error,
                "story_branch_without_cases",
                segmentId,
                StoryPresentationStepKinds.Branch,
                null,
                "Story branch has no cases.");
        }

        foreach (var branchCase in branch.Cases)
        {
            VisitSteps(
                branchCase.Steps,
                segmentId,
                segmentIds,
                knownCommands,
                segment,
                commandUsages,
                battleUsages,
                issues);
        }

        if (branch.Fallback is not null)
        {
            VisitSteps(
                branch.Fallback,
                segmentId,
                segmentIds,
                knownCommands,
                segment,
                commandUsages,
                battleUsages,
                issues);
        }
    }

    private IReadOnlySet<string> BuildKnownCommandNames()
    {
        return _session.StoryService.CommandDispatcher.Descriptors.Keys
            .Concat(StoryHostCommandContract.GetCommands().Keys)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static void AddBattleUsage(
        Dictionary<string, StoryBattleUsageAccumulator> battleUsages,
        string encounterId,
        bool canResolve,
        bool appliesResultProjection)
    {
        if (!battleUsages.TryGetValue(encounterId, out var usage))
        {
            battleUsages.Add(encounterId, new StoryBattleUsageAccumulator(1, canResolve, appliesResultProjection));
            return;
        }

        battleUsages[encounterId] = usage with
        {
            UsageCount = usage.UsageCount + 1,
            CanResolve = usage.CanResolve && canResolve,
            AppliesResultProjection = usage.AppliesResultProjection || appliesResultProjection,
        };
    }

    private static void Increment(Dictionary<string, int> values, string key)
    {
        if (!values.TryAdd(key, 1))
        {
            values[key] += 1;
        }
    }

    private static void AddIssue(
        List<StoryPresentationIssue> issues,
        string severity,
        string code,
        string segmentId,
        string stepKind,
        string? targetId,
        string message) =>
        issues.Add(new StoryPresentationIssue(
            severity,
            code,
            segmentId,
            stepKind,
            string.IsNullOrWhiteSpace(targetId) ? null : targetId.Trim(),
            message));

    private static string NormalizeId(string value) =>
        string.IsNullOrWhiteSpace(value) ? "" : value.Trim();

    private sealed class StorySegmentAccumulator
    {
        private readonly HashSet<string> _speakers = new(StringComparer.Ordinal);
        private readonly HashSet<string> _commands = new(StringComparer.Ordinal);
        private readonly HashSet<string> _battleEncounterIds = new(StringComparer.Ordinal);
        private readonly HashSet<string> _jumpTargets = new(StringComparer.Ordinal);

        public StorySegmentAccumulator(string segmentId, string scriptId)
        {
            SegmentId = segmentId;
            ScriptId = scriptId;
        }

        public string SegmentId { get; }
        public string ScriptId { get; }
        public int StepCount { get; set; }
        public int DialogueCount { get; set; }
        public int ChoiceCount { get; set; }
        public int ChoiceOptionCount { get; set; }
        public int CommandCount { get; set; }
        public int BattleCount { get; set; }
        public int BranchCount { get; set; }
        public int JumpCount { get; set; }

        public void AddSpeaker(string speaker) => AddNormalized(_speakers, speaker);
        public void AddCommand(string command) => AddNormalized(_commands, command);
        public void AddBattleEncounterId(string encounterId) => AddNormalized(_battleEncounterIds, encounterId);
        public void AddJumpTarget(string targetId) => AddNormalized(_jumpTargets, targetId);

        public StoryPresentationSegmentView ToView() =>
            new(
                SegmentId,
                ScriptId,
                StepCount,
                DialogueCount,
                ChoiceCount,
                ChoiceOptionCount,
                CommandCount,
                BattleCount,
                BranchCount,
                JumpCount,
                Order(_speakers),
                Order(_commands),
                Order(_battleEncounterIds),
                Order(_jumpTargets));

        private static void AddNormalized(HashSet<string> values, string value)
        {
            var normalized = NormalizeId(value);
            if (!string.IsNullOrWhiteSpace(normalized))
            {
                values.Add(normalized);
            }
        }

        private static IReadOnlyList<string> Order(HashSet<string> values) =>
            values.Order(StringComparer.Ordinal).ToArray();
    }

    private sealed record StoryBattleUsageAccumulator(
        int UsageCount,
        bool CanResolve,
        bool AppliesResultProjection);

    private sealed class StoryPresentationIssueSeverityComparer : IComparer<string>
    {
        public static StoryPresentationIssueSeverityComparer Instance { get; } = new();

        public int Compare(string? x, string? y) =>
            GetRank(x).CompareTo(GetRank(y));

        private static int GetRank(string? severity) =>
            severity switch
            {
                StoryPresentationIssueSeverities.Error => 0,
                StoryPresentationIssueSeverities.Warning => 1,
                _ => 2,
            };
    }
}
