namespace Game.Core.Model;

public static class StatCatalog
{
    private sealed record StatDefinition(
        StatType StatType,
        string Code,
        string DisplayNameCn,
        bool IsTenDimension = false);

    private static readonly IReadOnlyList<StatDefinition> Definitions =
    [
        new(StatType.Quanzhang, "quanzhang", "拳掌", IsTenDimension: true),
        new(StatType.Jianfa, "jianfa", "剑法", IsTenDimension: true),
        new(StatType.Daofa, "daofa", "刀法", IsTenDimension: true),
        new(StatType.Qimen, "qimen", "奇门", IsTenDimension: true),
        new(StatType.Bili, "bili", "力道", IsTenDimension: true),
        new(StatType.Shenfa, "shenfa", "身法", IsTenDimension: true),
        new(StatType.Wuxing, "wuxing", "悟性", IsTenDimension: true),
        new(StatType.Fuyuan, "fuyuan", "福缘", IsTenDimension: true),
        new(StatType.Gengu, "gengu", "根骨", IsTenDimension: true),
        new(StatType.Dingli, "dingli", "定力", IsTenDimension: true),
        new(StatType.Wuxue, "wuxue", "武学点"),
        new(StatType.MaxHp, "max_hp", "气血上限"),
        new(StatType.MaxMp, "max_mp", "内力上限"),
        new(StatType.Attack, "attack", "攻击力"),
        new(StatType.Defence, "defence", "防御力"),
        new(StatType.Evasion, "evasion", "闪避率"),
        new(StatType.Accuracy, "accuracy", "命中率"),
        new(StatType.CritChance, "crit_chance", "暴击率"),
        new(StatType.CritMult, "crit_mult", "暴击伤害"),
        new(StatType.AntiCritChance, "anti_crit_chance", "抗暴率"),
        new(StatType.Lifesteal, "lifesteal", "吸血"),
        new(StatType.AntiDebuff, "anti_debuff", "抗异常"),
        new(StatType.Speed, "speed", "集气速度"),
        new(StatType.Movement, "movement", "移动力"),
        new(StatType.MaxAegis, "max_aegis", "罡气上限"),
        new(StatType.MaxStamina, "max_stamina", "体力上限"),
        new(StatType.MaxEnergy, "max_energy", "精力上限"),
        new(StatType.Xinzhi, "xinzhi", "心智"),
        new(StatType.Xinxing, "xinxing", "心性"),
        new(StatType.Meili, "meili", "魅力"),
        new(StatType.Neixi, "neixi", "内息"),
        new(StatType.Tipo, "tipo", "体魄"),
        new(StatType.Xinshen, "xinshen", "心神"),
        new(StatType.Shouming, "shouming", "守明"),
        new(StatType.Yazhi, "yazhi", "压制"),
        new(StatType.Zhaojia, "zhaojia", "招架"),
        new(StatType.Dongcha, "dongcha", "洞察"),
        new(StatType.Yizhi, "yizhi", "意志"),
        new(StatType.Naixing, "naixing", "耐性"),
        new(StatType.Zhuanzhu, "zhuanzhu", "专注"),
        new(StatType.Jianren, "jianren", "坚韧"),
        new(StatType.FireResist, "fire_resist", "烈焰抗性"),
        new(StatType.FrostResist, "frost_resist", "寒霜抗性"),
        new(StatType.ThunderResist, "thunder_resist", "狂雷抗性"),
        new(StatType.WindResist, "wind_resist", "疾风抗性"),
        new(StatType.WaterResist, "water_resist", "巨浪抗性"),
        new(StatType.EarthResist, "earth_resist", "磐石抗性"),
        new(StatType.MindResist, "mind_resist", "神魂抗性"),
        new(StatType.MetalResist, "metal_resist", "金辉抗性"),
        new(StatType.WoodResist, "wood_resist", "木灵抗性"),
        new(StatType.StarResist, "star_resist", "星辰抗性"),
        new(StatType.ShadowResist, "shadow_resist", "暗影抗性"),
    ];

    private static readonly IReadOnlyDictionary<StatType, StatDefinition> DefinitionsByType =
        Definitions.ToDictionary(definition => definition.StatType);

    private static readonly IReadOnlyDictionary<string, StatType> Aliases =
        BuildAliases();

    public static IReadOnlyList<StatType> TenDimensionStats { get; } =
        Definitions.Where(static definition => definition.IsTenDimension)
            .Select(static definition => definition.StatType)
            .ToArray();

    public static IReadOnlyList<StatType> MinusMaxPointsStats { get; } =
    [
        StatType.MaxHp,
        StatType.MaxMp,
        ..TenDimensionStats,
    ];

    public static string GetCode(StatType statType)
    {
        if (DefinitionsByType.TryGetValue(statType, out var definition))
        {
            return definition.Code;
        }

        throw new ArgumentOutOfRangeException(nameof(statType), statType, null);
    }

    public static string GetDisplayNameCn(StatType statType)
    {
        if (DefinitionsByType.TryGetValue(statType, out var definition))
        {
            return definition.DisplayNameCn;
        }

        throw new ArgumentOutOfRangeException(nameof(statType), statType, null);
    }

    public static StatType Parse(string raw)
    {
        if (TryParse(raw, out var statType))
        {
            return statType;
        }

        throw new InvalidOperationException($"Unsupported stat name '{raw}'.");
    }

    public static bool TryParse(string? raw, out StatType statType)
    {
        if (!string.IsNullOrWhiteSpace(raw) && Aliases.TryGetValue(raw.Trim(), out statType))
        {
            return true;
        }

        statType = default;
        return false;
    }

    private static IReadOnlyDictionary<string, StatType> BuildAliases()
    {
        var aliases = new Dictionary<string, StatType>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in Definitions)
        {
            aliases.Add(definition.DisplayNameCn, definition.StatType);
            aliases.Add(definition.Code, definition.StatType);
        }
        aliases.Add("maxhp", StatType.MaxHp);
        aliases.Add("maxmp", StatType.MaxMp);
        aliases.Add("臂力", StatType.Bili);

        return aliases;
    }
}
