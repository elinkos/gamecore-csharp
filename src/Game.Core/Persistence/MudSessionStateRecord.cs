namespace Game.Core.Persistence;

public sealed record MudSessionStateRecord(
    string CurrentRoomId,
    IReadOnlyList<string>? VisitedRoomIds,
    IReadOnlyList<string>? OutputBuffer);
