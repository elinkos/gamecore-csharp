using Game.Core.Cultivation;

namespace Game.Core.DeathPenalty;

/// <summary>
/// 死亡惩罚计算器。纯静态，无副作用。
/// 根据设计文档 02_角色成长/死亡惩罚系统.md 实现。
/// </summary>
public static class DeathPenaltyCalculator
{
    // ── 境界分级常量 ──

    /// <summary>锻体境~凝气境 (Order ≤ 2)</summary>
    public const double LowRealmProgressLoss = 0.05;
    /// <summary>先天境~宗师境 (Order 3-4)</summary>
    public const double MidRealmProgressLoss = 0.08;
    /// <summary>真意境~通玄境 (Order 5-6)</summary>
    public const double HighRealmProgressLoss = 0.10;
    /// <summary>天人境及以上 (Order ≥ 7)</summary>
    public const double PeakRealmProgressLoss = 0.15;

    /// <summary>新手保护时长（游戏内时间，小时）</summary>
    public const double NewbieProtectionHours = 10.0;

    /// <summary>虚弱状态全属性惩罚（百分比，负值）</summary>
    public const double WeaknessStatPenalty = -0.20;

    /// <summary>虚弱状态持续秒数</summary>
    public const double WeaknessDurationSeconds = 300.0; // 5分钟

    /// <summary>安全点复活虚弱时间（秒）</summary>
    public const double SafeReviveWeaknessDuration = 300.0;

    /// <summary>原地复活无虚弱</summary>
    public const double InstantReviveWeaknessDuration = 0.0;

    // ── 新手保护 ──

    /// <summary>新手保护最高境界序号（含），宗师境 = 4</summary>
    public const int NewbieProtectionMaxRealmOrder = 4;

    // ── 复活丹 ──

    /// <summary>复活丹恢复生命比例</summary>
    public const double RevivePillHpRatio = 0.50;
    /// <summary>复活丹恢复真气比例</summary>
    public const double RevivePillMpRatio = 0.50;
    /// <summary>复活丹无敌保护秒数</summary>
    public const double RevivePillInvincibleDuration = 3.0;

    /// <summary>
    /// 获取死亡修为损失比例。
    /// </summary>
    /// <param name="realmOrder">境界序号 (1-9)</param>
    /// <returns>损失比例 (0.0~1.0)</returns>
    public static double GetProgressLossRate(int realmOrder)
    {
        return realmOrder switch
        {
            <= 2 => LowRealmProgressLoss,
            <= 4 => MidRealmProgressLoss,
            <= 6 => HighRealmProgressLoss,
            _ => PeakRealmProgressLoss,
        };
    }

    /// <summary>
    /// 判断角色是否受新手保护（不计死亡惩罚）。
    /// 游玩 < 10 小时 或 最高境界 ≤ 宗师境。
    /// </summary>
    /// <param name="isNewPlaythrough">是否还在新手保护时间窗口内。</param>
    /// <param name="highestRealmOrder">角色最高境界序号。</param>
    public static bool IsNewbieProtected(bool isNewPlaythrough, int highestRealmOrder)
    {
        if (isNewPlaythrough)
            return true;

        if (highestRealmOrder <= NewbieProtectionMaxRealmOrder)
            return true;

        return false;
    }

    /// <summary>
    /// 计算死亡一次后的修为惩罚状态。
    /// </summary>
    /// <param name="state">当前修炼状态。</param>
    /// <param name="realmOrder">当前境界序号。</param>
    /// <param name="isProtected">是否受新手保护。</param>
    /// <returns>惩罚后的新状态，如无变化则返回原状态。</returns>
    public static CharacterCultivationState ApplyProgressLoss(
        CharacterCultivationState state,
        int realmOrder,
        bool isProtected)
    {
        if (isProtected)
            return state;

        var lossRate = GetProgressLossRate(realmOrder);
        var newProgress = Math.Max(0.0, state.Progress - lossRate);

        // 修为保护：不会跌落境界重数，最低保留当前重基础修为（Progress 0）
        return state with { Progress = newProgress };
    }

    /// <summary>
    /// 获取虚弱状态持续时间（秒）。
    /// </summary>
    /// <param name="hasInstantRevive">是否原地复活（消耗品/技能）</param>
    public static double GetWeaknessDuration(bool hasInstantRevive)
    {
        return hasInstantRevive ? InstantReviveWeaknessDuration : SafeReviveWeaknessDuration;
    }
}
