using Game.Core.Story;

namespace Game.Application;

internal sealed class StoryStatePredicates
{
    private readonly GameSession _session;

    public StoryStatePredicates(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    [GamePredicate("always")]
    private static bool Always() => true;

    [GamePredicate("should_finish")]
    private bool ShouldFinish(string storyId) => _session.State.Story.IsStoryCompleted(storyId);

    [GamePredicate("should_not_finish")]
    private bool ShouldNotFinish(string storyId) => !_session.State.Story.IsStoryCompleted(storyId);

    [GamePredicate("beat_completed", "story_beat_completed")]
    private bool StoryBeatCompleted(string beatId) => HasFlag(StoryBeatStateKeys.CompletedFlag(beatId));

    [GamePredicate("beat_not_completed", "story_beat_not_completed")]
    private bool StoryBeatNotCompleted(string beatId) => !StoryBeatCompleted(beatId);

    [GamePredicate("follow_story")]
    private bool FollowStory(string storyId) =>
        string.Equals(_session.State.Story.LastStoryId, storyId, StringComparison.Ordinal);

    [GamePredicate("has_time_key")]
    private bool HasTimeKey(string key) => _session.State.Story.HasTimeKey(key);

    [GamePredicate("not_has_time_key")]
    private bool NotHasTimeKey(string key) => !_session.State.Story.HasTimeKey(key);

    [GamePredicate("has_flag")]
    private bool HasFlag(string flagName) =>
        _session.State.Story.TryGetVariable(flagName, out var value) &&
        value.Kind == ExprValueKind.Boolean &&
        value.Boolean;

    [GamePredicate("not_has_flag")]
    private bool NotHasFlag(string flagName) => !HasFlag(flagName);

    [GamePredicate("in_newbie_task")]
    // Newbie task state is not modeled yet; keep related map events disabled until it has real state.
    private static bool InNewbieTask() => false;

    internal void RegisterPredicates(GamePredicateBinder binder)
    {
        var owner = typeof(StoryStatePredicates).FullName!;
        binder
            .RegisterZeroArg(["always"], owner, nameof(Always), Always)
            .RegisterStringPredicate(["should_finish"], owner, nameof(ShouldFinish), "storyId", ShouldFinish)
            .RegisterStringPredicate(["should_not_finish"], owner, nameof(ShouldNotFinish), "storyId", ShouldNotFinish)
            .RegisterStringPredicate(["beat_completed", "story_beat_completed"], owner, nameof(StoryBeatCompleted), "beatId", StoryBeatCompleted)
            .RegisterStringPredicate(["beat_not_completed", "story_beat_not_completed"], owner, nameof(StoryBeatNotCompleted), "beatId", StoryBeatNotCompleted)
            .RegisterStringPredicate(["follow_story"], owner, nameof(FollowStory), "storyId", FollowStory)
            .RegisterStringPredicate(["has_time_key"], owner, nameof(HasTimeKey), "key", HasTimeKey)
            .RegisterStringPredicate(["not_has_time_key"], owner, nameof(NotHasTimeKey), "key", NotHasTimeKey)
            .RegisterStringPredicate(["has_flag"], owner, nameof(HasFlag), "flagName", HasFlag)
            .RegisterStringPredicate(["not_has_flag"], owner, nameof(NotHasFlag), "flagName", NotHasFlag)
            .RegisterZeroArg(["in_newbie_task"], owner, nameof(InNewbieTask), InNewbieTask);
    }
}
