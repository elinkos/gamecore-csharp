using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Application;

internal sealed record InteractionLifecycleEvaluation
{
    public bool IsVisible { get; init; } = true;

    public bool IsAvailable { get; init; } = true;

    public string? BlockedReason { get; init; }

    public IReadOnlyList<string> PreviewLines { get; init; } = [];
}

internal sealed class InteractionLifecycleService
{
    private readonly GameSession _session;

    public InteractionLifecycleService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private GameState State => _session.State;

    public InteractionLifecycleEvaluation Evaluate(
        string actionKey,
        string displayId,
        InteractionExecutionPolicyDefinition policy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayId);
        ArgumentNullException.ThrowIfNull(policy);

        State.World.Interactions.TryGetActionState(actionKey, out var state);

        var executionCount = state?.ExecutionCount ?? 0;
        var lines = new List<string>();
        if (policy.MaxExecutions > 0)
        {
            lines.Add($"Uses: {Math.Min(executionCount, policy.MaxExecutions)}/{policy.MaxExecutions}");
        }

        var cooldownSlots = GetCooldownSlots(policy);
        if (cooldownSlots > 0)
        {
            lines.Add($"Cooldown: {FormatDuration(cooldownSlots)}");
        }

        if (policy.MaxExecutions > 0 && executionCount >= policy.MaxExecutions)
        {
            var reason = policy.ExhaustedMessage ?? $"Action '{displayId}' is exhausted.";
            return new InteractionLifecycleEvaluation
            {
                IsVisible = !IsHideBehavior(policy.ExhaustedBehavior),
                IsAvailable = false,
                BlockedReason = reason,
                PreviewLines = lines,
            };
        }

        if (state?.NextAvailableAt is { } nextAvailableAt &&
            IsFuture(nextAvailableAt, State.Clock))
        {
            lines.Add($"Available at: {FormatClock(nextAvailableAt)}");
            var reason = policy.CooldownMessage ?? $"Action '{displayId}' is cooling down until {FormatClock(nextAvailableAt)}.";
            return new InteractionLifecycleEvaluation
            {
                IsVisible = !IsHideBehavior(policy.CooldownBehavior),
                IsAvailable = false,
                BlockedReason = reason,
                PreviewLines = lines,
            };
        }

        return new InteractionLifecycleEvaluation
        {
            PreviewLines = lines,
        };
    }

    public void RecordExecution(
        string actionKey,
        InteractionExecutionPolicyDefinition policy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actionKey);
        ArgumentNullException.ThrowIfNull(policy);

        State.World.Interactions.RecordActionExecuted(
            actionKey,
            State.Clock,
            GetCooldownSlots(policy));
    }

    public static string BuildMudActionKey(string roomId, string interactableId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);
        ArgumentException.ThrowIfNullOrWhiteSpace(interactableId);
        return $"mud:{roomId.Trim()}|{interactableId.Trim()}";
    }

    public static string BuildMapEventKey(string mapId, string locationId, int eventIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        ArgumentException.ThrowIfNullOrWhiteSpace(locationId);
        ArgumentOutOfRangeException.ThrowIfNegative(eventIndex);
        return $"map:{mapId.Trim()}|{locationId.Trim()}|{eventIndex}";
    }

    private static int GetCooldownSlots(InteractionExecutionPolicyDefinition policy) =>
        checked(policy.CooldownTimeSlots + policy.CooldownDays * ClockState.TimeSlotsPerDay);

    private static bool IsFuture(ClockRecord nextAvailableAt, ClockState current) =>
        ToAbsoluteSlot(nextAvailableAt) > ToAbsoluteSlot(current);

    private static int ToAbsoluteSlot(ClockState clock) =>
        checked(clock.TotalDays * ClockState.TimeSlotsPerDay + (int)clock.TimeSlot);

    private static int ToAbsoluteSlot(ClockRecord record)
    {
        var clock = ClockState.Restore(record);
        return ToAbsoluteSlot(clock);
    }

    private static bool IsHideBehavior(string behavior) =>
        string.Equals(behavior.Trim(), InteractionExecutionBehaviors.Hide, StringComparison.OrdinalIgnoreCase);

    private static string FormatDuration(int slots)
    {
        var days = slots / ClockState.TimeSlotsPerDay;
        var remainingSlots = slots % ClockState.TimeSlotsPerDay;
        var parts = new List<string>();
        if (days > 0)
        {
            parts.Add($"{days} day(s)");
        }

        if (remainingSlots > 0)
        {
            parts.Add($"{remainingSlots} slot(s)");
        }

        return parts.Count == 0 ? "none" : string.Join(", ", parts);
    }

    private static string FormatClock(ClockRecord clock) =>
        $"year {clock.Year}, month {clock.Month}, day {clock.Day}, {clock.TimeSlot}";
}
