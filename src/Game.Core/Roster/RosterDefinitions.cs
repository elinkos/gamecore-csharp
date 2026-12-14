using System.Text.Json.Serialization;

namespace Game.Core.Roster;

/// <summary>
/// 伙伴/战宠资质。
/// </summary>
public enum CompanionQuality { Common, Talent, Hero, Prodigy, Peerless }

/// <summary>
/// 伙伴类型。
/// </summary>
public enum CompanionType { Ally, Pet }

/// <summary>
/// 伙伴定义模板。
/// </summary>
public sealed record CompanionTemplate(
    string Id,
    string Name,
    string Description,
    CompanionType Type,
    CompanionQuality Quality,
    IReadOnlyDictionary<string, int> BaseStats,   // StatType → 值
    int MaxSkillSlots,
    IReadOnlyList<string>? Skills = null);

/// <summary>
/// 伙伴实例（运行时）。
/// </summary>
public sealed class CompanionInstance
{
    public string InstanceId { get; }
    public CompanionTemplate Template { get; }

    [JsonInclude]
    public CompanionQuality Quality { get; private set; }

    [JsonInclude]
    public int Level { get; private set; } = 1;

    public int Experience { get; set; }

    public HashSet<string> LearnedSkillIds { get; set; } = new();

    [JsonConstructor]
    public CompanionInstance(string instanceId, CompanionTemplate template)
    {
        InstanceId = instanceId;
        Template = template;
        Quality = template.Quality;
        if (template.Skills is not null)
            foreach (var s in template.Skills) LearnedSkillIds.Add(s);
    }

    /// <summary>升级。</summary>
    public void AddExperience(int amount)
    {
        Experience += amount;
        while (Experience >= Level * 100) { Experience -= Level * 100; Level++; }
    }

    /// <summary>升资（品质提升一级）。</summary>
    public bool UpgradeQuality()
    {
        if (Quality >= CompanionQuality.Peerless) return false;
        Quality++;
        return true;
    }

    public static CompanionInstance Restore(
        string instanceId,
        CompanionTemplate template,
        CompanionQuality quality,
        int level,
        int experience,
        IEnumerable<string> learnedSkillIds)
    {
        var instance = new CompanionInstance(instanceId, template)
        {
            Quality = quality,
            Level = level,
            Experience = experience,
        };
        instance.LearnedSkillIds.Clear();
        instance.LearnedSkillIds.UnionWith(learnedSkillIds);
        return instance;
    }

    /// <summary>资质系数（属性倍率）。</summary>
    public double QualityMultiplier => Quality switch
    {
        CompanionQuality.Common => 1.0,
        CompanionQuality.Talent => 1.5,
        CompanionQuality.Hero => 2.0,
        CompanionQuality.Prodigy => 3.0,
        CompanionQuality.Peerless => 5.0,
        _ => 1.0,
    };
}

/// <summary>
/// 编队与伙伴状态（持久化）。
/// 对应设计文档 03_战斗系统/编队与养成系统.md。
/// </summary>
public sealed class RosterState
{
    /// <summary>所有伙伴。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, CompanionInstance> Companions { get; } = new();

    /// <summary>阵册预设（最多3套，每套12个ID）。</summary>
    public List<List<string>> FormationPresets { get; set; } = new()
    {
        new(), new(), new()
    };

    /// <summary>激活的阵册索引。</summary>
    public int ActivePresetIndex { get; set; }

    /// <summary>伙伴图鉴（已解锁的模板ID）。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public HashSet<string> BestiaryUnlockedIds { get; } = new();

    /// <summary>添加伙伴。</summary>
    public void AddCompanion(CompanionInstance c) =>
        Companions[c.InstanceId] = c;

    /// <summary>激活阵册（当前出战阵容）。</summary>
    public List<string> ActiveFormation =>
        ActivePresetIndex < FormationPresets.Count
            ? FormationPresets[ActivePresetIndex]
            : FormationPresets[0];

    /// <summary>切换阵册。</summary>
    public void SwitchPreset(int index)
    {
        if (index >= 0 && index < FormationPresets.Count)
            ActivePresetIndex = index;
    }

    /// <summary>记录图鉴。</summary>
    public void UnlockBestiary(string templateId) =>
        BestiaryUnlockedIds.Add(templateId);
}
