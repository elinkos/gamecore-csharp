using Game.Core.Model;

namespace Game.Core.Persistence;

public sealed record GameProfileRecord(
    int Version,
    GameProfile? Profile = null,
    IReadOnlyList<string>? UnlockedAchievementIds = null,
    int DeathCount = 0,
    int KillCount = 0,
    IReadOnlyList<string>? UnlockedTitleIds = null,
    string? EquippedTitleId = null,
    int TotalAchievementPoints = 0)
{
    public const int CurrentVersion = 5;

    public static GameProfileRecord Create(GameProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return new GameProfileRecord(
            CurrentVersion,
            null,
            profile.UnlockedAchievementIds.OrderBy(static id => id, StringComparer.Ordinal).ToList(),
            profile.DeathCount,
            profile.KillCount,
            profile.Titles.UnlockedTitleIds.OrderBy(static id => id, StringComparer.Ordinal).ToList(),
            profile.Titles.EquippedTitleId,
            profile.Titles.TotalAchievementPoints);
    }

    public GameProfile Restore()
    {
        if (Profile is not null)
        {
            return Profile;
        }

        var profile = new GameProfile();
        profile.SetUnlockedAchievementIds(UnlockedAchievementIds ?? []);
        profile.SetLifetimeStats(DeathCount, KillCount);
        profile.Titles.UnlockedTitleIds.UnionWith(UnlockedTitleIds ?? []);
        profile.Titles.EquippedTitleId = EquippedTitleId;
        profile.Titles.TotalAchievementPoints = TotalAchievementPoints;
        return profile;
    }
}
