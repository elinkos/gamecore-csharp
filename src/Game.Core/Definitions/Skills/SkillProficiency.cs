using System.Text.Json.Serialization;

namespace Game.Core.Definitions.Skills;

/// <summary>
/// 技能/功法熟练度阶位。依据仙武世界观·修炼系统详解.md:142 的五阶划分。
/// </summary>
public enum SkillProficiencyStage
{
    /// <summary>入门——初窥门径。</summary>
    [JsonStringEnumMemberName("initiate")]
    Initiate,

    /// <summary>小成——小有所成。</summary>
    [JsonStringEnumMemberName("minor")]
    Minor,

    /// <summary>大成——融会贯通。</summary>
    [JsonStringEnumMemberName("major")]
    Major,

    /// <summary>圆满——炉火纯青。</summary>
    [JsonStringEnumMemberName("complete")]
    Complete,

    /// <summary>登峰造极——出神入化。</summary>
    [JsonStringEnumMemberName("peak")]
    Peak,
}

/// <summary>
/// 技能熟练度阈值与阶位计算。熟练度是技能使用/参悟累积的掌握度，
/// 与技能等级（Level/Exp）正交：等级决定数值上限，熟练度决定掌握阶位。
/// </summary>
public static class SkillProficiency
{
    public const int InitiateThreshold = 0;
    public const int MinorThreshold = 1000;
    public const int MajorThreshold = 5000;
    public const int CompleteThreshold = 20000;
    public const int PeakThreshold = 50000;

    public static SkillProficiencyStage ResolveStage(int proficiency)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(proficiency);

        return proficiency switch
        {
            < MinorThreshold => SkillProficiencyStage.Initiate,
            < MajorThreshold => SkillProficiencyStage.Minor,
            < CompleteThreshold => SkillProficiencyStage.Major,
            < PeakThreshold => SkillProficiencyStage.Complete,
            _ => SkillProficiencyStage.Peak,
        };
    }
}
