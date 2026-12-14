using System.Text.Json.Serialization;
using Game.Core.Model;

namespace Game.Core.Definitions;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "category")]
[JsonDerivedType(typeof(NormalItemDefinition), "normal")]
[JsonDerivedType(typeof(EquipmentDefinition), "equipment")]
public abstract record ItemDefinition
{
    public required string Id { get; set; }
    public required string Name  { get; set; }
    public ItemType Type  { get; set; }
    public int Level { get; set; }
    public int Price { get; set; }
    public int Cooldown { get; set; }
    public bool CanDrop { get; set; }
    public string Description { get; set; } = "";
    public string Picture { get; set; } = "";
    public IReadOnlyList<ItemRequirementDefinition> Requirements { get; set; } = [];
    public IReadOnlyList<ItemUseEffectDefinition> UseEffects { get; set; } = [];
}

public sealed record NormalItemDefinition : ItemDefinition;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(StatItemRequirementDefinition), "stat")]
[JsonDerivedType(typeof(TalentItemRequirementDefinition), "talent")]
public abstract record ItemRequirementDefinition;

public sealed record StatItemRequirementDefinition(
    StatType StatId,
    int Value) : ItemRequirementDefinition;

public sealed record TalentItemRequirementDefinition(
    string TalentId) : ItemRequirementDefinition;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(AddBuffItemUseEffectDefinition), "add_buff")]
[JsonDerivedType(typeof(AddRageItemUseEffectDefinition), "add_rage")]
[JsonDerivedType(typeof(DetoxifyItemUseEffectDefinition), "detoxify")]
[JsonDerivedType(typeof(AddMaxHpItemUseEffectDefinition), "add_maxhp")]
[JsonDerivedType(typeof(AddMaxMpItemUseEffectDefinition), "add_maxmp")]
[JsonDerivedType(typeof(AddHpItemUseEffectDefinition), "add_hp")]
[JsonDerivedType(typeof(AddMpItemUseEffectDefinition), "add_mp")]
[JsonDerivedType(typeof(AddHpPercentItemUseEffectDefinition), "add_hp_percent")]
[JsonDerivedType(typeof(AddMpPercentItemUseEffectDefinition), "add_mp_percent")]
[JsonDerivedType(typeof(GrantExternalSkillItemUseEffectDefinition), "external_skill")]
[JsonDerivedType(typeof(GrantInternalSkillItemUseEffectDefinition), "internal_skill")]
[JsonDerivedType(typeof(GrantSpecialSkillItemUseEffectDefinition), "special_skill")]
[JsonDerivedType(typeof(GrantTalentItemUseEffectDefinition), "grant_talent")]
public abstract record ItemUseEffectDefinition;

public sealed record AddBuffItemUseEffectDefinition(
    string BuffId,
    int Level = 1,
    int Duration = 3,
    int? Property = null) : ItemUseEffectDefinition;

public sealed record AddRageItemUseEffectDefinition(
    int Value) : ItemUseEffectDefinition;

public sealed record DetoxifyItemUseEffectDefinition(
    IReadOnlyList<int>? Values = null) : ItemUseEffectDefinition;

public sealed record AddMaxHpItemUseEffectDefinition(
    int Value) : ItemUseEffectDefinition;

public sealed record AddMaxMpItemUseEffectDefinition(
    int Value) : ItemUseEffectDefinition;

public sealed record AddHpItemUseEffectDefinition(
    int Value) : ItemUseEffectDefinition;

public sealed record AddMpItemUseEffectDefinition(
    int Value) : ItemUseEffectDefinition;

public sealed record AddHpPercentItemUseEffectDefinition(
    int Value) : ItemUseEffectDefinition;

public sealed record AddMpPercentItemUseEffectDefinition(
    int Value) : ItemUseEffectDefinition;

public sealed record GrantExternalSkillItemUseEffectDefinition(
    string SkillId,
    int? Level = null) : ItemUseEffectDefinition;

public sealed record GrantInternalSkillItemUseEffectDefinition(
    string SkillId,
    int? Level = null) : ItemUseEffectDefinition;

public sealed record GrantSpecialSkillItemUseEffectDefinition(
    string SkillId) : ItemUseEffectDefinition;

public sealed record GrantTalentItemUseEffectDefinition(
    string TalentId) : ItemUseEffectDefinition;
