using Game.Foundation.Abstractions;
using Game.Core.Model;

namespace Game.Application.Composition;

public sealed class WorldModuleContext
{
    public WorldModuleContext(
        GameState state,
        IWorldContent content,
        GameConfig config,
        SessionEvents events)
    {
        State = state ?? throw new ArgumentNullException(nameof(state));
        Content = content ?? throw new ArgumentNullException(nameof(content));
        Config = config ?? throw new ArgumentNullException(nameof(config));
        Events = events ?? throw new ArgumentNullException(nameof(events));
    }

    public GameState State { get; private set; }
    public IWorldContent Content { get; }
    public GameConfig Config { get; }
    public SessionEvents Events { get; }

    internal void ReplaceState(GameState state) => State = state ?? throw new ArgumentNullException(nameof(state));
}
