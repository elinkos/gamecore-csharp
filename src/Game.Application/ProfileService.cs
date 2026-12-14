using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Application;

public sealed class ProfileService
{
    private readonly GameSession _session;
    private readonly IDiagnosticLogger _logger;

    public ProfileService(GameSession session, IDiagnosticLogger? logger = null)
    {
        _session = session;
        _logger = logger ?? NullDiagnosticLogger.Instance;
    }

    private GameProfile Profile => _session.Profile;

    public GameProfileRecord CreateProfileRecord()
    {
        var record = GameProfileRecord.Create(Profile);
        TryLogInfo($"Created game profile record with {Profile.UnlockedAchievementIds.Count} unlocked achievement(s).");
        return record;
    }

    public void LoadProfile(GameProfileRecord profileRecord)
    {
        ArgumentNullException.ThrowIfNull(profileRecord);

        var profile = profileRecord.Restore();
        _session.ReplaceProfile(profile);
        _session.Events.Publish(new ProfileLoadedEvent());
        TryLogInfo($"Loaded game profile with {profile.UnlockedAchievementIds.Count} unlocked achievement(s).");
    }

    public bool UnlockAchievement(string achievementId)
    {
        if (!Profile.UnlockAchievement(achievementId))
        {
            return false;
        }

        _session.Events.Publish(new AchievementUnlockedEvent(achievementId));
        _session.Events.Publish(new ProfileChangedEvent());
        TryLogInfo($"Unlocked achievement: {achievementId}");
        return true;
    }

    public void AddDeaths(int count = 1)
    {
        Profile.AddDeaths(count);
        _session.Events.Publish(new ProfileChangedEvent());
        TryLogInfo($"Added {count} death(s) to game profile.");
    }

    public void AddKills(int count = 1)
    {
        Profile.AddKills(count);
        _session.Events.Publish(new ProfileChangedEvent());
        TryLogInfo($"Added {count} kill(s) to game profile.");
    }

    private void TryLogInfo(string message)
    {
        try
        {
            _logger.Info(message);
        }
        catch
        {
            // 日志是 best-effort：profile 状态已经落地，不能让 logger 失败回滚或中断业务。
        }
    }
}
