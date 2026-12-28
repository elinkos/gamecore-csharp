using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Application.Composition;

namespace Game.Application;

public sealed class WorldLocationCatalogService
{
    private readonly WorldModuleContext _context;
    private WorldLocationCatalogDefinition? _catalog;
    private IReadOnlyDictionary<string, WorldLocationDefinition>? _locationsById;
    private IReadOnlyDictionary<string, WorldLocationInteractionDefinition>? _interactionsById;
    private IReadOnlyDictionary<string, WorldLocationDefinition>? _locationsByInteractionId;

    public WorldLocationCatalogService(WorldModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    private IWorldContent ContentRepository => _context.Content;

    public WorldLocationCatalogDefinition BuildCatalog() =>
        _catalog ??= BuildCatalogCore();

    public IReadOnlyList<WorldLocationDefinition> GetLocations() =>
        BuildCatalog().Locations;

    public IReadOnlyList<WorldLocationDefinition> GetLocationsBySourceKind(string sourceKind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKind);
        var normalized = sourceKind.Trim();
        return BuildCatalog().Locations
            .Where(location => string.Equals(location.SourceKind, normalized, StringComparison.Ordinal))
            .ToArray();
    }

    public bool TryGetLocation(string locationId, out WorldLocationDefinition? location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(locationId);
        return GetLocationIndex().TryGetValue(locationId.Trim(), out location);
    }

    public bool TryGetInteraction(string interactionId, out WorldLocationInteractionDefinition? interaction)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(interactionId);
        return GetInteractionIndex().TryGetValue(interactionId.Trim(), out interaction);
    }

    public bool TryGetInteractionLocation(
        string interactionId,
        out WorldLocationDefinition? location,
        out WorldLocationInteractionDefinition? interaction)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(interactionId);
        if (!TryGetInteraction(interactionId, out interaction))
        {
            location = null;
            return false;
        }

        return GetInteractionLocationIndex().TryGetValue(interaction!.Id, out location);
    }

    public string? ResolveFlowTargetLocationId(string flowType, string flowTargetId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(flowType);
        ArgumentException.ThrowIfNullOrWhiteSpace(flowTargetId);
        var flow = GameFlowRequest.FromInteraction(flowType, flowTargetId, null);
        return ResolveFlowTargetLocationId(flow);
    }

    public static string GetMapLocationId(string mapId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        return $"map:{mapId.Trim()}";
    }

    public static string GetMapPointLocationId(string mapId, string locationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        ArgumentException.ThrowIfNullOrWhiteSpace(locationId);
        return $"map-location:{mapId.Trim()}/{locationId.Trim()}";
    }

    public static string GetMapEventInteractionId(string mapId, string locationId, int eventIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        ArgumentException.ThrowIfNullOrWhiteSpace(locationId);
        ArgumentOutOfRangeException.ThrowIfNegative(eventIndex);
        return $"map-event:{mapId.Trim()}/{locationId.Trim()}/{eventIndex}";
    }

    public static string GetMudRoomLocationId(string roomId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);
        return $"mud:{roomId.Trim()}";
    }

    public static string GetMudInteractableInteractionId(string roomId, string interactableId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);
        ArgumentException.ThrowIfNullOrWhiteSpace(interactableId);
        return $"mud-interactable:{roomId.Trim()}/{interactableId.Trim()}";
    }

    public static string GetWorldZoneLocationId(string zoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        return $"world-zone:{zoneId.Trim()}";
    }

    public static string GetWorldNpcBattleInteractionId(string zoneId, string npcId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        ArgumentException.ThrowIfNullOrWhiteSpace(npcId);
        return $"world-npc-battle:{zoneId.Trim()}/{npcId.Trim()}";
    }

    private IReadOnlyDictionary<string, WorldLocationDefinition> GetLocationIndex() =>
        _locationsById ??= BuildCatalog().Locations.ToDictionary(
            static location => location.Id,
            StringComparer.Ordinal);

    private IReadOnlyDictionary<string, WorldLocationInteractionDefinition> GetInteractionIndex() =>
        _interactionsById ??= BuildCatalog().Locations
            .SelectMany(static location => location.Interactions)
            .ToDictionary(static interaction => interaction.Id, StringComparer.Ordinal);

    private IReadOnlyDictionary<string, WorldLocationDefinition> GetInteractionLocationIndex() =>
        _locationsByInteractionId ??= BuildCatalog().Locations
            .SelectMany(static location => location.Interactions.Select(interaction => (interaction.Id, Location: location)))
            .ToDictionary(static entry => entry.Id, static entry => entry.Location, StringComparer.Ordinal);

    private WorldLocationCatalogDefinition BuildCatalogCore()
    {
        var maps = ContentRepository.GetMaps()
            .OrderBy(static map => map.Id, StringComparer.Ordinal)
            .ToArray();
        var mudRooms = ContentRepository.GetMudRooms()
            .OrderBy(static room => room.Id, StringComparer.Ordinal)
            .ToArray();
        var worldZones = ContentRepository.GetWorldZones()
            .OrderBy(static zone => zone.Id, StringComparer.Ordinal)
            .ToArray();
        var worldNpcsByZone = ContentRepository.GetWorldNpcs()
            .GroupBy(static npc => npc.ZoneId, StringComparer.Ordinal)
            .ToDictionary(
                static group => group.Key,
                static group => group.OrderBy(static npc => npc.Id, StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);

        var locations = new List<WorldLocationDefinition>();
        foreach (var map in maps)
        {
            locations.Add(BuildMapLocation(map));
            foreach (var location in map.Locations.OrderBy(static location => location.Id, StringComparer.Ordinal))
            {
                locations.Add(BuildMapPointLocation(map, location));
            }
        }

        foreach (var room in mudRooms)
        {
            locations.Add(BuildMudRoomLocation(room));
        }

        foreach (var zone in worldZones)
        {
            worldNpcsByZone.TryGetValue(zone.Id, out var npcs);
            locations.Add(BuildWorldZoneLocation(zone, npcs ?? []));
        }

        return new WorldLocationCatalogDefinition(
            WorldLocationCatalogDefinition.CurrentVersion,
            locations
                .OrderBy(static location => location.Id, StringComparer.Ordinal)
                .ToArray());
    }

    private WorldLocationDefinition BuildMapLocation(MapDefinition map) =>
        new(
            GetMapLocationId(map.Id),
            WorldLocationCatalogSourceKinds.Map,
            map.Id,
            string.IsNullOrWhiteSpace(map.Name) ? map.Id : map.Name,
            ParentLocationId: null,
            map.Description ?? "",
            map.Locations
                .OrderBy(static location => location.Id, StringComparer.Ordinal)
                .Select(location => new WorldLocationConnectionDefinition(
                    $"map-contains:{map.Id}/{location.Id}",
                    WorldLocationCatalogConnectionKinds.MapContainsLocation,
                    location.Id,
                    GetMapPointLocationId(map.Id, location.Id),
                    WorldLocationCatalogSourceKinds.MapLocation,
                    $"{map.Id}/{location.Id}",
                    ResolveMapLocationName(location)))
                .ToArray(),
            Interactions: [],
            EnterAction: new WorldActionDefinition(WorldActionKinds.EnterMap, map.Id));

    private WorldLocationDefinition BuildMapPointLocation(
        MapDefinition map,
        MapLocationDefinition location) =>
        new(
            GetMapPointLocationId(map.Id, location.Id),
            WorldLocationCatalogSourceKinds.MapLocation,
            $"{map.Id}/{location.Id}",
            ResolveMapLocationName(location),
            GetMapLocationId(map.Id),
            location.Description ?? "",
            Connections: [],
            location.Events
                .Select((mapEvent, index) => BuildMapEventInteraction(map, location, mapEvent, index))
                .OrderBy(static interaction => interaction.Id, StringComparer.Ordinal)
                .ToArray(),
            EnterAction: new WorldActionDefinition(
                WorldActionKinds.EnterMapLocation,
                map.Id,
                location.Id));

    private WorldLocationInteractionDefinition BuildMapEventInteraction(
        MapDefinition map,
        MapLocationDefinition location,
        MapEventDefinition mapEvent,
        int eventIndex)
    {
        var flow = GameFlowRequest.FromInteraction(mapEvent.Type, mapEvent.TargetId, mapEvent.Description);
        return new WorldLocationInteractionDefinition(
            GetMapEventInteractionId(map.Id, location.Id, eventIndex),
            WorldLocationCatalogInteractionSourceKinds.MapEvent,
            $"{map.Id}/{location.Id}/{eventIndex}",
            string.IsNullOrWhiteSpace(mapEvent.Description)
                ? $"Event {eventIndex}"
                : mapEvent.Description!,
            WorldLocationCatalogInteractionKinds.MapEvent,
            mapEvent.Description ?? "",
            Command: null,
            flow.Type,
            flow.TargetId,
            ResolveFlowTargetLocationId(flow),
            ConsumedTimeSlots: 1,
            Action: new WorldActionDefinition(
                WorldActionKinds.InteractMapLocation,
                map.Id,
                location.Id,
                eventIndex));
    }

    private WorldLocationDefinition BuildMudRoomLocation(MudRoomDefinition room) =>
        new(
            GetMudRoomLocationId(room.Id),
            WorldLocationCatalogSourceKinds.MudRoom,
            room.Id,
            string.IsNullOrWhiteSpace(room.Name) ? room.Id : room.Name,
            ParentLocationId: null,
            room.Description,
            room.Exits
                .OrderBy(static exit => exit.Direction, StringComparer.Ordinal)
                .Select(exit => BuildMudExitConnection(room, exit))
                .ToArray(),
            room.Interactables
                .OrderBy(static interactable => interactable.Id, StringComparer.Ordinal)
                .Select(interactable => BuildMudInteractableInteraction(room, interactable))
                .ToArray(),
            EnterAction: new WorldActionDefinition(WorldActionKinds.EnterMudRoom, room.Id));

    private WorldLocationConnectionDefinition BuildMudExitConnection(
        MudRoomDefinition room,
        MudExitDefinition exit)
    {
        var target = ResolveMudExitTarget(exit.TargetRoomId);
        var label = string.IsNullOrWhiteSpace(exit.Label) ? exit.TargetRoomId : exit.Label!;
        return new WorldLocationConnectionDefinition(
            $"mud-exit:{room.Id}/{NormalizeIdPart(exit.Direction)}",
            WorldLocationCatalogConnectionKinds.MudExit,
            exit.Direction,
            target.LocationId,
            target.SourceKind,
            exit.TargetRoomId,
            label);
    }

    private WorldLocationInteractionDefinition BuildMudInteractableInteraction(
        MudRoomDefinition room,
        MudInteractableDefinition interactable)
    {
        var flow = interactable.Flow is null
            ? null
            : GameFlowRequest.FromDefinition(interactable.Flow);
        var command = string.IsNullOrWhiteSpace(interactable.Command)
            ? "interact"
            : interactable.Command.Trim();

        return new WorldLocationInteractionDefinition(
            GetMudInteractableInteractionId(room.Id, interactable.Id),
            WorldLocationCatalogInteractionSourceKinds.MudInteractable,
            $"{room.Id}/{interactable.Id}",
            string.IsNullOrWhiteSpace(interactable.Name) ? interactable.Id : interactable.Name,
            ResolveMudInteractionKind(interactable, flow),
            interactable.Description ?? "",
            command,
            flow?.Type,
            flow?.TargetId,
            flow is null ? null : ResolveFlowTargetLocationId(flow),
            interactable.Effects.Sum(static effect =>
                NormalizeEffectType(effect.Type) == MudActionEffectTypes.AdvanceTime
                    ? effect.TimeSlots + effect.Days * ClockState.TimeSlotsPerDay
                : 0),
            Action: new WorldActionDefinition(
                WorldActionKinds.InteractMud,
                room.Id,
                interactable.Id,
                Command: command));
    }

    private WorldLocationDefinition BuildWorldZoneLocation(
        WorldZoneDefinition zone,
        IReadOnlyList<WorldNpcDefinition> npcs)
    {
        var interactions = new List<WorldLocationInteractionDefinition>();
        foreach (var npc in npcs)
        {
            interactions.Add(BuildWorldNpcTalkInteraction(zone, npc));
            interactions.Add(BuildWorldNpcBattleInteraction(zone, npc));
        }

        return new WorldLocationDefinition(
            GetWorldZoneLocationId(zone.Id),
            WorldLocationCatalogSourceKinds.WorldZone,
            zone.Id,
            string.IsNullOrWhiteSpace(zone.Name) ? zone.Id : zone.Name,
            ParentLocationId: null,
            $"World zone: {zone.Type}, tier {zone.Tier}.",
            zone.Connects
                .Order(StringComparer.Ordinal)
                .Select(targetZoneId => BuildWorldZoneConnection(zone, targetZoneId))
                .ToArray(),
            interactions
                .OrderBy(static interaction => interaction.Id, StringComparer.Ordinal)
                .ToArray(),
            EnterAction: new WorldActionDefinition(WorldActionKinds.EnterWorldZone, zone.Id));
    }

    private WorldLocationConnectionDefinition BuildWorldZoneConnection(
        WorldZoneDefinition zone,
        string targetZoneId)
    {
        var targetLocationId = ContentRepository.TryGetWorldZone(targetZoneId, out var targetZone)
            ? GetWorldZoneLocationId(targetZone.Id)
            : null;
        var label = targetZone is null || string.IsNullOrWhiteSpace(targetZone.Name)
            ? targetZoneId
            : targetZone.Name;
        return new WorldLocationConnectionDefinition(
            $"world-zone-connect:{zone.Id}/{NormalizeIdPart(targetZoneId)}",
            WorldLocationCatalogConnectionKinds.WorldZoneConnection,
            targetZoneId,
            targetLocationId,
            targetLocationId is null ? WorldLocationCatalogSourceKinds.Unknown : WorldLocationCatalogSourceKinds.WorldZone,
            targetZoneId,
            label);
    }

    private static WorldLocationInteractionDefinition BuildWorldNpcTalkInteraction(
        WorldZoneDefinition zone,
        WorldNpcDefinition npc) =>
        new(
            $"world-npc-talk:{zone.Id}/{npc.Id}",
            WorldLocationCatalogInteractionSourceKinds.WorldNpcTalk,
            $"{zone.Id}/{npc.Id}",
            string.IsNullOrWhiteSpace(npc.Name) ? npc.Id : npc.Name,
            WorldLocationCatalogInteractionKinds.Npc,
            npc.Description,
            "talk",
            FlowType: null,
            FlowTargetId: null,
            FlowTargetLocationId: null,
            ConsumedTimeSlots: 0,
            Action: new WorldActionDefinition(
                WorldActionKinds.RequestFlow,
                npc.Id,
                Command: "talk",
                Message: npc.Description));

    private WorldLocationInteractionDefinition BuildWorldNpcBattleInteraction(
        WorldZoneDefinition zone,
        WorldNpcDefinition npc)
    {
        var flowTargetId = ContentRepository.TryGetWorldNpcBattle(npc.Id, out var binding)
            ? binding.BattleId
            : npc.Id;
        return new WorldLocationInteractionDefinition(
            GetWorldNpcBattleInteractionId(zone.Id, npc.Id),
            WorldLocationCatalogInteractionSourceKinds.WorldNpcBattle,
            $"{zone.Id}/{npc.Id}",
            string.IsNullOrWhiteSpace(npc.Name) ? npc.Id : npc.Name,
            WorldLocationCatalogInteractionKinds.Battle,
            $"Start a battle with {npc.Name}.",
            "fight",
            InteractionFlowTypes.Battle,
            flowTargetId,
            FlowTargetLocationId: null,
            ConsumedTimeSlots: 0,
            Action: new WorldActionDefinition(
                WorldActionKinds.RequestBattle,
                flowTargetId,
                Message: npc.Description));
    }

    private (string? LocationId, string SourceKind) ResolveMudExitTarget(string targetRoomId)
    {
        if (string.IsNullOrWhiteSpace(targetRoomId))
        {
            return (null, WorldLocationCatalogSourceKinds.Unknown);
        }

        var targetId = targetRoomId.Trim();
        if (ContentRepository.TryGetMudRoom(targetId, out _))
        {
            return (GetMudRoomLocationId(targetId), WorldLocationCatalogSourceKinds.MudRoom);
        }

        if (ContentRepository.TryGetWorldZone(targetId, out _))
        {
            return (GetWorldZoneLocationId(targetId), WorldLocationCatalogSourceKinds.WorldZone);
        }

        return (null, WorldLocationCatalogSourceKinds.Unknown);
    }

    private string? ResolveFlowTargetLocationId(GameFlowRequest flow) =>
        flow.Kind == InteractionFlowKind.Map && ContentRepository.TryGetMap(flow.TargetId, out _)
            ? GetMapLocationId(flow.TargetId)
            : null;

    private static string ResolveMudInteractionKind(
        MudInteractableDefinition interactable,
        GameFlowRequest? flow)
    {
        if (flow is not null)
        {
            return flow.Kind switch
            {
                InteractionFlowKind.Battle => WorldLocationCatalogInteractionKinds.Battle,
                InteractionFlowKind.Placeholder => WorldLocationCatalogInteractionKinds.Placeholder,
                _ => flow.Type,
            };
        }

        return interactable.Effects.Count > 0
            ? WorldLocationCatalogInteractionKinds.Effect
            : WorldLocationCatalogInteractionKinds.Placeholder;
    }

    private static string ResolveMapLocationName(MapLocationDefinition location) =>
        string.IsNullOrWhiteSpace(location.Name) ? location.Id : location.Name!;

    private static string NormalizeEffectType(string type) =>
        string.IsNullOrWhiteSpace(type)
            ? ""
            : type.Trim().ToLowerInvariant();

    private static string NormalizeIdPart(string id) =>
        string.IsNullOrWhiteSpace(id) ? "unknown" : id.Trim();

}
