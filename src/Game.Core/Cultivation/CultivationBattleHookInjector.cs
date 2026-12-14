namespace Game.Core.Cultivation;

/// <summary>
/// 修炼境界战斗 Hook 注入器。
/// 负责在战斗伤害计算中注入：
/// 1. 境界压制 — 高境界对低境界的额外伤害
/// 2. 克制加成 — 七道克制循环的伤害加成
/// </summary>
public static class CultivationBattleHookInjector
{
    /// <summary>
    /// 境界压制基础倍率：每层境界差距提供 5% 额外伤害。
    /// 4层差距封顶（20% 额外伤害）。
    /// </summary>
    public const double RealmSuppressionPerLevel = 0.05;

    /// <summary>
    /// 境界压制最大差距（超过此值按此计算）。
    /// </summary>
    public const int RealmSuppressionMaxGap = 4;

    /// <summary>
    /// 境界压制最大加成。
    /// </summary>
    public const double RealmSuppressionMaxBonus = RealmSuppressionPerLevel * RealmSuppressionMaxGap; // 0.20

    /// <summary>
    /// 获取攻击者在修炼路线上的最高境界序号（1~9）。
    /// 如果没有修炼任何路线，返回 0。
    /// </summary>
    public static int GetHighestRealmOrder(
        IReadOnlyDictionary<string, CharacterCultivationState> cultivationStates,
        ICultivationRepository repository)
    {
        if (cultivationStates.Count == 0)
            return 0;

        var maxOrder = 0;
        foreach (var (pathId, state) in cultivationStates)
        {
            var path = repository.TryGetPath(pathId, out var p) ? p : null;
            if (path is null) continue;

            // Find the realm order from the realm definition
            var realm = path.Realms.FirstOrDefault(r =>
                string.Equals(r.Id, state.RealmId, StringComparison.Ordinal));
            if (realm is not null && realm.Order > maxOrder)
            {
                maxOrder = realm.Order;
            }
        }
        return maxOrder;
    }

    /// <summary>
    /// 获取角色的主要战斗路线（境界最高的路线 ID）。
    /// </summary>
    public static string? GetPrimaryPath(
        IReadOnlyDictionary<string, CharacterCultivationState> cultivationStates,
        ICultivationRepository repository)
    {
        if (cultivationStates.Count == 0)
            return null;

        string? bestPathId = null;
        var bestOrder = 0;

        foreach (var (pathId, state) in cultivationStates)
        {
            var path = repository.TryGetPath(pathId, out var p) ? p : null;
            if (path is null) continue;

            var realm = path.Realms.FirstOrDefault(r =>
                string.Equals(r.Id, state.RealmId, StringComparison.Ordinal));
            var order = realm?.Order ?? 0;

            if (order > bestOrder)
            {
                bestOrder = order;
                bestPathId = pathId;
            }
        }

        return bestPathId;
    }

    /// <summary>
    /// 计算境界压制的最终伤害加成系数。
    /// 返回 1.0 = 无加成，>1.0 = 额外伤害。
    /// </summary>
    /// <param name="sourceRealmOrder">攻击方最高境界序号 (1~9)。</param>
    /// <param name="targetRealmOrder">防御方最高境界序号 (1~9)。</param>
    /// <returns>伤害倍率，如 1.15 = +15% 伤害。</returns>
    public static double CalculateRealmSuppressionMultiplier(int sourceRealmOrder, int targetRealmOrder)
    {
        if (sourceRealmOrder <= 0 || targetRealmOrder <= 0)
            return 1.0;

        var gap = sourceRealmOrder - targetRealmOrder;
        if (gap <= 0)
            return 1.0;

        var clampedGap = Math.Min(gap, RealmSuppressionMaxGap);
        return 1.0 + clampedGap * RealmSuppressionPerLevel;
    }

    /// <summary>
    /// 计算路线克制加成系数。
    /// 返回 1.0 = 无克制，>1.0 = 额外伤害。
    /// </summary>
    public static double CalculatePathCounterMultiplier(
        string? sourcePathId,
        string? targetPathId,
        ICultivationRepository repository,
        int sourceRealmOrder = 5)
    {
        if (sourcePathId is null || targetPathId is null)
            return 1.0;

        var bonus = PathCounterResolver.GetCounterDamageBonus(
            sourcePathId, targetPathId, repository, sourceRealmOrder);

        return bonus > 0 ? 1.0 + bonus : 1.0;
    }

}
