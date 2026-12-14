using Game.Core.Achievement;

namespace Game.Application;

/// <summary>
/// 成就/称号系统服务。
/// 对应设计文档 02_角色成长/成就称号系统.md。
/// </summary>
public sealed class AchievementService
{
    private readonly GameSession _session;
    public AchievementService(GameSession session) => _session = session;

    private TitleState Titles => _session.Profile.Titles;

    /// <summary>解锁成就（带称号联动）。</summary>
    public bool UnlockAchievement(string achievementId, AchievementDefinition def)
    {
        if (!_session.Profile.UnlockAchievement(achievementId))
            return false;

        Titles.TotalAchievementPoints += def.Points;

        if (def.TitleUnlockedId is not null)
            Titles.UnlockTitle(def.TitleUnlockedId);

        _session.Events.Publish(new ToastRequestedEvent($"🏆 达成成就：{def.Name}"));
        _session.Events.Publish(new ProfileChangedEvent());
        return true;
    }

    /// <summary>装备称号。</summary>
    public bool EquipTitle(string titleId)
    {
        if (!Titles.EquipTitle(titleId))
        {
            return false;
        }

        _session.Events.Publish(new ProfileChangedEvent());
        return true;
    }

    /// <summary>卸下称号。</summary>
    public void UnequipTitle()
    {
        Titles.UnequipTitle();
        _session.Events.Publish(new ProfileChangedEvent());
    }

    /// <summary>检查特定成就是否解锁。</summary>
    public bool IsUnlocked(string id) =>
        _session.Profile.IsAchievementUnlocked(id);

    /// <summary>已解锁成就数量。</summary>
    public int UnlockedCount =>
        _session.Profile.UnlockedAchievementIds.Count;
}
