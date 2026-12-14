namespace Game.Core.Definitions;

public static class WorldLocationCatalogSourceKinds
{
    public const string Map = "map";
    public const string MapLocation = "map_location";
    public const string MudRoom = "mud_room";
    public const string WorldZone = "world_zone";
    public const string Unknown = "unknown";
}

public static class WorldLocationCatalogConnectionKinds
{
    public const string MapContainsLocation = "map_contains_location";
    public const string MudExit = "mud_exit";
    public const string WorldZoneConnection = "world_zone_connection";
}

public static class WorldLocationCatalogInteractionSourceKinds
{
    public const string MapEvent = "map_event";
    public const string MudInteractable = "mud_interactable";
    public const string WorldNpcTalk = "world_npc_talk";
    public const string WorldNpcBattle = "world_npc_battle";
}

public static class WorldLocationCatalogInteractionKinds
{
    public const string MapEvent = "map_event";
    public const string Effect = "effect";
    public const string Npc = "npc";
    public const string Battle = "battle";
    public const string Placeholder = "placeholder";
}

public static class WorldActionKinds
{
    public const string EnterMap = "enter_map";
    public const string EnterMapLocation = "enter_map_location";
    public const string EnterMudRoom = "enter_mud_room";
    public const string EnterWorldZone = "enter_world_zone";
    public const string InteractMapLocation = "interact_map_location";
    public const string InteractMud = "interact_mud";
    public const string RequestFlow = "request_flow";
    public const string RequestBattle = "request_battle";
}

public sealed record WorldActionDefinition(
    string Kind,
    string TargetId,
    string? SecondaryId = null,
    int? Index = null,
    string? Command = null,
    string? Message = null);

public sealed record WorldLocationCatalogDefinition(
    int Version,
    IReadOnlyList<WorldLocationDefinition> Locations)
{
    public const int CurrentVersion = 1;
}

public sealed record WorldLocationDefinition(
    string Id,
    string SourceKind,
    string SourceId,
    string Name,
    string? ParentLocationId,
    string Description,
    IReadOnlyList<WorldLocationConnectionDefinition> Connections,
    IReadOnlyList<WorldLocationInteractionDefinition> Interactions,
    WorldActionDefinition? EnterAction = null);

public sealed record WorldLocationConnectionDefinition(
    string Id,
    string Kind,
    string SourceId,
    string? TargetLocationId,
    string TargetSourceKind,
    string TargetSourceId,
    string Label);

public sealed record WorldLocationInteractionDefinition(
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
    int ConsumedTimeSlots,
    WorldActionDefinition? Action = null);
