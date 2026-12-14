namespace Game.Core.Model;

public sealed class WorldRuntimeState
{
    public LocationState Location { get; private set; } = new();
    public MapEventProgressState MapEventProgress { get; private set; } = new();
    public MudSessionState MudSession { get; private set; } = new();
    public WorldMapState WorldMap { get; private set; } = new();
    public WorldInteractionState Interactions { get; private set; } = new();
    public WorldTriggerState Triggers { get; private set; } = new();

    public void SetLocation(LocationState location) =>
        Location = location ?? throw new ArgumentNullException(nameof(location));

    public void SetMapEventProgress(MapEventProgressState progress) =>
        MapEventProgress = progress ?? throw new ArgumentNullException(nameof(progress));

    public void SetMudSession(MudSessionState session) =>
        MudSession = session ?? throw new ArgumentNullException(nameof(session));

    public void SetWorldMap(WorldMapState map) =>
        WorldMap = map ?? throw new ArgumentNullException(nameof(map));

    public void SetInteractions(WorldInteractionState interactions) =>
        Interactions = interactions ?? throw new ArgumentNullException(nameof(interactions));

    public void SetTriggers(WorldTriggerState triggers) =>
        Triggers = triggers ?? throw new ArgumentNullException(nameof(triggers));
}
