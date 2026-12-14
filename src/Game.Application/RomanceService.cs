using Game.Core.Romance;

namespace Game.Application;

public sealed class RomanceService
{
    private readonly GameSession _session;

    public RomanceService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private RomanceState State => _session.State.Romance;

    public RomanceTargetState GetOrCreateTarget(string targetId) =>
        State.GetOrCreateTarget(targetId);

    public int GetAffection(string targetId) => State.GetAffection(targetId);

    public int GetTrust(string targetId) => State.GetTrust(targetId);

    public int GetJealousy(string targetId) => State.GetJealousy(targetId);

    public RomanceStage GetStage(string targetId) => State.GetStage(targetId);

    public bool HasFlag(string targetId, string flag) => State.HasFlag(targetId, flag);

    public void ChangeAffection(string targetId, int delta)
    {
        State.ChangeAffection(targetId, delta);
        PublishChanged(targetId);
    }

    public void ChangeTrust(string targetId, int delta)
    {
        State.ChangeTrust(targetId, delta);
        PublishChanged(targetId);
    }

    public void ChangeJealousy(string targetId, int delta)
    {
        State.ChangeJealousy(targetId, delta);
        PublishChanged(targetId);
    }

    public void SetStage(string targetId, RomanceStage stage)
    {
        State.SetStage(targetId, stage);
        PublishChanged(targetId);
    }

    public void SetFlag(string targetId, string flag)
    {
        State.SetFlag(targetId, flag);
        PublishChanged(targetId);
    }

    public void ClearFlag(string targetId, string flag)
    {
        State.ClearFlag(targetId, flag);
        PublishChanged(targetId);
    }

    public IReadOnlyList<RomanceTargetState> GetEndingCandidates(int minAffection = 700) =>
        State.GetEndingCandidates(minAffection);

    public bool HasConflict(int minAffection = 650, RomanceStage minStage = RomanceStage.Intimate) =>
        State.HasConflict(minAffection, minStage);

    private void PublishChanged(string targetId) =>
        _session.Events.Publish(new RomanceChangedEvent(RomanceState.NormalizeId(targetId)));
}
