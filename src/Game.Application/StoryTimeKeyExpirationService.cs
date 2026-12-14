using Game.Core.Model;
using Game.Core.Persistence;
using Game.Application.Composition;

namespace Game.Application;

/// <summary>
/// 限时剧情过期服务。只依赖剧情模块上下文（状态 + 事件），不持有完整 GameSession。
/// </summary>
public sealed class StoryTimeKeyExpirationService
{
    private readonly StoryModuleContext _context;

    public StoryTimeKeyExpirationService(StoryModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    private GameState State => _context.State;

    public IReadOnlyList<ExpiredStoryTimeKey> CheckExpired()
    {
        var clock = State.Clock;
        var expired = State.Story.TimeKeys.Values
            .Where(timeKey => IsAfter(clock, timeKey.DeadlineAt))
            .OrderBy(static timeKey => GetTotalTimeSlots(timeKey.DeadlineAt))
            .ThenBy(static timeKey => timeKey.Key, StringComparer.Ordinal)
            .ToArray();
        if (expired.Length == 0)
        {
            return [];
        }

        var results = new List<ExpiredStoryTimeKey>(expired.Length);
        var stateChanged = false;
        foreach (var timeKey in expired)
        {
            if (string.IsNullOrWhiteSpace(timeKey.TargetStoryId))
            {
                stateChanged |= State.Story.RemoveTimeKey(timeKey.Key);
                continue;
            }

            results.Add(new ExpiredStoryTimeKey(timeKey.Key, timeKey.TargetStoryId, timeKey.DeadlineAt));
        }

        if (stateChanged)
        {
            _context.Events.Publish(new StoryStateChangedEvent());
        }
        return results;
    }

    public bool Acknowledge(ExpiredStoryTimeKey expired)
    {
        ArgumentNullException.ThrowIfNull(expired);
        if (!State.Story.TimeKeys.TryGetValue(expired.Key, out var current) ||
            !string.Equals(current.TargetStoryId, expired.TargetStoryId, StringComparison.Ordinal) ||
            current.DeadlineAt != expired.DeadlineAt)
        {
            return false;
        }

        State.Story.RemoveTimeKey(expired.Key);
        _context.Events.Publish(new StoryStateChangedEvent());
        return true;
    }

    private static bool IsAfter(ClockState current, ClockRecord deadline) =>
        GetTotalTimeSlots(current) > GetTotalTimeSlots(deadline);

    private static int GetTotalTimeSlots(ClockState clock) =>
        checked(clock.TotalDays * ClockState.TimeSlotsPerDay + (int)clock.TimeSlot);

    private static int GetTotalTimeSlots(ClockRecord clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var totalDays = checked(
            (clock.Year - 1) * ClockState.DaysPerYear +
            (clock.Month - 1) * ClockState.DaysPerMonth +
            clock.Day -
            1);
        return checked(totalDays * ClockState.TimeSlotsPerDay + (int)clock.TimeSlot);
    }
}

public sealed record ExpiredStoryTimeKey(string Key, string TargetStoryId, ClockRecord DeadlineAt);
