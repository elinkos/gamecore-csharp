using System.Text.Json.Serialization;

namespace Game.Core.Home;

/// <summary>
/// 家园建筑类型。
/// </summary>
public enum BuildingType
{
    /// <summary>主厅 - 家园等级核心</summary>
    MainHall,
    /// <summary>药园 - 种植灵药</summary>
    HerbGarden,
    /// <summary>丹房 - 炼丹加成</summary>
    AlchemyRoom,
    /// <summary>练功房 - 修炼加速</summary>
    TrainingRoom,
    /// <summary>仓库 - 存储扩展</summary>
    Warehouse,
    /// <summary>客房 - 接待访客</summary>
    GuestRoom,
    /// <summary>藏经阁 - 技能研究</summary>
    Library,
    /// <summary>锻造铺 - 装备锻造</summary>
    Forge,
    /// <summary>灵兽园 - 灵兽养殖</summary>
    BeastGarden,
}

/// <summary>
/// 家园建筑定义。
/// </summary>
public sealed record BuildingDefinition(
    BuildingType Type,
    string Name,
    string Description,
    int MaxLevel = 5,
    IReadOnlyDictionary<int, BuildingLevelInfo>? LevelInfo = null);

/// <summary>
/// 建筑每级信息。
/// </summary>
public sealed record BuildingLevelInfo(
    int Level,
    string Description,
    IReadOnlyDictionary<string, int> UpgradeCosts,  // ItemId → Quantity
    double EffectValue);  // 效果值（如修炼加速 %）

/// <summary>
/// 家园状态。
/// </summary>
public sealed class HomeState
{
    /// <summary>家园等级（1-5）。</summary>
    public int Level { get; set; } = 1;

    /// <summary>各建筑等级。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<BuildingType, int> BuildingLevels { get; } = new();

    /// <summary>当前灵气值（影响种植）。</summary>
    public int SpiritEnergy { get; set; } = 100;

    /// <summary>最大灵气值。</summary>
    public int MaxSpiritEnergy { get; set; } = 100;

    /// <summary>获取建筑等级。</summary>
    public int GetBuildingLevel(BuildingType type) =>
        BuildingLevels.TryGetValue(type, out var level) ? level : 0;

    /// <summary>升级建筑。</summary>
    public void UpgradeBuilding(BuildingType type)
    {
        var current = GetBuildingLevel(type);
        BuildingLevels[type] = current + 1;
    }
}
