using System.Text.Json.Serialization;
using Game.Core.Achievement;

namespace Game.Core.Model;

public sealed class GameProfile
{
    private readonly HashSet<string> _unlockedAchievementIds = new(StringComparer.Ordinal);

    [JsonConstructor]
    public GameProfile(
        TitleState? titles = null,
        IReadOnlyCollection<string>? unlockedAchievementIds = null,
        int deathCount = 0,
        int killCount = 0)
    {
        Titles = titles ?? new TitleState();
        SetUnlockedAchievementIds(unlockedAchievementIds ?? []);
        DeathCount = deathCount;
        KillCount = killCount;
    }

    public IReadOnlyCollection<string> UnlockedAchievementIds => _unlockedAchievementIds;

    public int DeathCount { get; private set; }
    public int KillCount { get; private set; }

    public TitleState Titles { get; }

    public bool IsAchievementUnlocked(string achievementId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(achievementId);
        return _unlockedAchievementIds.Contains(achievementId);
    }

    public bool UnlockAchievement(string achievementId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(achievementId);
        return _unlockedAchievementIds.Add(achievementId);
    }

    public void AddDeaths(int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        DeathCount += count;
    }

    public void AddKills(int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        KillCount += count;
    }

    public void SetUnlockedAchievementIds(IEnumerable<string> achievementIds)
    {
        ArgumentNullException.ThrowIfNull(achievementIds);
        _unlockedAchievementIds.Clear();
        foreach (var achievementId in achievementIds)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(achievementId);
            _unlockedAchievementIds.Add(achievementId);
        }
    }

    public void SetLifetimeStats(int deathCount, int killCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(deathCount);
        ArgumentOutOfRangeException.ThrowIfNegative(killCount);
        DeathCount = deathCount;
        KillCount = killCount;
    }
}
