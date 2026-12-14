using System.Text.Json.Serialization;
using Game.Core.Model;

namespace Game.Core.Definitions.Skills;

/// <summary>
/// 伤害类型（物理形态）：决定与防御/穿透/物理 DoT 的交互。依据仙武世界观·属性系统.md:79。
/// </summary>
public enum DamageType
{
    /// <summary>切割——刀剑斧等锐器，可触发流血。</summary>
    [JsonStringEnumMemberName("slash")]
    Slash,

    /// <summary>穿刺——弓弩枪戟，高护甲穿透（基础 50%），可穿透敌人。</summary>
    [JsonStringEnumMemberName("pierce")]
    Pierce,

    /// <summary>撕裂——锤棒等钝器，可触发外伤。</summary>
    [JsonStringEnumMemberName("rend")]
    Rend,

    /// <summary>震荡——重型锤类，可眩晕，具破甲或内伤效果。</summary>
    [JsonStringEnumMemberName("impact")]
    Impact,

    /// <summary>直接——真实伤害，无视所有防御和抗性。</summary>
    [JsonStringEnumMemberName("direct")]
    Direct,
}

/// <summary>
/// 伤害类别（元素属性）：决定特殊效果与抗性交互。依据仙武世界观·属性系统.md:88。
/// 无元素时使用 null（纯物理）。
/// </summary>
public enum DamageCategory
{
    /// <summary>烈焰——火系，灼烧 DoT，可扩散。</summary>
    [JsonStringEnumMemberName("fire")]
    Fire,

    /// <summary>寒霜——冰系，冰噬 DoT，可冻结。</summary>
    [JsonStringEnumMemberName("frost")]
    Frost,

    /// <summary>狂雷——雷系，麻痹可打断，连锁传导。</summary>
    [JsonStringEnumMemberName("thunder")]
    Thunder,

    /// <summary>疾风——风系，击退或回退行动条，降命中。</summary>
    [JsonStringEnumMemberName("wind")]
    Wind,

    /// <summary>巨浪——水系，范围冲击，临时降低抗性。</summary>
    [JsonStringEnumMemberName("water")]
    Water,

    /// <summary>磐石——土系，短眩晕/硬直，施法者获防御提升。</summary>
    [JsonStringEnumMemberName("earth")]
    Earth,

    /// <summary>神魂——精神伤害，无视物理防御，受神魂抗性。</summary>
    [JsonStringEnumMemberName("mind")]
    Mind,

    /// <summary>金辉——金属性，短时降低物理防御/抗性。</summary>
    [JsonStringEnumMemberName("metal")]
    Metal,

    /// <summary>木灵——木属性，吸血并小幅回退行动条。</summary>
    [JsonStringEnumMemberName("wood")]
    Wood,

    /// <summary>星辰——星相之力，短时提升自身暴击率。</summary>
    [JsonStringEnumMemberName("star")]
    Star,

    /// <summary>暗影——暗属性，对减益/DoT 目标额外伤害。</summary>
    [JsonStringEnumMemberName("shadow")]
    Shadow,
}

/// <summary>
/// 五行属性（角色先天）：金木水火土。依据仙武世界观·属性系统.md:348。
/// 与灵根（SpiritRootElement，修炼用）正交：五行是战斗属性，灵根是修炼速度/法术威力。
/// </summary>
public enum FiveElement
{
    /// <summary>金——主肃杀、坚固，克木、生水。</summary>
    [JsonStringEnumMemberName("gold")]
    Gold,

    /// <summary>木——主生机、灵活，克土、生火。</summary>
    [JsonStringEnumMemberName("wood")]
    Wood,

    /// <summary>水——主柔韧、变化，克火、生木。</summary>
    [JsonStringEnumMemberName("water")]
    Water,

    /// <summary>火——主爆发、热烈，克金、生土。</summary>
    [JsonStringEnumMemberName("fire")]
    Fire,

    /// <summary>土——主厚重、稳定，克水、生金。</summary>
    [JsonStringEnumMemberName("earth")]
    Earth,
}

/// <summary>
/// 五行与伤害类别/类型的映射。依据仙武世界观·属性系统.md:357。
/// 角色主五行与伤害类别/类型匹配时，该伤害 +10%。
/// </summary>
public static class FiveElementMapper
{
    public const double MatchDamageBonus = 0.1;

    public static IReadOnlySet<DamageCategory> GetCategories(FiveElement element) => element switch
    {
        FiveElement.Gold => new HashSet<DamageCategory> { DamageCategory.Metal },
        FiveElement.Wood => new HashSet<DamageCategory> { DamageCategory.Wood },
        FiveElement.Water => new HashSet<DamageCategory> { DamageCategory.Water, DamageCategory.Frost },
        FiveElement.Fire => new HashSet<DamageCategory> { DamageCategory.Fire },
        FiveElement.Earth => new HashSet<DamageCategory> { DamageCategory.Earth },
        _ => throw new ArgumentOutOfRangeException(nameof(element), element, null),
    };

    public static IReadOnlySet<DamageType> GetDamageTypes(FiveElement element) => element switch
    {
        FiveElement.Gold => new HashSet<DamageType> { DamageType.Slash },
        FiveElement.Wood => new HashSet<DamageType> { DamageType.Rend },
        FiveElement.Water => new HashSet<DamageType>(),
        FiveElement.Fire => new HashSet<DamageType> { DamageType.Impact },
        FiveElement.Earth => new HashSet<DamageType> { DamageType.Pierce },
        _ => throw new ArgumentOutOfRangeException(nameof(element), element, null),
    };

    public static bool Matches(FiveElement element, DamageCategory? category, DamageType damageType)
    {
        if (category is not null && GetCategories(element).Contains(category.Value))
        {
            return true;
        }

        return GetDamageTypes(element).Contains(damageType);
    }
}

/// <summary>
/// 伤害类别到抗性属性的映射。每种元素类别对应独立抗性（依据世界观·属性系统.md:154）。
/// </summary>
public static class DamageCategoryMapper
{
    public static StatType GetResistStat(DamageCategory category) => category switch
    {
        DamageCategory.Fire => StatType.FireResist,
        DamageCategory.Frost => StatType.FrostResist,
        DamageCategory.Thunder => StatType.ThunderResist,
        DamageCategory.Wind => StatType.WindResist,
        DamageCategory.Water => StatType.WaterResist,
        DamageCategory.Earth => StatType.EarthResist,
        DamageCategory.Mind => StatType.MindResist,
        DamageCategory.Metal => StatType.MetalResist,
        DamageCategory.Wood => StatType.WoodResist,
        DamageCategory.Star => StatType.StarResist,
        DamageCategory.Shadow => StatType.ShadowResist,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };
}
