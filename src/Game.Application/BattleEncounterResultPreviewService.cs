using Game.Foundation.Abstractions;
using Game.Core.Definitions;

namespace Game.Application;

public sealed record BattleEncounterResultPreview(
    string EncounterId,
    string EncounterName,
    string BattleId,
    string BattleName,
    IReadOnlyList<BattleEncounterOutcomePreview> Outcomes)
{
    public bool HasAnyProjection => Outcomes.Any(static outcome => outcome.HasProjection);
}

public sealed record BattleEncounterOutcomePreview(
    string Outcome,
    bool HasProjection,
    string Status,
    string? JournalLog,
    BattleResultFlowPreview? Flow,
    IReadOnlyList<BattleResultEffectPreview> Effects)
{
    public bool HasWorldWriteback =>
        !string.IsNullOrWhiteSpace(JournalLog) ||
        Flow is not null ||
        Effects.Count > 0;
}

public sealed record BattleResultFlowPreview(
    string Type,
    InteractionFlowKind Kind,
    string TargetId,
    string TargetName,
    string? Message);

public sealed record BattleResultEffectPreview(
    string Type,
    string TargetId,
    string TargetName,
    int Amount,
    bool ClampSpendToAvailable);

public sealed record BattleEncounterResultPreviewCoverage(
    int EncounterCount,
    int FullyConfiguredCount,
    int MissingProjectionCount,
    int ProjectionWithoutWritebackCount,
    IReadOnlyList<BattleEncounterResultPreviewIssue> Issues)
{
    public int IssueCount => Issues.Count;

    public int ReferenceIssueCount => Issues.Count(static issue => IsReferenceIssueStatus(issue.Status));

    public bool IsComplete => IssueCount == 0;

    private static bool IsReferenceIssueStatus(string status) =>
        string.Equals(status, BattleEncounterResultPreviewService.StatusMissingItemReference, StringComparison.Ordinal) ||
        string.Equals(status, BattleEncounterResultPreviewService.StatusMissingFlowTarget, StringComparison.Ordinal) ||
        string.Equals(status, BattleEncounterResultPreviewService.StatusMissingFlowReference, StringComparison.Ordinal);
}

public sealed record BattleEncounterResultPreviewIssue(
    string EncounterId,
    string EncounterName,
    string BattleId,
    string BattleName,
    string Outcome,
    string Status)
{
    public string Detail { get; init; } = "";
}

public sealed class BattleEncounterResultPreviewService
{
    public const string StatusConfigured = "configured";
    public const string StatusMissingProjection = "missing_projection";
    public const string StatusProjectionWithoutWriteback = "projection_without_writeback";
    public const string StatusMissingItemReference = "missing_item_reference";
    public const string StatusMissingFlowTarget = "missing_flow_target";
    public const string StatusMissingFlowReference = "missing_flow_reference";

    private static readonly IReadOnlyList<string> PreviewOutcomeOrder =
    [
        BattleResultProjectionOutcomes.Win,
        BattleResultProjectionOutcomes.Lose,
        BattleResultProjectionOutcomes.Timeout,
    ];

    private readonly BattleEncounterService _encounters;
    private readonly IBattleContent _battleContent;
    private readonly IWorldContent _worldContent;
    private readonly IStoryContent _storyContent;
    private readonly IShopContent _shopContent;
    private readonly IItemContent _itemContent;

    // 需要 5 个既有内容端口：battles/encounters、maps、story segments、shops、items。
    // 每个端口都比总仓储窄，且不新增公共接口。
    public BattleEncounterResultPreviewService(
        BattleEncounterService encounters,
        IBattleContent battleContent,
        IWorldContent worldContent,
        IStoryContent storyContent,
        IShopContent shopContent,
        IItemContent itemContent)
    {
        ArgumentNullException.ThrowIfNull(encounters);
        ArgumentNullException.ThrowIfNull(battleContent);
        ArgumentNullException.ThrowIfNull(worldContent);
        ArgumentNullException.ThrowIfNull(storyContent);
        ArgumentNullException.ThrowIfNull(shopContent);
        ArgumentNullException.ThrowIfNull(itemContent);
        _encounters = encounters;
        _battleContent = battleContent;
        _worldContent = worldContent;
        _storyContent = storyContent;
        _shopContent = shopContent;
        _itemContent = itemContent;
    }

    public IReadOnlyList<BattleEncounterResultPreview> GetPreviews() =>
        _battleContent.GetBattleEncounters()
            .OrderBy(static encounter => encounter.Id, StringComparer.Ordinal)
            .Select(encounter => GetPreview(_encounters.Resolve(encounter.Id)))
            .ToArray();

    public BattleEncounterResultPreviewCoverage GetCoverage()
    {
        var previews = GetPreviews();
        var projectionIssues = previews
            .SelectMany(static preview =>
                preview.Outcomes
                    .Where(static outcome =>
                        !outcome.HasProjection ||
                        string.Equals(
                            outcome.Status,
                            StatusProjectionWithoutWriteback,
                            StringComparison.Ordinal))
                    .Select(outcome => new BattleEncounterResultPreviewIssue(
                        preview.EncounterId,
                        preview.EncounterName,
                        preview.BattleId,
                        preview.BattleName,
                        outcome.Outcome,
                        outcome.Status)))
            .ToArray();
        var referenceIssues = previews
            .SelectMany(preview => BuildReferenceIssues(_encounters.Resolve(preview.EncounterId)))
            .ToArray();
        var issues = projectionIssues.Concat(referenceIssues).ToArray();
        var issueEncounterIds = issues
            .Select(static issue => issue.EncounterId)
            .ToHashSet(StringComparer.Ordinal);

        return new BattleEncounterResultPreviewCoverage(
            previews.Count,
            previews.Count(preview =>
                preview.Outcomes.All(static outcome =>
                    string.Equals(outcome.Status, StatusConfigured, StringComparison.Ordinal)) &&
                !issueEncounterIds.Contains(preview.EncounterId)),
            issues.Count(static issue =>
                string.Equals(issue.Status, StatusMissingProjection, StringComparison.Ordinal)),
            issues.Count(static issue =>
                string.Equals(issue.Status, StatusProjectionWithoutWriteback, StringComparison.Ordinal)),
            issues);
    }

    public BattleEncounterResultPreview GetPreview(string encounterOrBattleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterOrBattleId);
        return GetPreview(_encounters.Resolve(encounterOrBattleId));
    }

    public BattleEncounterResultPreview GetPreview(BattleEncounterRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new BattleEncounterResultPreview(
            request.EncounterId,
            ResolveEncounterName(request.Encounter),
            request.BattleId,
            ResolveBattleName(request.Battle),
            PreviewOutcomeOrder
                .Select(outcome => BuildOutcomePreview(request.Encounter, outcome))
                .ToArray());
    }

    public BattleEncounterOutcomePreview GetOutcomePreview(
        string encounterOrBattleId,
        string outcome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterOrBattleId);
        return GetOutcomePreview(_encounters.Resolve(encounterOrBattleId), outcome);
    }

    public BattleEncounterOutcomePreview GetOutcomePreview(
        BattleEncounterRequest request,
        string outcome)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalizedOutcome = BattleResultProjectionOutcomes.Normalize(outcome);
        if (!BattleResultProjectionOutcomes.IsKnown(normalizedOutcome))
        {
            throw new InvalidOperationException($"Unsupported battle encounter outcome '{outcome}'.");
        }

        return BuildOutcomePreview(request.Encounter, normalizedOutcome);
    }

    private BattleEncounterOutcomePreview BuildOutcomePreview(
        BattleEncounterDefinition encounter,
        string outcome)
    {
        var projection = encounter.ResultProjections.FirstOrDefault(candidate =>
            string.Equals(
                BattleResultProjectionOutcomes.Normalize(candidate.Outcome),
                outcome,
                StringComparison.Ordinal));
        if (projection is null)
        {
            return new BattleEncounterOutcomePreview(
                outcome,
                HasProjection: false,
                Status: StatusMissingProjection,
                JournalLog: null,
                Flow: null,
                Effects: []);
        }

        return new BattleEncounterOutcomePreview(
            outcome,
            HasProjection: true,
            Status: projection.Effects.Count == 0 &&
                projection.Flow is null &&
                string.IsNullOrWhiteSpace(projection.JournalLog)
                    ? StatusProjectionWithoutWriteback
                    : StatusConfigured,
            string.IsNullOrWhiteSpace(projection.JournalLog) ? null : projection.JournalLog,
            projection.Flow is null ? null : BuildFlowPreview(projection.Flow),
            projection.Effects.Select(BuildEffectPreview).ToArray());
    }

    private BattleResultFlowPreview BuildFlowPreview(InteractionFlowDefinition flow)
    {
        var type = InteractionFlowTypes.Normalize(flow.Type);
        var kind = InteractionFlowTypes.ResolveKind(type);
        var targetId = string.IsNullOrWhiteSpace(flow.TargetId) ? "" : flow.TargetId.Trim();
        return new BattleResultFlowPreview(
            type,
            kind,
            targetId,
            ResolveFlowTargetName(kind, targetId),
            flow.Message);
    }

    private BattleResultEffectPreview BuildEffectPreview(
        BattleResultProjectionEffectDefinition effect) =>
        effect switch
        {
            BattleResultCurrencyEffectDefinition currency =>
                new BattleResultEffectPreview(
                    "currency",
                    BattleResultProjectionCurrencies.Normalize(currency.Currency),
                    ResolveCurrencyName(currency.Currency),
                    currency.Amount,
                    currency.ClampSpendToAvailable),

            BattleResultItemEffectDefinition item =>
                new BattleResultEffectPreview(
                    "item",
                    item.ItemId,
                    ResolveItemName(item.ItemId),
                    item.Quantity,
                    ClampSpendToAvailable: false),

            BattleResultSetStoryFlagEffectDefinition flag =>
                new BattleResultEffectPreview(
                    "set_flag",
                    flag.Flag,
                    flag.Flag,
                    Amount: 1,
                    ClampSpendToAvailable: false),

            BattleResultClearStoryFlagEffectDefinition flag =>
                new BattleResultEffectPreview(
                    "clear_flag",
                    flag.Flag,
                    flag.Flag,
                    Amount: 1,
                    ClampSpendToAvailable: false),

            _ => throw new InvalidOperationException(
                $"Unsupported battle result projection effect '{effect.GetType().Name}'."),
        };

    private IReadOnlyList<BattleEncounterResultPreviewIssue> BuildReferenceIssues(BattleEncounterRequest request)
    {
        var issues = new List<BattleEncounterResultPreviewIssue>();
        foreach (var projection in request.Encounter.ResultProjections)
        {
            var outcome = BattleResultProjectionOutcomes.Normalize(projection.Outcome);
            if (string.IsNullOrWhiteSpace(outcome))
            {
                outcome = projection.Outcome;
            }

            if (projection.Flow is { } flow &&
                TryResolveFlowReferenceIssue(flow, out var flowStatus, out var flowDetail))
            {
                issues.Add(CreateIssue(request, outcome, flowStatus, flowDetail));
            }

            foreach (var effect in projection.Effects)
            {
                if (effect is BattleResultItemEffectDefinition item &&
                    (string.IsNullOrWhiteSpace(item.ItemId) ||
                        !_itemContent.TryGetItem(item.ItemId, out _)))
                {
                    issues.Add(CreateIssue(
                        request,
                        outcome,
                        StatusMissingItemReference,
                        $"item:{item.ItemId}"));
                }
            }
        }

        return issues;
    }

    private bool TryResolveFlowReferenceIssue(
        InteractionFlowDefinition flow,
        out string status,
        out string detail)
    {
        var type = InteractionFlowTypes.Normalize(flow.Type);
        var kind = InteractionFlowTypes.ResolveKind(type);
        var targetId = string.IsNullOrWhiteSpace(flow.TargetId) ? "" : flow.TargetId.Trim();
        status = "";
        detail = "";

        if (!InteractionFlowTypes.RequiresTarget(kind))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(targetId))
        {
            status = StatusMissingFlowTarget;
            detail = $"flow:{type}";
            return true;
        }

        var exists = kind switch
        {
            InteractionFlowKind.Map => _worldContent.TryGetMap(targetId, out _),
            InteractionFlowKind.Story => _storyContent.TryGetStorySegment(targetId, out _),
            InteractionFlowKind.Shop => _shopContent.TryGetShop(targetId, out _),
            InteractionFlowKind.Battle => _battleContent.TryGetBattleEncounter(targetId, out _),
            _ => true,
        };
        if (exists)
        {
            return false;
        }

        status = StatusMissingFlowReference;
        detail = $"flow:{type}:{targetId}";
        return true;
    }

    private static BattleEncounterResultPreviewIssue CreateIssue(
        BattleEncounterRequest request,
        string outcome,
        string status,
        string detail) =>
        new(
            request.EncounterId,
            ResolveEncounterName(request.Encounter),
            request.BattleId,
            ResolveBattleName(request.Battle),
            outcome,
            status)
        {
            Detail = detail,
        };

    private string ResolveFlowTargetName(InteractionFlowKind kind, string targetId)
    {
        if (string.IsNullOrWhiteSpace(targetId))
        {
            return "";
        }

        return kind switch
        {
            InteractionFlowKind.Map when _worldContent.TryGetMap(targetId, out var map) => map.Name,
            InteractionFlowKind.Story when _storyContent.TryGetStorySegment(targetId, out var story) => story.Segment.Name,
            InteractionFlowKind.Shop when _shopContent.TryGetShop(targetId, out var shop) => shop.Name,
            InteractionFlowKind.Battle when _battleContent.TryGetBattleEncounter(targetId, out var encounter) =>
                ResolveEncounterName(encounter),
            _ => targetId,
        };
    }

    private string ResolveItemName(string itemId) =>
        _itemContent.TryGetItem(itemId, out var item) ? item.Name : itemId;

    private static string ResolveCurrencyName(string currency) =>
        BattleResultProjectionCurrencies.Normalize(currency) switch
        {
            BattleResultProjectionCurrencies.Silver => "silver",
            BattleResultProjectionCurrencies.Gold => "gold",
            _ => currency,
        };

    private static string ResolveEncounterName(BattleEncounterDefinition encounter) =>
        string.IsNullOrWhiteSpace(encounter.Name) ? encounter.Id : encounter.Name;

    private static string ResolveBattleName(BattleDefinition battle) =>
        string.IsNullOrWhiteSpace(battle.Name) ? battle.Id : battle.Name;
}
