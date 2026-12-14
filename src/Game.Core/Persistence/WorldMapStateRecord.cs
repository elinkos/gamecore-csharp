namespace Game.Core.Persistence;

public sealed record WorldMapStateRecord(
    string CurrentZoneId,
    IReadOnlyList<string>? UnlockedZoneIds);
