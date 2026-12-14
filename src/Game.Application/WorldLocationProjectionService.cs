using Game.Core.Definitions;

namespace Game.Application;

public static class WorldLocationSourceKinds
{
    public const string Map = WorldLocationCatalogSourceKinds.Map;
    public const string MapLocation = WorldLocationCatalogSourceKinds.MapLocation;
    public const string MudRoom = WorldLocationCatalogSourceKinds.MudRoom;
    public const string WorldZone = WorldLocationCatalogSourceKinds.WorldZone;
    public const string Unknown = WorldLocationCatalogSourceKinds.Unknown;
}

public static class WorldLocationConnectionKinds
{
    public const string MapContainsLocation = WorldLocationCatalogConnectionKinds.MapContainsLocation;
    public const string MudExit = WorldLocationCatalogConnectionKinds.MudExit;
    public const string WorldZoneConnection = WorldLocationCatalogConnectionKinds.WorldZoneConnection;
}

public static class WorldInteractionSourceKinds
{
    public const string MapEvent = WorldLocationCatalogInteractionSourceKinds.MapEvent;
    public const string MudInteractable = WorldLocationCatalogInteractionSourceKinds.MudInteractable;
    public const string WorldNpcTalk = WorldLocationCatalogInteractionSourceKinds.WorldNpcTalk;
    public const string WorldNpcBattle = WorldLocationCatalogInteractionSourceKinds.WorldNpcBattle;
}

public static class WorldInteractionProjectionKinds
{
    public const string MapEvent = WorldLocationCatalogInteractionKinds.MapEvent;
    public const string Effect = WorldLocationCatalogInteractionKinds.Effect;
    public const string Npc = WorldLocationCatalogInteractionKinds.Npc;
    public const string Battle = WorldLocationCatalogInteractionKinds.Battle;
    public const string Placeholder = WorldLocationCatalogInteractionKinds.Placeholder;
}

public sealed record WorldLocationProjectionReport(
    int LocationCount,
    int InteractionCount,
    int ConnectionCount,
    int MapCount,
    int MapLocationCount,
    int MudRoomCount,
    int WorldZoneCount,
    IReadOnlyList<WorldLocationView> Locations);

public sealed record WorldLocationView(
    string Id,
    string SourceKind,
    string SourceId,
    string Name,
    string? ParentLocationId,
    string Description,
    IReadOnlyList<WorldLocationConnectionView> Connections,
    IReadOnlyList<WorldInteractionProjectionView> Interactions);

public sealed record WorldLocationConnectionView(
    string Id,
    string Kind,
    string SourceId,
    string? TargetLocationId,
    string TargetSourceKind,
    string TargetSourceId,
    string Label);

public sealed record WorldInteractionProjectionView(
    string Id,
    string SourceKind,
    string SourceId,
    string Name,
    string Kind,
    string Description,
    string? Command,
    string? FlowType,
    string? FlowTargetId,
    string? FlowTargetLocationId,
    int ConsumedTimeSlots);

public sealed class WorldLocationProjectionService
{
    private readonly WorldLocationCatalogService _locations;

    public WorldLocationProjectionService(WorldLocationCatalogService locations)
    {
        ArgumentNullException.ThrowIfNull(locations);
        _locations = locations;
    }

    public WorldLocationCatalogDefinition BuildCatalog() =>
        _locations.BuildCatalog();

    public WorldLocationProjectionReport BuildProjection()
    {
        var locations = _locations.BuildCatalog().Locations
            .Select(ToLocationView)
            .ToArray();

        return new WorldLocationProjectionReport(
            locations.Length,
            locations.Sum(static location => location.Interactions.Count),
            locations.Sum(static location => location.Connections.Count),
            locations.Count(static location => location.SourceKind == WorldLocationSourceKinds.Map),
            locations.Count(static location => location.SourceKind == WorldLocationSourceKinds.MapLocation),
            locations.Count(static location => location.SourceKind == WorldLocationSourceKinds.MudRoom),
            locations.Count(static location => location.SourceKind == WorldLocationSourceKinds.WorldZone),
            locations);
    }

    public bool TryGetLocation(string locationId, out WorldLocationView? location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(locationId);
        if (!_locations.TryGetLocation(locationId, out var definition))
        {
            location = null;
            return false;
        }

        location = ToLocationView(definition!);
        return true;
    }

    private static WorldLocationView ToLocationView(WorldLocationDefinition definition) =>
        new(
            definition.Id,
            definition.SourceKind,
            definition.SourceId,
            definition.Name,
            definition.ParentLocationId,
            definition.Description,
            definition.Connections.Select(ToConnectionView).ToArray(),
            definition.Interactions.Select(ToInteractionView).ToArray());

    private static WorldLocationConnectionView ToConnectionView(WorldLocationConnectionDefinition definition) =>
        new(
            definition.Id,
            definition.Kind,
            definition.SourceId,
            definition.TargetLocationId,
            definition.TargetSourceKind,
            definition.TargetSourceId,
            definition.Label);

    private static WorldInteractionProjectionView ToInteractionView(WorldLocationInteractionDefinition definition) =>
        new(
            definition.Id,
            definition.SourceKind,
            definition.SourceId,
            definition.Name,
            definition.Kind,
            definition.Description,
            definition.Command,
            definition.FlowType,
            definition.FlowTargetId,
            definition.FlowTargetLocationId,
            definition.ConsumedTimeSlots);
}
