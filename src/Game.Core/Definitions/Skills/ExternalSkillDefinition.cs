using System.Text.Json.Serialization;
using Game.Foundation.Abstractions;
using Game.Core.Affix;
using Game.Core.Model;

namespace Game.Core.Definitions.Skills;

public sealed record ExternalSkillDefinition
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "";
    public WeaponType Type { get; set; } = WeaponType.Quanzhang;
    public SkillDimension Dimension { get; set; } = SkillDimension.Technique;
    public SkillDelivery Delivery { get; set; } = SkillDelivery.Melee;
    public WeaponCategory WeaponCategory { get; set; } = WeaponCategory.None;
    public DamageType DamageType { get; set; } = DamageType.Slash;
    public DamageCategory? DamageCategory { get; set; }
    public string? PathId { get; set; }
    public bool IsHarmony { get; set; }
    public double Affinity { get; set; }
    public double Hard { get; set; } = 1d;
    public int Cooldown { get; set; }
    public SkillCostDefinition Cost { get; set; } = SkillCostDefinition.None;
    public SkillTargetingDefinition Targeting { get; set; } =  SkillTargetingDefinition.None;
    public double PowerBase { get; set; }
    public double PowerStep { get; set; }
    public string Audio { get; set; } = "";
    public string Animation { get; set; } = "";
    public IReadOnlyList<SkillBuffDefinition> Buffs { get; set; } = [];
    [JsonPropertyName("levelOverrides")]
    public IReadOnlyList<ExternalSkillLevelDefinition> RawLevelOverrides { get; set; } = [];
    public IReadOnlyList<FormSkillDefinition> FormSkills { get; set; } = [];
    public IReadOnlyList<SkillAffixDefinition> Affixes { get; set; } = [];

    [JsonIgnore]
    public IReadOnlyDictionary<int, ExternalSkillLevelDefinition> LevelOverrides { get; private set; } =
        new Dictionary<int, ExternalSkillLevelDefinition>();

    [JsonIgnore]
    private bool IsResolved { get; set; }

    public void Resolve(IContentRepository contentRepository)
    {
        if (IsResolved)
        {
            return;
        }

        foreach (var buff in Buffs)
        {
            buff.Resolve(contentRepository);
        }

        foreach (var formSkill in FormSkills)
        {
            formSkill.Resolve(contentRepository);
        }

        LevelOverrides = RawLevelOverrides.ToDictionary(static definition => definition.Level, static definition => definition);
        IsResolved = true;
    }
}
