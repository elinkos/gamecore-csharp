namespace Game.Core.Persistence;

public sealed record OnlineRewardStateRecord(
    IReadOnlyList<OnlineRewardApplicationRecord> AppliedRewards);

public sealed record OnlineRewardApplicationRecord(
    string RewardId,
    DateTimeOffset AppliedAtUtc);
