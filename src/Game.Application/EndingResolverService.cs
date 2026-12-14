using Game.Core.Ending;
using Game.Core.Romance;
using Game.Core.Story;

namespace Game.Application;

public sealed class EndingResolverService
{
    private readonly GameSession _session;

    public EndingResolverService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public EndingDefinition? ResolveBestEnding() =>
        ResolveBestEnding(_session.ContentRepository.GetEndings());

    public EndingDefinition? ResolveBestEnding(IEnumerable<EndingDefinition> endings)
    {
        ArgumentNullException.ThrowIfNull(endings);

        return endings
            .OrderByDescending(static ending => ending.Priority)
            .ThenBy(static ending => ending.Id, StringComparer.Ordinal)
            .FirstOrDefault(IsSatisfied);
    }

    public bool IsSatisfied(EndingDefinition ending)
    {
        ArgumentNullException.ThrowIfNull(ending);
        return ending.Conditions.Count == 0 || ending.Conditions.All(IsConditionSatisfied);
    }

    private bool IsConditionSatisfied(EndingConditionDefinition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);

        var satisfied = condition.Type.Trim().ToLowerInvariant() switch
        {
            EndingConditionTypes.Always => true,
            EndingConditionTypes.StoryFlag => HasStoryFlag(condition.Value),
            EndingConditionTypes.QuestCompleted => _session.State.Quests.CompletedQuestIds.Contains(condition.Value),
            EndingConditionTypes.BeatCompleted => HasStoryFlag(StoryBeatStateKeys.CompletedFlag(condition.Value)),
            EndingConditionTypes.RomanceAffectionAtLeast =>
                _session.State.Romance.GetAffection(condition.TargetId) >= condition.Threshold,
            EndingConditionTypes.RomanceTrustAtLeast =>
                _session.State.Romance.GetTrust(condition.TargetId) >= condition.Threshold,
            EndingConditionTypes.RomanceJealousyAtLeast =>
                _session.State.Romance.GetJealousy(condition.TargetId) >= condition.Threshold,
            EndingConditionTypes.RomanceStage =>
                _session.State.Romance.GetStage(condition.TargetId) == RomanceStageIds.Parse(condition.Value),
            EndingConditionTypes.RomanceStageAtLeast =>
                _session.State.Romance.GetStage(condition.TargetId) >= RomanceStageIds.Parse(condition.Value),
            EndingConditionTypes.RomanceFlag =>
                _session.State.Romance.HasFlag(condition.TargetId, condition.Value),
            EndingConditionTypes.RomanceLocked =>
                _session.State.Romance.GetStage(condition.TargetId) is RomanceStage.Locked or RomanceStage.EndingCandidate,
            EndingConditionTypes.RomanceBroken =>
                _session.State.Romance.GetStage(condition.TargetId) == RomanceStage.Broken,
            EndingConditionTypes.RomanceConflictReady =>
                _session.State.Romance.HasConflict(
                    condition.Threshold <= 0 ? 650 : condition.Threshold,
                    string.IsNullOrWhiteSpace(condition.Value)
                        ? RomanceStage.Intimate
                        : RomanceStageIds.Parse(condition.Value)),
            EndingConditionTypes.MoralityAtLeast =>
                _session.State.Adventure.Morality >= condition.Threshold,
            EndingConditionTypes.MoralityLessThan =>
                _session.State.Adventure.Morality < condition.Threshold,
            var unknown => throw new InvalidOperationException($"Unsupported ending condition type '{unknown}'."),
        };

        return condition.Invert ? !satisfied : satisfied;
    }

    private bool HasStoryFlag(string flagName) =>
        !string.IsNullOrWhiteSpace(flagName) &&
        _session.State.Story.TryGetVariable(flagName, out var value) &&
        value.Kind == ExprValueKind.Boolean &&
        value.Boolean;
}
