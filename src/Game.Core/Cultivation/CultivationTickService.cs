using Game.Core.Model;

namespace Game.Core.Cultivation;

/// <summary>
/// 修炼进度推进服务。
/// 时间驱动：每次 tick 推进角色在指定路线上的修炼进度。
/// </summary>
public static class CultivationTickService
{
    /// <summary>
    /// 每次修炼 tick 获得的基础修为增量（占当前重位进度的比例）。
    /// 基础值为 0.01（1%），受悟性加成。
    /// </summary>
    public const double BaseTickProgress = 0.01;

    /// <summary>
    /// 悟性对修炼速度的加成系数：每点悟性提高 1% 修炼速度。
    /// </summary>
    public const double WuxingSpeedBonusPerPoint = 0.01;

    /// <summary>
    /// 推进一次修炼 tick（无效率修正，用于单道修炼）。
    /// </summary>
    public static (CharacterCultivationState NewState, TickResult Result) Tick(
        CharacterCultivationState state,
        CultivationRealmDefinition realm,
        IReadOnlyDictionary<StatType, int> baseStats) =>
        Tick(state, realm, baseStats, efficiencyMultiplier: 1.0, speedModifier: 1.0);

    /// <summary>
    /// 推进一次修炼 tick（含多道效率和路线速度修正）。
    /// </summary>
    /// <param name="state">当前修炼状态。</param>
    /// <param name="realm">当前境界定义。</param>
    /// <param name="baseStats">角色基础属性。</param>
    /// <param name="efficiencyMultiplier">多道同修效率系数（0.01~1.0）。由 PathConflictResolver 计算。</param>
    /// <param name="speedModifier">路线速度系数（1.0=标准）。邪修更快(~0.2)，妖修更慢(~3.0)。</param>
    /// <returns>更新后的修炼状态，以及 tick 结果描述。</returns>
    public static (CharacterCultivationState NewState, TickResult Result) Tick(
        CharacterCultivationState state,
        CultivationRealmDefinition realm,
        IReadOnlyDictionary<StatType, int> baseStats,
        double efficiencyMultiplier,
        double speedModifier)
    {
        // 每 tick 基础进度
        var progressGain = BaseTickProgress;

        // 悟性加成
        var wuxing = baseStats.GetValueOrDefault(StatType.Wuxing, 0);
        progressGain *= (1.0 + wuxing * WuxingSpeedBonusPerPoint);

        // 境界越高，修炼越慢（高阶每重需要更多修为）
        var realmMultiplier = realm.GetMultiplierForRank(state.Rank);
        progressGain /= Math.Sqrt(realmMultiplier);

        // 突破门槛附近减速：九重时修炼效率降低到 30%
        if (state.Rank >= CharacterCultivationState.MaxRank)
        {
            progressGain *= 0.3;
        }

        // 七道路线速度修正（数值越小越快）
        progressGain /= speedModifier;

        // 多道同修效率修正
        progressGain *= efficiencyMultiplier;

        // 应用进度
        var newState = state.AddProgress(progressGain);

        // 检查是否可升重
        if (newState.CanRankUp)
        {
            newState = newState.RankUp();
            return (newState, new TickResult(TickResultType.RankedUp, state.RealmId, state.Rank + 1, newState.RealmId, newState.Rank));
        }

        // 检查是否达到九重满进度（可突破）
        if (newState.CanAttemptBreakthrough)
        {
            return (newState, new TickResult(TickResultType.ReadyForBreakthrough, state.RealmId, state.Rank, newState.RealmId, newState.Rank));
        }

        return (newState, new TickResult(TickResultType.Progressed, state.RealmId, state.Rank, newState.RealmId, newState.Rank));
    }

    /// <summary>
    /// Tick 结果类型。
    /// </summary>
    public enum TickResultType
    {
        /// <summary>普通进度推进。</summary>
        Progressed,
        /// <summary>自动升重。</summary>
        RankedUp,
        /// <summary>九重满进度，可尝试突破。</summary>
        ReadyForBreakthrough,
    }

    /// <summary>
    /// 一次修炼 tick 的结果。
    /// </summary>
    public sealed record TickResult(
        TickResultType Type,
        string FromRealmId,
        int FromRank,
        string ToRealmId,
        int ToRank)
    {
        public bool DidRankUp => Type == TickResultType.RankedUp;
        public bool IsReadyForBreakthrough => Type == TickResultType.ReadyForBreakthrough;
        public bool DidProgress => Type == TickResultType.Progressed;
    }
}
