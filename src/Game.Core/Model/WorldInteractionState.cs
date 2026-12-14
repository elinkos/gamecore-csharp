using Game.Core.Persistence;

namespace Game.Core.Model;

public sealed class WorldInteractionState
{
    private readonly Dictionary<string, WorldInteractionActionState> _actionStates = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, WorldInteractionActionState> ActionStates => _actionStates;

    public static WorldInteractionState Restore(WorldInteractionStateRecord? record)
    {
        var state = new WorldInteractionState();
        foreach (var actionStateRecord in record?.ActionStates ?? [])
        {
            var actionState = WorldInteractionActionState.Restore(actionStateRecord);
            state._actionStates[actionState.Key] = actionState;
        }

        return state;
    }

    public WorldInteractionActionState GetOrCreateActionState(string actionKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actionKey);
        var normalizedKey = actionKey.Trim();
        if (_actionStates.TryGetValue(normalizedKey, out var state))
        {
            return state;
        }

        state = new WorldInteractionActionState(normalizedKey);
        _actionStates[normalizedKey] = state;
        return state;
    }

    public bool TryGetActionState(string actionKey, out WorldInteractionActionState? state)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actionKey);
        return _actionStates.TryGetValue(actionKey.Trim(), out state);
    }

    public void RecordActionExecuted(string actionKey, ClockState clock, int cooldownSlots)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfNegative(cooldownSlots);
        GetOrCreateActionState(actionKey).RecordExecution(clock, cooldownSlots);
    }

    public WorldInteractionStateRecord ToRecord() =>
        new(
            _actionStates.Values
                .OrderBy(static state => state.Key, StringComparer.Ordinal)
                .Select(static state => state.ToRecord())
                .ToArray());
}

public sealed class WorldInteractionActionState
{
    public WorldInteractionActionState(string key, int executionCount = 0, ClockRecord? nextAvailableAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegative(executionCount);

        Key = key.Trim();
        ExecutionCount = executionCount;
        NextAvailableAt = nextAvailableAt;
    }

    public string Key { get; }

    public int ExecutionCount { get; private set; }

    public ClockRecord? NextAvailableAt { get; private set; }

    public static WorldInteractionActionState Restore(WorldInteractionActionStateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new WorldInteractionActionState(record.Key, record.ExecutionCount, record.NextAvailableAt);
    }

    public void RecordExecution(ClockState clock, int cooldownSlots)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfNegative(cooldownSlots);

        ExecutionCount = checked(ExecutionCount + 1);
        if (cooldownSlots == 0)
        {
            NextAvailableAt = null;
            return;
        }

        var nextClock = ClockState.Restore(clock.ToRecord());
        nextClock.AdvanceTimeSlots(cooldownSlots);
        NextAvailableAt = nextClock.ToRecord();
    }

    public WorldInteractionActionStateRecord ToRecord() =>
        new(Key, ExecutionCount, NextAvailableAt);
}
