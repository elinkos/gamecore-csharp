using Game.Core.Persistence;

namespace Game.Core.Model;

public sealed class OnlineRewardState
{
    private readonly List<OnlineRewardApplication> _appliedRewards = [];

    public IReadOnlyList<OnlineRewardApplication> AppliedRewards => _appliedRewards;

    public static OnlineRewardState Restore(OnlineRewardStateRecord? record)
    {
        var state = new OnlineRewardState();
        if (record is null)
        {
            return state;
        }

        foreach (var reward in record.AppliedRewards)
        {
            state._appliedRewards.Add(OnlineRewardApplication.Restore(reward));
        }

        return state;
    }

    public bool HasApplied(string rewardId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rewardId);
        var normalizedRewardId = rewardId.Trim();
        return _appliedRewards.Any(reward =>
            string.Equals(reward.RewardId, normalizedRewardId, StringComparison.Ordinal));
    }

    public bool MarkApplied(string rewardId, DateTimeOffset appliedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rewardId);
        var normalizedRewardId = rewardId.Trim();
        if (HasApplied(normalizedRewardId))
        {
            return false;
        }

        _appliedRewards.Add(new OnlineRewardApplication(normalizedRewardId, appliedAtUtc));
        return true;
    }

    public OnlineRewardStateRecord ToRecord() =>
        new(_appliedRewards.Select(static reward => reward.ToRecord()).ToArray());
}

public sealed class OnlineRewardApplication
{
    public OnlineRewardApplication(string rewardId, DateTimeOffset appliedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rewardId);

        RewardId = rewardId.Trim();
        AppliedAtUtc = appliedAtUtc;
    }

    public string RewardId { get; }

    public DateTimeOffset AppliedAtUtc { get; }

    public static OnlineRewardApplication Restore(OnlineRewardApplicationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new OnlineRewardApplication(record.RewardId, record.AppliedAtUtc);
    }

    public OnlineRewardApplicationRecord ToRecord() => new(RewardId, AppliedAtUtc);
}
