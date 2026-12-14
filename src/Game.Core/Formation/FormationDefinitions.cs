using System.Text.Json.Serialization;

namespace Game.Core.Formation;

/// <summary>
/// 阵法功能类型。
/// </summary>
public enum FormationCategory
{
    Attack,     // 攻击型
    Defense,    // 防御型
    Trap,       // 困敌型
    Support,    // 辅助型
    Illusion,   // 幻阵型
    Composite,  // 复合型
}

/// <summary>
/// 阵法等级（凡/元/灵/玄/天/仙/神）。
/// </summary>
public enum FormationGrade
{
    Mortal = 1,    // 凡阶
    Origin = 2,    // 元阶
    Spirit = 3,    // 灵阶
    Mystic = 4,    // 玄阶
    Heaven = 5,    // 天阶
    Immortal = 6,  // 仙阶
    Divine = 7,    // 神阶
}

/// <summary>
/// 阵法定义。
/// 对应设计文档 04_装备法宝/阵法系统详解.md。
/// </summary>
public sealed record FormationDefinition(
    string Id,                // 唯一标识
    string Name,              // 名称
    FormationCategory Category, // 功能类型
    FormationGrade Grade,     // 等级
    int RequiredLevel,        // 所需阵法技能等级
    int MinMembers,           // 最少人数
    int MaxMembers,           // 最多人数
    int SetupTimeMinutes,     // 布置时间（分）
    int HourlyCost,           // 灵石消耗/小时
    IReadOnlyDictionary<string, double> Bonuses, // StatType → 加成百分比
    string? SpecialAbility = null);  // 特殊能力描述

/// <summary>
/// 阵法配置（运行时）。
/// </summary>
public sealed class FormationInstance
{
    public FormationDefinition Definition { get; }

    [JsonInclude]
    public string[] MemberIds { get; private set; }

    [JsonInclude]
    public bool IsActive { get; private set; }

    [JsonInclude]
    public int EnergyRemaining { get; private set; }

    [JsonConstructor]
    public FormationInstance(FormationDefinition definition, string[] memberIds)
    {
        Definition = definition;
        MemberIds = memberIds;
        EnergyRemaining = 1000;
    }

    public void Activate() => IsActive = true;
    public void Deactivate() => IsActive = false;

    /// <summary>消耗能量。</summary>
    public bool ConsumeEnergy(int amount)
    {
        if (EnergyRemaining < amount) return false;
        EnergyRemaining -= amount;
        return true;
    }
}

/// <summary>
/// 阵法状态（持久化在单个存档槽）。
/// </summary>
public sealed class FormationState
{
    /// <summary>已学会的阵法。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public HashSet<string> KnownFormations { get; } = new();

    /// <summary>阵法技能等级（1-100）。</summary>
    public int SkillLevel { get; set; } = 1;

    /// <summary>阵法经验。</summary>
    public int SkillExp { get; set; }

    /// <summary>学会阵法。</summary>
    public void Learn(string formationId) => KnownFormations.Add(formationId);

    /// <summary>添加经验。</summary>
    public void AddExp(int amount)
    {
        SkillExp += amount;
        var required = SkillLevel * 100;
        if (SkillExp >= required && SkillLevel < 100)
        {
            SkillExp -= required;
            SkillLevel++;
        }
    }
}
