namespace Game.Core.Cultivation;

/// <summary>
/// 心魔计算器。纯静态，无副作用。
/// </summary>
public static class HeartDemonCalculator
{
    /// <summary>心魔最大值</summary>
    public const int MaxValue = 100;
    /// <summary>正常</summary>
    public const int NormalThreshold = 20;
    /// <summary>轻度心魔</summary>
    public const int MildThreshold = 40;
    /// <summary>中度心魔</summary>
    public const int ModerateThreshold = 60;
    /// <summary>重度心魔</summary>
    public const int SevereThreshold = 80;
    /// <summary>极度心魔</summary>
    public const int ExtremeThreshold = 99;

    /// <summary>完全入魔的心魔阈值</summary>
    public const int DemonizedThreshold = 100;

    /// <summary>基础突破心魔阈值（心魔 ≤ 此值不影响突破）</summary>
    public const int BreakthroughSafeThreshold = 30;

    // ── 心魔增长 ──

    /// <summary>普通杀戮（每次）</summary>
    public const int KillingInnocentGain = 5;
    /// <summary>使用禁术（每次）</summary>
    public const int ForbiddenArtGain = 10;
    /// <summary>吞噬他人修为（每次）</summary>
    public const int DevourGain = 20;
    /// <summary>修炼魔功（每天）</summary>
    public const int PracticeDemonicArtDaily = 1;
    /// <summary>突破失败（每次）</summary>
    public const int BreakthroughFailureGain = 8;
    /// <summary>血祭（每次）</summary>
    public const int BloodSacrificeGain = 30;

    // ── 心魔降低 ──

    /// <summary>打坐调息（每天）</summary>
    public const int MeditationDaily = 1;
    /// <summary>行善积德（每次）</summary>
    public const int GoodDeedReduce = 5;
    /// <summary>清心丹（每颗）</summary>
    public const int ClearMindPillReduce = 10;
    /// <summary>渡心魔劫成功</summary>
    public const int SurviveCrisisReduce = 50;

    // ── 入魔战斗修正 ──

    /// <summary>轻度入魔攻击加成</summary>
    public const double MildAttackBonus = 0.50;
    /// <summary>轻度入魔防御惩罚</summary>
    public const double MildDefensePenalty = 0.30;
    /// <summary>中度入魔攻击加成</summary>
    public const double ModerateAttackBonus = 1.00;
    /// <summary>中度入魔防御惩罚</summary>
    public const double ModerateDefensePenalty = 0.50;
    /// <summary>重度入魔攻击加成</summary>
    public const double SevereAttackBonus = 2.00;
    /// <summary>重度入魔防御惩罚</summary>
    public const double SevereDefensePenalty = 0.70;

    /// <summary>
    /// 获取心魔等级名称。
    /// </summary>
    public static string GetLevelName(int heartDemon)
    {
        return heartDemon switch
        {
            < 0 => "未知",
            <= NormalThreshold => "道心清明",
            <= MildThreshold => "心浮气躁",
            <= ModerateThreshold => "心魔暗生",
            <= SevereThreshold => "心魔缠身",
            <= ExtremeThreshold => "心魔深种",
            DemonizedThreshold => "完全入魔",
            _ => "未知"
        };
    }

    /// <summary>
    /// 心魔对突破成功率的惩罚（百分比，负值）。
    /// 心魔 ≤ SafeThreshold 无惩罚；之后每超 1 点 -0.5%。
    /// </summary>
    public static double CalculateBreakthroughPenalty(int heartDemon)
    {
        if (heartDemon <= BreakthroughSafeThreshold)
            return 0d;

        return -(heartDemon - BreakthroughSafeThreshold) * 0.005d;
    }

    /// <summary>
    /// 走火入魔概率（闭关时）。
    /// 闭关天数 × 0.1% × (100 - 心性) / 100
    /// </summary>
    public static double CalculateCultivationDeviationChance(int days, int mentalStat)
    {
        return days * 0.001d * (100 - mentalStat) / 100d;
    }

    /// <summary>
    /// 心魔侵袭概率（闭关时，每 tick）。
    /// 心魔值 × 0.5%
    /// </summary>
    public static double CalculateHeartDemonInvasionChance(int heartDemon)
    {
        return heartDemon * 0.005d;
    }

    /// <summary>
    /// 获取入魔等级与战斗修正。
    /// </summary>
    public static DemonizeLevel GetDemonizeLevel(int heartDemon)
    {
        if (heartDemon >= DemonizedThreshold)
            return DemonizeLevel.Complete;

        if (heartDemon > SevereThreshold)
            return DemonizeLevel.Severe;

        if (heartDemon > ModerateThreshold)
            return DemonizeLevel.Moderate;

        if (heartDemon > MildThreshold)
            return DemonizeLevel.Mild;

        return DemonizeLevel.None;
    }

    /// <summary>
    /// 获取入魔状态的攻击加成系数（入魔时才有加成）。
    /// </summary>
    public static double GetDemonizeAttackBonus(int heartDemon) =>
        GetDemonizeLevel(heartDemon) switch
        {
            DemonizeLevel.Mild => MildAttackBonus,
            DemonizeLevel.Moderate => ModerateAttackBonus,
            DemonizeLevel.Severe => SevereAttackBonus,
            DemonizeLevel.Complete => 2.0, // ×3 total
            _ => 0d
        };

    /// <summary>
    /// 获取入魔状态的防御惩罚系数。
    /// </summary>
    public static double GetDemonizeDefensePenalty(int heartDemon) =>
        GetDemonizeLevel(heartDemon) switch
        {
            DemonizeLevel.Mild => MildDefensePenalty,
            DemonizeLevel.Moderate => ModerateDefensePenalty,
            DemonizeLevel.Severe => SevereDefensePenalty,
            DemonizeLevel.Complete => 0.8,
            _ => 0d
        };
}

/// <summary>
/// 入魔等级。
/// </summary>
public enum DemonizeLevel
{
    /// <summary>正常</summary>
    None,
    /// <summary>轻度入魔（+50%攻，-30%防）</summary>
    Mild,
    /// <summary>中度入魔（+100%攻，-50%防）</summary>
    Moderate,
    /// <summary>重度入魔（+200%攻，-70%防）</summary>
    Severe,
    /// <summary>完全入魔（角色失控）</summary>
    Complete,
}
