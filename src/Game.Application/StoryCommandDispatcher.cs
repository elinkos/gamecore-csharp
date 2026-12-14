using Game.Core.Story;

namespace Game.Application;

public sealed class StoryCommandDispatcher
{
    private readonly IRpgStoryHost _host;
    private readonly StoryCommandBinder _binder;

    internal static IReadOnlyList<Type> CommandLibraryTypes { get; } =
    [
        typeof(StoryStateCommands),
        typeof(StoryRomanceCommands),
		typeof(StoryZhaoyeCampaignCommands),
        typeof(StoryEndingCommands),
        typeof(StoryCharacterCommands),
        typeof(StorySpecialFlowCommands),
    ];

    public StoryCommandDispatcher(GameSession session, IRpgStoryHost host)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);

        _host = host;
        _binder = CreateBinder(session, host);
    }

    public IReadOnlyDictionary<string, StoryInvocationDescriptor> Descriptors => _binder.Descriptors;

    public ValueTask<StoryCommandResult> ExecuteCommandAsync(
        string name,
        IReadOnlyList<ExprValue> args,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(args);

        if (_binder.TryExecute(name, args, cancellationToken, out var result))
        {
            return result;
        }

        return _host.ExecuteCommandAsync(name, args, cancellationToken);
    }

    private static StoryCommandBinder CreateBinder(GameSession session, IRpgStoryHost host)
    {
        var binder = new StoryCommandBinder();
        new StoryStateCommands(session, host).RegisterCommands(binder);
        new StoryRomanceCommands(session).RegisterCommands(binder);
        new StoryZhaoyeCampaignCommands(session).RegisterCommands(binder);
        new StoryEndingCommands(session).RegisterCommands(binder);
        new StoryCharacterCommands(session).RegisterCommands(binder);
        new StorySpecialFlowCommands(session, host).RegisterCommands(binder);
        return binder;
    }
}
