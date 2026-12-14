using Game.Core.Model;

namespace Game.Core.Cultivation;

/// <summary>
/// 突破计算器。判断角色是否满足突破条件，计算突破成功率。
/// 突破 = 从当前境界九重 → 下一境界一重。
/// </summary>
public static class BreakthroughCalculator
{
    /// <summary>
    /// 突破结果。
    /// </summary>
    public enum BreakthroughResult
    {
        /// <summary>条件不足，无法尝试突破。</summary>
        InsufficientRequirements,
        /// <summary>突破失败，修为受损。</summary>
        Failed,
        /// <summary>突破成功。</summary>
        Succeeded,
    }

    /// <summary>
    /// 突破判定结果。
    /// </summary>
    public sealed record BreakthroughOutcome(
        BreakthroughResult Result,
        double SuccessProbability,
        string? FailureReason = null)
    {
        public bool CanAttempt => Result != BreakthroughResult.InsufficientRequirements;
        public bool IsSuccess => Result == BreakthroughResult.Succeeded;
    }

    /// <summary>
    /// 判断角色是否可以尝试突破到下一境界。
    /// </summary>
    /// <param name="state">角色当前修炼状态。</param>
    /// <param name="currentRealm">当前境界定义。</param>
    /// <param name="nextRealm">目标境界定义（可为 null 表示已是最后一境）。</param>
    /// <param name="baseStats">角色基础属性（用于属性门槛判定）。</param>
    /// <param name="skillLevels">角色技能等级（用于技能门槛判定，key为技能id）。</param>
    /// <param name="heartDemon">当前心魔值（0–100），影响突破成功率。</param>
    /// <returns>突破判定结果。</returns>
    public static BreakthroughOutcome Evaluate(
        CharacterCultivationState state,
        CultivationRealmDefinition currentRealm,
        CultivationRealmDefinition? nextRealm,
        IReadOnlyDictionary<StatType, int> baseStats,
        IReadOnlyDictionary<string, int>? skillLevels = null,
        int heartDemon = 0)
    {
        // 已经是最后一境
        if (nextRealm is null)
        {
            return new BreakthroughOutcome(
                BreakthroughResult.InsufficientRequirements,
                0.0,
                "已达修炼尽头，无可突破之境。");
        }

        // 必须九重满进度
        if (!state.CanAttemptBreakthrough)
        {
            return new BreakthroughOutcome(
                BreakthroughResult.InsufficientRequirements,
                0.0,
                $"当前境界未满九重（当前第{state.Rank}重，进度{state.Progress:P0}），无法突破。");
        }

        // 检查属性门槛
        foreach (var (statType, requiredValue) in nextRealm.RequiredBaseStats)
        {
            var currentValue = baseStats.GetValueOrDefault(statType, 0);
            if (currentValue < requiredValue)
            {
                return new BreakthroughOutcome(
                    BreakthroughResult.InsufficientRequirements,
                    0.0,
                    $"{FormatStatName(statType)}不足（需要{requiredValue}，当前{currentValue}）。");
            }
        }

        // 检查技能门槛
        if (nextRealm.RequiredSkillLevels.Count > 0)
        {
            var resolvedSkillLevels = skillLevels ?? new Dictionary<string, int>();
            foreach (var (skillId, requiredLevel) in nextRealm.RequiredSkillLevels)
            {
                var currentLevel = resolvedSkillLevels.GetValueOrDefault(skillId, 0);
                if (currentLevel < requiredLevel)
                {
                    return new BreakthroughOutcome(
                        BreakthroughResult.InsufficientRequirements,
                        0.0,
                        $"技能'{skillId}'等级不足（需要{requiredLevel}级，当前{currentLevel}级）。");
                }
            }
        }

        // 基础成功率
        var successChance = nextRealm.BreakthroughBaseChance;

        // 悟性加成：每点 Wuxing 提高 0.5% 成功率
        var wuxingBonus = baseStats.GetValueOrDefault(StatType.Wuxing, 0) * 0.005;
        successChance += wuxingBonus;

        // 福缘加成：每点 Fuyuan 提高 0.3% 成功率
        var fuyuanBonus = baseStats.GetValueOrDefault(StatType.Fuyuan, 0) * 0.003;
        successChance += fuyuanBonus;

        // 心魔惩罚：心魔 > SafeThreshold 时每点 -0.5%
        var heartDemonPenalty = HeartDemonCalculator.CalculateBreakthroughPenalty(heartDemon);
        successChance += heartDemonPenalty;

        // 上限 95%，下限保留 1%
        successChance = Math.Clamp(successChance, 0.01, 0.95);

        return new BreakthroughOutcome(
            BreakthroughResult.Failed,
            successChance);
    }

    /// <summary>
    /// 执行突破掷骰。
    /// </summary>
    /// <param name="outcome">Evaluate 的结果。</param>
    /// <param name="random">随机数生成器（0.0~1.0）。</param>
    /// <returns>突破是否成功。</returns>
    public static BreakthroughOutcome Roll(BreakthroughOutcome outcome, double random)
    {
        if (!outcome.CanAttempt)
            return outcome;

        return random <= outcome.SuccessProbability
            ? outcome with { Result = BreakthroughResult.Succeeded }
            : outcome;
    }

    /// <summary>
    /// 突破失败后的修为损失比例。
    /// 损失当前重位进度的一半。
    /// </summary>
    public static double GetFailureProgressPenalty() => 0.5;

    private static string FormatStatName(StatType stat) => stat switch
    {
        StatType.Bili => "臂力",
        StatType.Dingli => "定力",
        StatType.Fuyuan => "福缘",
        StatType.Gengu => "根骨",
        StatType.Jianfa => "剑法",
        StatType.Daofa => "刀法",
        StatType.Quanzhang => "拳掌",
        StatType.Qimen => "奇门",
        StatType.Shenfa => "身法",
        StatType.Wuxing => "悟性",
        _ => stat.ToString(),
    };
}
