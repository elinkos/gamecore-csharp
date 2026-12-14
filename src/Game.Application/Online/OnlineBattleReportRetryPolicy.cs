using Game.Core.Model;

namespace Game.Application;

public sealed class OnlineBattleReportRetryPolicy
{
    public OnlineBattleReportRetryPolicy(
        int baseDelaySeconds,
        int maxDelaySeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baseDelaySeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDelaySeconds);

        BaseDelay = TimeSpan.FromSeconds(baseDelaySeconds);
        MaxDelay = TimeSpan.FromSeconds(maxDelaySeconds);
    }

    public TimeSpan BaseDelay { get; }

    public TimeSpan MaxDelay { get; }

    public static OnlineBattleReportRetryPolicy FromConfig(GameConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new OnlineBattleReportRetryPolicy(
            config.OnlineBattleReportRetryBaseDelaySeconds,
            config.OnlineBattleReportRetryMaxDelaySeconds);
    }

    public bool IsEligible(OnlineBattleReportQueueEntry entry, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return entry.Status switch
        {
            OnlineBattleReportQueueStatuses.Pending => true,
            OnlineBattleReportQueueStatuses.Failed => GetNextEligibleAt(entry) is not { } retryAt || retryAt <= now,
            _ => false,
        };
    }

    public DateTimeOffset? GetNextEligibleAt(OnlineBattleReportQueueEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.Status != OnlineBattleReportQueueStatuses.Failed ||
            entry.LastAttemptAtUtc is not { } lastAttempt)
        {
            return null;
        }

        return lastAttempt + GetDelay(entry.AttemptCount);
    }

    public TimeSpan GetDelay(int attemptCount)
    {
        if (attemptCount <= 0)
        {
            return TimeSpan.Zero;
        }

        var delaySeconds = (long)Math.Ceiling(BaseDelay.TotalSeconds);
        var maxSeconds = (long)Math.Ceiling(MaxDelay.TotalSeconds);
        for (var index = 1; index < attemptCount; index++)
        {
            if (delaySeconds >= maxSeconds)
            {
                return TimeSpan.FromSeconds(maxSeconds);
            }

            delaySeconds = Math.Min(delaySeconds * 2L, maxSeconds);
        }

        return TimeSpan.FromSeconds(Math.Min(delaySeconds, maxSeconds));
    }
}
