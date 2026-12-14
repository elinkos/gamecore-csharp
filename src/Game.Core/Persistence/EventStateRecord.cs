namespace Game.Core.Persistence;

public sealed record EventStateRecord(
    IReadOnlyList<string>? SeenEventIds,
    IReadOnlyDictionary<string, int>? EventCounts,
    int TotalEventsTriggered,
    int? RandomSeed = null,
    int ActionSequence = 0,
    IReadOnlyDictionary<string, int>? LastTriggeredDays = null);
