using System.Text.Json.Serialization;

namespace Game.Core.Skill;

/// <summary>
/// 技能类型。
/// </summary>
public enum SkillType { Active, Passive }

/// <summary>
/// 技能消耗类型（劲气相关）。
/// </summary>
public enum EnergyAction { Generate, Consume, None }

/// <summary>
/// 技能效果类型。
/// </summary>
public enum SkillEffectType
{
    Damage, Heal, Buff, Debuff, Control, Shield, DoT, HoT, Special
}

/// <summary>
/// 技能定义。
/// 对应设计文档 03_战斗系统/技能系统.md。
/// </summary>
public sealed record SkillDefinition(
    string Id,
    string Name,
    string Description,
    SkillType Type,
    EnergyAction EnergyAction,
    int EnergyCost,              // 劲气消耗/生成
    SkillEffectType EffectType,
    int BasePower,               // 基础威力
    double ScalingStat,          // 属性系数 (0.0-2.0)
    int CooldownTurns = 0);      // 冷却回合数

/// <summary>
/// 7 道技能树节点。
/// </summary>
public sealed record SkillTreeNode(
    string Id,
    string Name,
    string Description,
    string SkillId,              // 解锁的技能
    IReadOnlyList<string>? PrerequisiteIds = null, // 前置节点ID
    int RequiredLevel = 1,       // 需要技能树等级
    int RequiredRealmStage = 0); // 所需境界阶数

/// <summary>
/// 技能状态（持久化）。
/// </summary>
public sealed class SkillState
{
    /// <summary>已学习的技能ID。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public HashSet<string> LearnedSkillIds { get; } = new();

    /// <summary>技能熟练度 (skillId → proficiency)。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, int> SkillProficiency { get; } = new();

    /// <summary>已解锁的技能树节点。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public HashSet<string> UnlockedNodeIds { get; } = new();

    /// <summary>技能树等级。</summary>
    public int SkillTreeLevel { get; set; } = 1;

    /// <summary>劲气上限。</summary>
    public int MaxEnergy { get; set; } = 100;

    /// <summary>学习技能。</summary>
    public bool LearnSkill(string skillId) => LearnedSkillIds.Add(skillId);

    /// <summary>增加熟练度。</summary>
    public void AddProficiency(string skillId, int amount)
    {
        SkillProficiency.TryGetValue(skillId, out var current);
        SkillProficiency[skillId] = current + amount;
    }

    /// <summary>获取技能等级（基于熟练度）。</summary>
    public int GetSkillLevel(string skillId)
    {
        if (!SkillProficiency.TryGetValue(skillId, out var prof))
            return 0;
        return prof / 100 + 1; // 每 100 熟练度升 1 级
    }

    /// <summary>解锁技能树节点。</summary>
    public bool UnlockNode(string nodeId) => UnlockedNodeIds.Add(nodeId);
}
