namespace Game.Core.Persistence;

public sealed record WorldInteractionStateRecord(
    IReadOnlyList<WorldInteractionActionStateRecord>? ActionStates = null);

public sealed record WorldInteractionActionStateRecord(
    string Key,
    int ExecutionCount,
    ClockRecord? NextAvailableAt);
