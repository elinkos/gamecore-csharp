using Game.Core.Persistence;

namespace Game.Core.Model;

public sealed class WorldMapState
{
    public const string DefaultZoneId = "fanchen_town";

    private readonly HashSet<string> _unlockedZoneIds = new(StringComparer.Ordinal)
    {
        DefaultZoneId,
    };

    public string CurrentZoneId { get; private set; } = DefaultZoneId;

    public IReadOnlySet<string> UnlockedZoneIds => _unlockedZoneIds;

    public static WorldMapState Restore(WorldMapStateRecord? record)
    {
        var state = new WorldMapState();
        if (record is null)
        {
            return state;
        }

        foreach (var zoneId in record.UnlockedZoneIds ?? [])
        {
            state.UnlockZone(zoneId);
        }

        if (!string.IsNullOrWhiteSpace(record.CurrentZoneId))
        {
            state.SetCurrentZone(record.CurrentZoneId);
        }

        return state;
    }

    public bool IsUnlocked(string zoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        return _unlockedZoneIds.Contains(zoneId.Trim());
    }

    public void SetCurrentZone(string zoneId)
    {
        zoneId = NormalizeZoneId(zoneId);
        CurrentZoneId = zoneId;
        UnlockZone(zoneId);
    }

    public void UnlockZone(string zoneId)
    {
        _unlockedZoneIds.Add(NormalizeZoneId(zoneId));
    }

    public WorldMapStateRecord ToRecord() =>
        new(
            CurrentZoneId,
            _unlockedZoneIds.OrderBy(static id => id, StringComparer.Ordinal).ToArray());

    private static string NormalizeZoneId(string zoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        return zoneId.Trim();
    }
}
