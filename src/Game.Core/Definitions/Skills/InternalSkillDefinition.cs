using System.Text.Json.Serialization;
using Game.Foundation.Abstractions;
using Game.Core.Affix;

namespace Game.Core.Definitions.Skills;

public sealed record InternalSkillDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public string Description { get; set; } = "";

    public string Icon { get; set; } = "";

    public int Yin { get; set; }

    public int Yang { get; set; }

    public double AttackScale { get; set; }

    public double CriticalScale { get; set; }

    public double DefenceScale { get; set; }

    public double Hard { get; set; } = 1d;

    public SkillDimension Dimension { get; set; } = SkillDimension.Qi;

    public WeaponCategory WeaponCategory { get; set; } = WeaponCategory.None;

    public DamageType DamageType { get; set; } = DamageType.Slash;

    public DamageCategory? DamageCategory { get; set; }

    public string? PathId { get; set; }

    public IReadOnlyList<FormSkillDefinition> FormSkills { get; set; } = [];

    public IReadOnlyList<SkillAffixDefinition> Affixes { get; set; } = [];

    public void Resolve(IContentRepository contentRepository)
    {
        foreach (var formSkill in FormSkills)
        {
            formSkill.Resolve(contentRepository);
        }
    }
}
