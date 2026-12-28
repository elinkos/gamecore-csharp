using Game.Foundation.Abstractions;

namespace Game.Core.Definitions.Skills;

/// <summary>
/// 传世技能定义。
/// <para>
/// <paramref name="Priority"/> 决定多个传世技能匹配同一起始技能时的判定顺序：数值越大越先判定；
/// 数值相同保持内容清单中的定义顺序。默认 0 与历史数据兼容。
/// </para>
/// </summary>
public sealed record LegendSkillDefinition(
    string Id,
    string Name,
    string StartSkill,
    double Probability,
    IReadOnlyList<LegendSkillConditionDefinition> Conditions,
    IReadOnlyList<SkillBuffDefinition> Buffs,
    double PowerExtra = 0d,
    int RequiredLevel = 1,
    string? Animation = null,
    int Priority = 0)
{
    public void Resolve(IContentRepository contentRepository)
    {
        foreach (var buff in Buffs)
        {
            buff.Resolve(contentRepository);
        }
    }
}
