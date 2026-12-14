using Game.Core.Ending;
using Game.Core.Romance;

namespace Game.Application;

public sealed record RomanceDiagnosticReport(
    IReadOnlyList<RomanceTargetDiagnostic> Targets,
    IReadOnlyList<RomanceEndingCandidateDiagnostic> EndingCandidates,
    RomanceEndingCandidateDiagnostic? ResolvedEnding,
    bool ConflictReady,
    int ConflictTargetCount,
    int MaxJealousy,
    string ConflictRisk);

public sealed record RomanceTargetDiagnostic(
    string TargetId,
    string DisplayName,
    int Affection,
    int Trust,
    int Jealousy,
    string Stage,
    bool EndingCandidate,
    bool Broken,
    IReadOnlyList<string> Flags);

public sealed record RomanceEndingCandidateDiagnostic(
    string EndingId,
    string Name,
    EndingType Type,
    int Priority,
    string SegmentId,
    bool Satisfied);

public sealed class RomanceDiagnosticService
{
    private const int DefaultConflictMinAffection = 650;
    private const RomanceStage DefaultConflictMinStage = RomanceStage.Intimate;

    private readonly GameSession _session;

    public RomanceDiagnosticService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public RomanceDiagnosticReport BuildReport(
        int minConflictAffection = DefaultConflictMinAffection,
        RomanceStage minConflictStage = DefaultConflictMinStage)
    {
        var romance = _session.State.Romance;
        var targets = romance.Targets.Values
            .OrderByDescending(static target => target.Affection)
            .ThenByDescending(static target => target.Trust)
            .ThenBy(static target => target.Jealousy)
            .ThenBy(static target => target.TargetId, StringComparer.Ordinal)
            .Select(BuildTargetDiagnostic)
            .ToArray();

        var endings = _session.ContentRepository.GetEndings()
            .OrderByDescending(static ending => ending.Priority)
            .ThenBy(static ending => ending.Id, StringComparer.Ordinal)
            .Select(ending => new RomanceEndingCandidateDiagnostic(
                ending.Id,
                string.IsNullOrWhiteSpace(ending.Name) ? ending.Id : ending.Name,
                ending.Type,
                ending.Priority,
                ending.SegmentId,
                _session.EndingResolverService.IsSatisfied(ending)))
            .ToArray();

        var conflictTargetCount = romance.Targets.Values.Count(target =>
            target.Stage != RomanceStage.Broken &&
            target.Stage >= minConflictStage &&
            target.Affection >= minConflictAffection);
        var maxJealousy = romance.Targets.Values
            .Select(static target => target.Jealousy)
            .DefaultIfEmpty(0)
            .Max();
        var conflictReady = conflictTargetCount >= 2;

        return new RomanceDiagnosticReport(
            targets,
            endings,
            endings.FirstOrDefault(static ending => ending.Satisfied),
            conflictReady,
            conflictTargetCount,
            maxJealousy,
            ResolveConflictRisk(conflictReady, maxJealousy));
    }

    private RomanceTargetDiagnostic BuildTargetDiagnostic(RomanceTargetState target) =>
        new(
            target.TargetId,
            ResolveTargetDisplayName(target.TargetId),
            target.Affection,
            target.Trust,
            target.Jealousy,
            RomanceStageIds.ToId(target.Stage),
            target.Stage is RomanceStage.Locked or RomanceStage.EndingCandidate,
            target.Stage == RomanceStage.Broken,
            target.Flags.OrderBy(static flag => flag, StringComparer.Ordinal).ToArray());

    private string ResolveTargetDisplayName(string targetId)
    {
        if (_session.ContentRepository.TryGetCharacter(targetId, out var character))
        {
            return string.IsNullOrWhiteSpace(character.Name) ? targetId : character.Name;
        }

        if (_session.ContentRepository.TryGetWorldNpc(targetId, out var npc))
        {
            return string.IsNullOrWhiteSpace(npc.Name) ? targetId : npc.Name;
        }

        return targetId;
    }

    private static string ResolveConflictRisk(bool conflictReady, int maxJealousy)
    {
        if (conflictReady && maxJealousy >= 250)
        {
            return "critical";
        }

        if (conflictReady)
        {
            return "ready";
        }

        if (maxJealousy >= 250)
        {
            return "jealousy_high";
        }

        return "low";
    }
}
