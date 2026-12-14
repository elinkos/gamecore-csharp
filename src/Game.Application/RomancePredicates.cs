using Game.Core.Romance;
using Game.Core.Story;

namespace Game.Application;

internal sealed class RomancePredicates
{
    private readonly GameSession _session;

    public RomancePredicates(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    [GamePredicate("romance_affection_at_least", "romance_haogan_more_than")]
    private bool AffectionAtLeast(string targetId, int threshold) =>
        _session.State.Romance.GetAffection(targetId) >= threshold;

    [GamePredicate("romance_affection_less_than", "romance_haogan_less_than")]
    private bool AffectionLessThan(string targetId, int threshold) =>
        _session.State.Romance.GetAffection(targetId) < threshold;

    [GamePredicate("romance_trust_at_least")]
    private bool TrustAtLeast(string targetId, int threshold) =>
        _session.State.Romance.GetTrust(targetId) >= threshold;

    [GamePredicate("romance_jealousy_at_least")]
    private bool JealousyAtLeast(string targetId, int threshold) =>
        _session.State.Romance.GetJealousy(targetId) >= threshold;

    [GamePredicate("romance_stage")]
    private bool StageIs(string targetId, string stageId) =>
        _session.State.Romance.GetStage(targetId) == RomanceStageIds.Parse(stageId);

    [GamePredicate("romance_stage_at_least")]
    private bool StageAtLeast(string targetId, string stageId) =>
        _session.State.Romance.GetStage(targetId) >= RomanceStageIds.Parse(stageId);

    [GamePredicate("romance_locked")]
    private bool Locked(string targetId) =>
        _session.State.Romance.GetStage(targetId) is RomanceStage.Locked or RomanceStage.EndingCandidate;

    [GamePredicate("romance_broken")]
    private bool Broken(string targetId) =>
        _session.State.Romance.GetStage(targetId) == RomanceStage.Broken;

    [GamePredicate("romance_flag")]
    private bool Flag(string targetId, string flag) =>
        _session.State.Romance.HasFlag(targetId, flag);

    [GamePredicate("romance_conflict_ready")]
    private bool ConflictReady(params ExprValue[] args)
    {
        var minAffection = args.Length >= 1
            ? args[0].AsInt32("Invocation 'romance_conflict_ready' argument 'minAffection'")
            : 650;
        var minStage = args.Length >= 2
            ? RomanceStageIds.Parse(args[1].AsString("Invocation 'romance_conflict_ready' argument 'minStage'"))
            : RomanceStage.Intimate;
        if (args.Length > 2)
        {
            throw new InvalidOperationException("Invocation 'romance_conflict_ready' requires at most 'minAffection, minStage'.");
        }

        return _session.State.Romance.HasConflict(minAffection, minStage);
    }

    [GamePredicate("romance_ending_candidate")]
    private bool EndingCandidate(string targetId, int minAffection = 700) =>
        _session.State.Romance.GetEndingCandidates(minAffection)
            .Any(target => string.Equals(target.TargetId, targetId, StringComparison.Ordinal));

    internal void RegisterPredicates(GamePredicateBinder binder)
    {
        var owner = typeof(RomancePredicates).FullName!;
        binder
            .RegisterStringInt32Predicate(["romance_affection_at_least", "romance_haogan_more_than"], owner, nameof(AffectionAtLeast), "targetId", "threshold", AffectionAtLeast)
            .RegisterStringInt32Predicate(["romance_affection_less_than", "romance_haogan_less_than"], owner, nameof(AffectionLessThan), "targetId", "threshold", AffectionLessThan)
            .RegisterStringInt32Predicate(["romance_trust_at_least"], owner, nameof(TrustAtLeast), "targetId", "threshold", TrustAtLeast)
            .RegisterStringInt32Predicate(["romance_jealousy_at_least"], owner, nameof(JealousyAtLeast), "targetId", "threshold", JealousyAtLeast)
            .RegisterStringStringPredicate(["romance_stage"], owner, nameof(StageIs), "targetId", "stageId", StageIs)
            .RegisterStringStringPredicate(["romance_stage_at_least"], owner, nameof(StageAtLeast), "targetId", "stageId", StageAtLeast)
            .RegisterStringPredicate(["romance_locked"], owner, nameof(Locked), "targetId", Locked)
            .RegisterStringPredicate(["romance_broken"], owner, nameof(Broken), "targetId", Broken)
            .RegisterStringStringPredicate(["romance_flag"], owner, nameof(Flag), "targetId", "flag", Flag)
            .RegisterVariadicAnyPredicate(["romance_conflict_ready"], owner, nameof(ConflictReady), "args", ConflictReady)
            .RegisterStringOptionalInt32Predicate(["romance_ending_candidate"], owner, nameof(EndingCandidate), "targetId", "minAffection", 700, EndingCandidate);
    }
}
