using Game.Core.Home;

namespace Game.Application;

/// <summary>
/// 家园系统服务。
/// 对应设计文档 09_世界设定/城池与建筑系统.md 之家园部分。
/// </summary>
public sealed class HomeService
{
    private readonly GameSession _session;

    public HomeService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private HomeState State => _session.State.Home;

    /// <summary>
    /// 升级家园建筑。
    /// </summary>
    public bool UpgradeBuilding(BuildingType type)
    {
        var currentLevel = State.GetBuildingLevel(type);
        if (currentLevel >= 5) return false;

        // TODO: 检查升级所需材料
        State.UpgradeBuilding(type);

        _session.Events.Publish(new ToastRequestedEvent(
            $"🏠 {GetBuildingName(type)} 升级到 {currentLevel + 1} 级！"));

        return true;
    }

    /// <summary>
    /// 获取指定建筑当前等级的效果值。
    /// </summary>
    public double GetBuildingEffect(BuildingType type)
    {
        return State.GetBuildingLevel(type) switch
        {
            0 => 0.0,
            1 => 0.1,
            2 => 0.2,
            3 => 0.4,
            4 => 0.6,
            5 => 1.0,
            _ => 0.0,
        };
    }

    private static string GetBuildingName(BuildingType type) => type switch
    {
        BuildingType.MainHall => "主厅",
        BuildingType.HerbGarden => "药园",
        BuildingType.AlchemyRoom => "丹房",
        BuildingType.TrainingRoom => "练功房",
        BuildingType.Warehouse => "仓库",
        BuildingType.GuestRoom => "客房",
        BuildingType.Library => "藏经阁",
        BuildingType.Forge => "锻造铺",
        BuildingType.BeastGarden => "灵兽园",
        _ => type.ToString(),
    };
}
