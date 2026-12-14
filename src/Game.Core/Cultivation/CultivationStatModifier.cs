using Game.Core.Model;

namespace Game.Core.Cultivation;

/// <summary>
/// 境界属性修饰器。计算角色因修炼境界获得的属性加成。
/// </summary>
public static class CultivationStatModifier
{
    /// <summary>
    /// 计算指定角色的修炼属性加成。
    /// 境界加成 = 境界定义中的 StatBonuses + 倍率乘算。
    /// 此加成应叠加到角色的基础属性上。
    /// </summary>
    /// <param name="state">角色修炼状态。</param>
    /// <param name="realm">当前境界定义。</param>
    /// <returns>境界提供的属性加成字典。</returns>
    public static IReadOnlyDictionary<StatType, double> CalculateBonuses(
        CharacterCultivationState state,
        CultivationRealmDefinition realm)
    {
        var bonuses = new Dictionary<StatType, double>();
        var multiplier = realm.GetMultiplierForRank(state.Rank);

        foreach (var (statType, bonusValue) in realm.StatBonuses)
        {
            // 固定加值乘以当前重位倍率，体现"境界越高加成越强"
            bonuses[statType] = bonusValue * multiplier;
        }

        return bonuses;
    }

    /// <summary>
    /// 获取角色的境界全局倍率（影响所有属性）。
    /// 用于战斗中的属性乘算。
    /// </summary>
    /// <param name="state">角色修炼状态。</param>
    /// <param name="realm">当前境界定义。</param>
    /// <returns>全局倍率值。</returns>
    public static double GetGlobalMultiplier(
        CharacterCultivationState state,
        CultivationRealmDefinition realm)
    {
        return realm.GetMultiplierForRank(state.Rank);
    }

    /// <summary>
    /// 快速判断角色已达到的境界等级（1-9）。
    /// </summary>
    public static int GetRealmOrder(
        CharacterCultivationState state,
        ICultivationRepository repository)
    {
        if (repository.TryGetRealm(state.RealmId, out var realm))
            return realm.Order;
        return 0;
    }
}
