using System.Text.Json.Serialization;
using Game.Core.Model;

namespace Game.Core.Cultivation;

/// <summary>
/// 境界定义。每境有9重（sub-rank），修为满后升重，九重满后突破至下一境。
/// 数据来源：仙武世界观·境界系统（武道九境）
/// </summary>
[method: JsonConstructor]
public sealed record CultivationRealmDefinition(
    string Id,
    string Name,
    string PathId,
    int Order,
    double BreakthroughBaseChance,
    double BaseMultiplier,
    double PerRankIncrement,
    string Description = "")
{
    /// <summary>境界唯一标识，如 "duanti"（锻体）、"tongmai"（通脉）。</summary>
    public string Id { get; set; } = Id;

    /// <summary>境界名称，如 "锻体境"、"通脉境"。</summary>
    public string Name { get; set; } = Name;

    /// <summary>所属路线 ID，如 "tong"。</summary>
    public string PathId { get; set; } = PathId;

    /// <summary>境界序号（1-9），决定路线内顺序。</summary>
    public int Order { get; set; } = Order;

    /// <summary>境界描述。</summary>
    public string Description { get; set; } = Description;

    /// <summary>突破基础概率（0.0 ~ 1.0）。</summary>
    public double BreakthroughBaseChance { get; set; } = BreakthroughBaseChance;

    /// <summary>
    /// 境界倍率基准值。
    /// 实际倍率 = BaseMultiplier + (rank - 1) * PerRankIncrement
    /// 例：锻体 一重=×1.00, 九重=×1.40
    /// </summary>
    public double BaseMultiplier { get; set; } = BaseMultiplier;

    /// <summary>每重倍率增量。如锻体 +0.05/重，通脉 +0.10/重。</summary>
    public double PerRankIncrement { get; set; } = PerRankIncrement;

    /// <summary>突破所需的角色基础属性门槛。</summary>
    public IReadOnlyDictionary<StatType, double> RequiredBaseStats { get; set; } = new Dictionary<StatType, double>();

    /// <summary>突破所需的技能等级门槛，key为技能id，value为所需等级。</summary>
    public IReadOnlyDictionary<string, int> RequiredSkillLevels { get; set; } = new Dictionary<string, int>();

    /// <summary>达到此境界时获得的属性加成（固定值）。</summary>
    public IReadOnlyDictionary<StatType, double> StatBonuses { get; set; } = new Dictionary<StatType, double>();

    /// <summary>达到此境界时获得的突破材料列表（预留未来使用）。</summary>
    public IReadOnlyList<string> RequiredItemIds { get; set; } = [];

    /// <summary>
    /// 计算指定重位的倍率。
    /// </summary>
    /// <param name="rank">重位（1-9）。</param>
    /// <returns>该重的实际倍率值。</returns>
    public double GetMultiplierForRank(int rank)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rank, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rank, 9);
        return BaseMultiplier + (rank - 1) * PerRankIncrement;
    }
}
