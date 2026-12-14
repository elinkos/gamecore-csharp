using Game.Core.Story;

namespace Game.Application;

internal sealed class StoryEndingCommands
{
    private readonly GameSession _session;

    public StoryEndingCommands(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    [StoryCommand("resolve_ending")]
    private StoryCommandResult ResolveEnding(string fallbackSegmentId = "")
    {
        var ending = _session.EndingResolverService.ResolveBestEnding();
        if (ending is not null)
        {
            _session.State.Story.SetVariable("ending_id", ExprValue.FromString(ending.Id));
            _session.State.Story.SetVariable("ending_type", ExprValue.FromString(ending.Type.ToString()));
            _session.Events.Publish(new StoryStateChangedEvent());

            if (!string.IsNullOrWhiteSpace(ending.SegmentId))
            {
                return StoryCommandResult.Jump(ending.SegmentId);
            }
        }

        return string.IsNullOrWhiteSpace(fallbackSegmentId)
            ? StoryCommandResult.None
            : StoryCommandResult.Jump(fallbackSegmentId);
    }

    internal void RegisterCommands(StoryCommandBinder binder)
    {
        var owner = typeof(StoryEndingCommands).FullName!;
        binder.Register(
            "resolve_ending",
            owner,
            nameof(ResolveEnding),
            [StoryInvocationParameterDescriptor.OptionalValue("fallbackSegmentId", StoryInvocationParameterType.String)],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                var fallbackSegmentId = reader.NextOptionalString("fallbackSegmentId", "");
                reader.EnsureConsumed();
                return ValueTask.FromResult(ResolveEnding(fallbackSegmentId));
            });
    }
}
