using Game.Core.Romance;
using Game.Core.Story;

namespace Game.Application;

internal sealed class StoryRomanceCommands
{
    private readonly GameSession _session;

    public StoryRomanceCommands(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    [StoryCommand("romance_affection", "romance_haogan")]
    private ValueTask ChangeAffectionAsync(string targetId, int delta)
    {
        _session.RomanceService.ChangeAffection(targetId, delta);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("romance_trust")]
    private ValueTask ChangeTrustAsync(string targetId, int delta)
    {
        _session.RomanceService.ChangeTrust(targetId, delta);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("romance_jealousy")]
    private ValueTask ChangeJealousyAsync(string targetId, int delta)
    {
        _session.RomanceService.ChangeJealousy(targetId, delta);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("romance_stage")]
    private ValueTask SetStageAsync(string targetId, string stageId)
    {
        _session.RomanceService.SetStage(targetId, RomanceStageIds.Parse(stageId));
        return ValueTask.CompletedTask;
    }

    [StoryCommand("romance_lock")]
    private ValueTask LockAsync(string targetId)
    {
        _session.RomanceService.SetStage(targetId, RomanceStage.Locked);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("romance_break")]
    private ValueTask BreakAsync(string targetId)
    {
        _session.RomanceService.SetStage(targetId, RomanceStage.Broken);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("romance_candidate")]
    private ValueTask CandidateAsync(string targetId)
    {
        _session.RomanceService.SetStage(targetId, RomanceStage.EndingCandidate);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("romance_flag")]
    private ValueTask SetFlagAsync(string targetId, string flag)
    {
        _session.RomanceService.SetFlag(targetId, flag);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("clear_romance_flag")]
    private ValueTask ClearFlagAsync(string targetId, string flag)
    {
        _session.RomanceService.ClearFlag(targetId, flag);
        return ValueTask.CompletedTask;
    }

    internal void RegisterCommands(StoryCommandBinder binder)
    {
        var owner = typeof(StoryRomanceCommands).FullName!;
        binder
            .RegisterStringInt32Command(["romance_affection", "romance_haogan"], owner, nameof(ChangeAffectionAsync), "targetId", "delta", ChangeAffectionAsync)
            .RegisterStringInt32Command(["romance_trust"], owner, nameof(ChangeTrustAsync), "targetId", "delta", ChangeTrustAsync)
            .RegisterStringInt32Command(["romance_jealousy"], owner, nameof(ChangeJealousyAsync), "targetId", "delta", ChangeJealousyAsync)
            .RegisterStringStringCommand(["romance_stage"], owner, nameof(SetStageAsync), "targetId", "stageId", SetStageAsync)
            .RegisterStringCommand(["romance_lock"], owner, nameof(LockAsync), "targetId", LockAsync)
            .RegisterStringCommand(["romance_break"], owner, nameof(BreakAsync), "targetId", BreakAsync)
            .RegisterStringCommand(["romance_candidate"], owner, nameof(CandidateAsync), "targetId", CandidateAsync)
            .RegisterStringStringCommand(["romance_flag"], owner, nameof(SetFlagAsync), "targetId", "flag", SetFlagAsync)
            .RegisterStringStringCommand(["clear_romance_flag"], owner, nameof(ClearFlagAsync), "targetId", "flag", ClearFlagAsync);
    }
}
