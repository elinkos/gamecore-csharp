namespace Game.Core.SpiritRoot;

/// <summary>
/// 灵根五行属性。
/// </summary>
public enum SpiritRootElement { Gold, Wood, Water, Fire, Earth, Thunder, Ice, Wind, Light, Dark, None }

/// <summary>
/// 灵根定义。
/// </summary>
public sealed record SpiritRootDefinition(
    string Id, string Name, string Description,
    SpiritRootElement Element,
    SpiritRootElement? MutationFrom1 = null,
    SpiritRootElement? MutationFrom2 = null,
    double CastBonus = 1.0,
    double LearningRate = 1.0);

/// <summary>
/// 仙武灵根数据（五行+变异）。
/// </summary>
public static class SpiritRootDefinitions
{
    public static readonly SpiritRootDefinition Gold = new("gold", "金灵根", "庚金之气，锐不可当。金系法术威力+50%。",
        SpiritRootElement.Gold, CastBonus: 1.5);
    public static readonly SpiritRootDefinition Wood = new("wood", "木灵根", "乙木之气，生生不息。木系法术威力+50%，治疗+30%。",
        SpiritRootElement.Wood, CastBonus: 1.5);
    public static readonly SpiritRootDefinition Water = new("water", "水灵根", "癸水之气，变幻莫测。水系法术威力+50%。",
        SpiritRootElement.Water, CastBonus: 1.5);
    public static readonly SpiritRootDefinition Fire = new("fire", "火灵根", "丙火之气，焚天煮海。火系法术威力+50%。",
        SpiritRootElement.Fire, CastBonus: 1.5);
    public static readonly SpiritRootDefinition Earth = new("earth", "土灵根", "戊土之气，厚德载物。土系法术威力+50%，防御+30%。",
        SpiritRootElement.Earth, CastBonus: 1.5);

    public static readonly SpiritRootDefinition Thunder = new("thunder", "雷灵根", "金水相生，雷霆万钧。雷系法术威力+100%。",
        SpiritRootElement.Thunder, SpiritRootElement.Gold, SpiritRootElement.Water, 2.0);
    public static readonly SpiritRootDefinition Ice = new("ice", "冰灵根", "水木相生，冰封万里。冰系法术威力+100%，控制+50%。",
        SpiritRootElement.Ice, SpiritRootElement.Water, SpiritRootElement.Wood, 2.0);
    public static readonly SpiritRootDefinition Wind = new("wind", "风灵根", "木火相生，风驰电掣。风系法术威力+100%，速度+50%。",
        SpiritRootElement.Wind, SpiritRootElement.Wood, SpiritRootElement.Fire, 2.0);
    public static readonly SpiritRootDefinition Light = new("light", "光灵根", "火土相生，光耀万物。光系法术威力+100%，治疗+100%。",
        SpiritRootElement.Light, SpiritRootElement.Fire, SpiritRootElement.Earth, 2.0);
    public static readonly SpiritRootDefinition Dark = new("dark", "暗灵根", "土金相生，暗影潜行。暗系法术威力+100%，隐匿+50%。",
        SpiritRootElement.Dark, SpiritRootElement.Earth, SpiritRootElement.Gold, 2.0);

    public static IReadOnlyDictionary<string, SpiritRootDefinition> All { get; } = new Dictionary<string, SpiritRootDefinition>
    {
        ["gold"] = Gold, ["wood"] = Wood, ["water"] = Water,
        ["fire"] = Fire, ["earth"] = Earth,
        ["thunder"] = Thunder, ["ice"] = Ice, ["wind"] = Wind,
        ["light"] = Light, ["dark"] = Dark,
    };
}
