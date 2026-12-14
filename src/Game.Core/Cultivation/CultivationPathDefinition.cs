using System.Text.Json.Serialization;

namespace Game.Core.Cultivation;

/// <summary>
/// 修炼路线（道）定义。
/// 8条平行路线：通（武道九境）、人修、禅修、玄修、魔修、妖修、邪修、诡修。
/// 每条路线都能独立走到顶，地位平等。可同时修炼多条，但同修难度大增。
/// </summary>
[method: JsonConstructor]
public sealed record CultivationPathDefinition(
    string Id,
    string Name,
    int Order,
    string Description = "",
    double SpeedModifier = 1.0,
    string? CountersPathId = null,
    string? CounteredByPathId = null)
{
    /// <summary>路线唯一标识，如 "tong"、"renxiu"。</summary>
    public string Id { get; set; } = Id;

    /// <summary>路线名称，如 "武道九境"、"人修·文明证道"。</summary>
    public string Name { get; set; } = Name;

    /// <summary>显示顺序。</summary>
    public int Order { get; set; } = Order;

    /// <summary>路线描述。</summary>
    public string Description { get; set; } = Description;

    /// <summary>
    /// 修炼速度系数。1.0 = 武道标准。
    /// 邪修最快(~0.2)，魔修(~0.4)，诡修(~0.6)，
    /// 玄修中等(~1.0)，人修/禅修较慢(~2.0)，妖修最慢(~3.0)。
    /// 数值越小修炼越快。
    /// </summary>
    public double SpeedModifier { get; set; } = SpeedModifier;

    /// <summary>此路线克制的路线 ID。如人修→"moxiu"。</summary>
    public string? CountersPathId { get; set; } = CountersPathId;

    /// <summary>克制此路线的路线 ID。如人修被→"moxiu"克制。</summary>
    public string? CounteredByPathId { get; set; } = CounteredByPathId;

    /// <summary>与此路线冲突的路线 ID 列表（同修时额外减速）。</summary>
    public IReadOnlyList<string> ConflictPathIds { get; set; } = [];

    /// <summary>该路线包含的境界列表（加载后填充）。</summary>
    [JsonIgnore]
    public IReadOnlyList<CultivationRealmDefinition> Realms { get; private set; } = [];

    [JsonIgnore]
    private bool _isResolved;

    /// <summary>
    /// 从仓储加载该路线的所有境界，按 Order 排序。
    /// </summary>
    public void Resolve(ICultivationRepository repository)
    {
        if (_isResolved) return;
        Realms = repository.GetRealmsByPath(Id)
            .OrderBy(r => r.Order)
            .ToList();
        _isResolved = true;
    }

    /// <summary>
    /// 判断此路线是否与指定路线冲突。
    /// </summary>
    public bool ConflictsWith(string otherPathId) =>
        ConflictPathIds.Contains(otherPathId, StringComparer.Ordinal);

    /// <summary>
    /// 判断此路线是否克制指定路线。
    /// </summary>
    public bool Counters(string otherPathId) =>
        string.Equals(CountersPathId, otherPathId, StringComparison.Ordinal);
}
