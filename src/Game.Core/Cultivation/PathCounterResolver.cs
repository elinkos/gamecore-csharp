namespace Game.Core.Cultivation;

/// <summary>
/// 七道克制循环解析器。
/// 依据仙武世界观·七道体系最终版：
/// 人克魔 → 禅克邪 → 玄克诡 → 魔克人 → 妖克禅 → 邪克玄 → 诡克妖
/// 构成六角克制环，加上通（武道）不参与克制。
/// 克制效果：伤害+50~100%。
/// </summary>
public static class PathCounterResolver
{
    /// <summary>
    /// 克制伤害加成系数范围（最小值）。
    /// </summary>
    public const double MinCounterDamageBonus = 0.5;

    /// <summary>
    /// 克制伤害加成系数范围（最大值）。
    /// </summary>
    public const double MaxCounterDamageBonus = 1.0;

    /// <summary>
    /// 判定 pathA 是否克制 pathB（pathA → pathB）。
    /// </summary>
    public static bool Counters(string pathA, string pathB, ICultivationRepository repository)
    {
        if (string.IsNullOrWhiteSpace(pathA) || string.IsNullOrWhiteSpace(pathB))
            return false;

        if (string.Equals(pathA, pathB, StringComparison.Ordinal))
            return false;

        var pathDefA = repository.TryGetPath(pathA, out var pA) ? pA : null;
        return pathDefA?.Counters(pathB) ?? false;
    }

    /// <summary>
    /// 获取 pathA 对 pathB 的克制伤害加成系数。
    /// 如果克制，返回 0.5~1.0（50%~100%额外伤害）；
    /// 如果不克制，返回 0.0。
    /// </summary>
    /// <param name="attackerPathId">攻击方路线。</param>
    /// <param name="defenderPathId">防御方路线。</param>
    /// <param name="repository">修炼仓储。</param>
    /// <param name="attackerRealmOrder">攻击方境界等级(1-9)，境界越高克制系数越高。</param>
    /// <returns>伤害加成系数（0.0=无克制，0.5~1.0=有克制）。</returns>
    public static double GetCounterDamageBonus(
        string attackerPathId,
        string defenderPathId,
        ICultivationRepository repository,
        int attackerRealmOrder = 5)
    {
        if (!Counters(attackerPathId, defenderPathId, repository))
            return 0.0;

        // 境界加成：境界越高，克制效果越强
        // 基础 0.5 + (境界等级-1) / 16 → 一境 0.5, 九境 1.0
        var realmBonus = 0.5 + (attackerRealmOrder - 1) / 16.0;
        return Math.Clamp(realmBonus, MinCounterDamageBonus, MaxCounterDamageBonus);
    }

    /// <summary>
    /// 获取完整的克制关系映射（谁克制谁）。
    /// </summary>
    public static IReadOnlyDictionary<string, string> BuildCounterMap(ICultivationRepository repository)
    {
        var map = new Dictionary<string, string>();
        foreach (var path in repository.GetPaths())
        {
            if (path.CountersPathId is not null)
            {
                map[path.Id] = path.CountersPathId;
            }
        }
        return map;
    }
}
