using System.Text.Json.Serialization;

namespace Game.Core.Venue;

/// <summary>
/// 场所类型。
/// </summary>
public enum VenueType
{
    Tavern,        // 酒楼 - 接任务/情报
    Shop,          // 商铺 - 购物
    Blacksmith,    // 铁匠铺 - 锻造/修理
    Alchemist,     // 炼丹阁 - 丹药
    Library,       // 藏经阁 - 学习技能
    Temple,        // 寺庙 - 祈福
    Arena,         // 演武场 - 切磋
    Guild,         // 宗门 - 晋阶
    Market,        // 集市 - 交易
    Inn,           // 客栈 - 休息
}

/// <summary>
/// 城镇场所定义。
/// </summary>
public sealed record VenueDefinition(
    string Id,
    string Name,
    VenueType Type,
    string LocationMapId,
    string Description,
    IReadOnlyList<string> AvailableServices);

/// <summary>
/// 场所服务状态。
/// </summary>
public sealed class VenueServiceState
{
    /// <summary>各场所的访问次数。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, int> VisitCounts { get; } = new();

    /// <summary>各场所的解锁状态。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public HashSet<string> UnlockedVenues { get; } = new();

    /// <summary>记录访问。</summary>
    public void RecordVisit(string venueId)
    {
        VisitCounts.TryGetValue(venueId, out var count);
        VisitCounts[venueId] = count + 1;
        UnlockedVenues.Add(venueId);
    }

    /// <summary>获取访问次数。</summary>
    public int GetVisitCount(string venueId) =>
        VisitCounts.GetValueOrDefault(venueId);
}
