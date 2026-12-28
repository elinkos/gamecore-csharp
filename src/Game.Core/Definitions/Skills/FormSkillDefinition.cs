using Game.Foundation.Abstractions;

namespace Game.Core.Definitions.Skills;

public sealed record FormSkillDefinition(
    string Id,
    string Name,
    string Description,
    string? Icon,
    int UnlockLevel,
    int Cooldown,
    SkillCostDefinition Cost,
    SkillTargetingDefinition? Targeting,
    double PowerExtra,
    string Animation,
    string Audio,
    IReadOnlyList<SkillBuffDefinition> Buffs,
    double Hard = 1d,
    SkillDimension Dimension = SkillDimension.Technique,
    WeaponCategory WeaponCategory = WeaponCategory.None,
    DamageType? DamageType = null,
    DamageCategory? DamageCategory = null,
    string? PathId = null)
{
    public void Resolve(IContentRepository contentRepository)
    {
        foreach (var buff in Buffs)
        {
            buff.Resolve(contentRepository);
        }
    }
}
