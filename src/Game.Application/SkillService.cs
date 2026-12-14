using Game.Core.Skill;

namespace Game.Application;

/// <summary>
/// 技能系统服务。
/// 对应设计文档 03_战斗系统/技能系统.md。
/// </summary>
public sealed class SkillService
{
    private readonly GameSession _session;
    public SkillService(GameSession session) => _session = session;

    private SkillState State => _session.State.Skills;

    /// <summary>学习技能。</summary>
    public bool LearnSkill(string skillId)
    {
        if (!State.LearnSkill(skillId)) return false;
        _session.Events.Publish(new ToastRequestedEvent($"📖 学会新技能！"));
        return true;
    }

    /// <summary>解锁技能树节点。</summary>
    public bool UnlockNode(string nodeId, IReadOnlyList<string>? prerequisites = null)
    {
        if (prerequisites is not null)
        {
            foreach (var prereq in prerequisites)
            {
                if (!State.UnlockedNodeIds.Contains(prereq))
                    return false;
            }
        }

        var unlocked = State.UnlockNode(nodeId);
        if (unlocked)
        {
        }
        return unlocked;
    }

    /// <summary>增加技能熟练度。</summary>
    public void AddProficiency(string skillId, int amount)
    {
        State.AddProficiency(skillId, amount);
    }

    /// <summary>获取技能等级。</summary>
    public int GetSkillLevel(string skillId) => State.GetSkillLevel(skillId);

    /// <summary>判断是否已学习技能。</summary>
    public bool KnowsSkill(string skillId) =>
        State.LearnedSkillIds.Contains(skillId);

    /// <summary>升级技能树等级（消耗资源）。</summary>
    public bool UpgradeSkillTree()
    {
        State.SkillTreeLevel++;
        State.MaxEnergy += 10; // 每级+10劲气上限
        _session.Events.Publish(new ToastRequestedEvent(
            $"技能树升级到 {State.SkillTreeLevel} 级，劲气上限 +10"));
        return true;
    }
}
