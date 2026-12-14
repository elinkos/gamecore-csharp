using Game.Core.Definitions;

namespace Game.Application;

public sealed record ZoneDef(string Id, string Name, ZoneType Type, int Tier, string[] Connects);

public sealed class WorldMapService
{
    private readonly GameSession _session;
    private IReadOnlyDictionary<string, WorldZoneDefinition>? _allZones;
    private IReadOnlyDictionary<string, IReadOnlyList<WorldNpcDefinition>>? _allZoneNpcs;

    public WorldMapService(GameSession session) => _session = session;

    private Game.Core.Model.WorldMapState State => _session.State.World.WorldMap;

    public IReadOnlyDictionary<string, WorldZoneDefinition> AllZones =>
        _allZones ??= _session.ContentRepository.GetWorldZones()
            .ToDictionary(static zone => zone.Id, StringComparer.Ordinal);

    public IReadOnlyDictionary<string, IReadOnlyList<WorldNpcDefinition>> AllZoneNpcs =>
        _allZoneNpcs ??= _session.ContentRepository.GetWorldNpcs()
            .GroupBy(static npc => npc.ZoneId, StringComparer.Ordinal)
            .ToDictionary(
                static group => group.Key,
                static group => (IReadOnlyList<WorldNpcDefinition>)group.ToArray(),
                StringComparer.Ordinal);

    public string CurrentZoneId
    {
        get => State.CurrentZoneId;
        set => State.SetCurrentZone(value);
    }

    public IReadOnlySet<string> UnlockedZoneIds => State.UnlockedZoneIds;

    public void UnlockZone(string zoneId) => State.UnlockZone(zoneId);

    public WorldZoneDefinition CurrentZone =>
        AllZones.TryGetValue(CurrentZoneId, out var zone)
            ? zone
            : new WorldZoneDefinition
            {
                Id = CurrentZoneId,
                Name = "Unknown",
                Type = ZoneType.Wild,
            };

    public IEnumerable<string> GetAccessibleZones()
    {
        foreach (var connectedZoneId in CurrentZone.Connects)
        {
            if (AllZones.ContainsKey(connectedZoneId))
            {
                yield return connectedZoneId;
            }
        }
    }

    public bool TravelTo(string zoneId)
    {
        if (!AllZones.ContainsKey(zoneId))
        {
            return false;
        }

        if (!CurrentZone.Connects.Contains(zoneId) && !State.IsUnlocked(zoneId))
        {
            return false;
        }

        State.SetCurrentZone(zoneId);
        var zoneName = AllZones[zoneId].Name;
        _session.Events.Publish(new ToastRequestedEvent($"到达 {zoneName}"));
        return true;
    }

    public IEnumerable<string> GetRecommendedZones(int tier) =>
        AllZones.Where(zone => zone.Value.Tier == tier).Select(zone => zone.Key);

    public IEnumerable<WorldNpcDefinition> GetZoneNpcs() =>
        AllZoneNpcs.TryGetValue(CurrentZoneId, out var npcs) ? npcs : [];
}
