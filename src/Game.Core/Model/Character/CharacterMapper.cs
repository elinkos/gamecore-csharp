using Game.Foundation.Abstractions;
using Game.Core.Cultivation;
using Game.Core.Definitions;
using Game.Core.Model.Skills;
using Game.Core.Persistence;

namespace Game.Core.Model.Character;

public static class CharacterMapper
{
    public static CharacterInstance CreateInitial(
        string id,
        CharacterDefinition definition,
        EquipmentInstanceFactory equipmentInstanceFactory,
        GameConfig? config = null)
    {
        ArgumentNullException.ThrowIfNull(equipmentInstanceFactory);
        var externalSkillMaxLevel = config?.MaxExternalSkillLevel ?? SkillInstance.DefaultMaxLevel;
        var internalSkillMaxLevel = config?.MaxInternalSkillLevel ?? SkillInstance.DefaultMaxLevel;
        var character = new CharacterInstance
        {
            Id = id,
            Definition = definition,
            Name = definition.Name,
            Portrait = definition.Portrait,
            Model = definition.Model,
            GrowTemplateId = definition.GrowTemplate
        };
        character.SetLevel(definition.Level);
        EnsureMinimumExperienceForCurrentLevel(character);
        CopyStats(definition.Stats, character.BaseStats);

        EnsureSingleEquippedInternalSkill(definition.InternalSkills.Count(skill => skill.Equipped));
        character.ExternalSkills.AddRange(definition.ExternalSkills.Select(skill =>
            new ExternalSkillInstance(skill.Skill, character, true)
            {
                MaxLevel = externalSkillMaxLevel,
                Level = Math.Min(skill.Level, externalSkillMaxLevel),
                Exp = 0,
            }));
        character.InternalSkills.AddRange(definition.InternalSkills.Select(skill =>
            new InternalSkillInstance(skill.Skill, character)
            {
                MaxLevel = internalSkillMaxLevel,
                Level = Math.Min(skill.Level, internalSkillMaxLevel),
                Exp = 0,
            }));

        var equippedInternalSkill = definition.InternalSkills.FirstOrDefault(skill => skill.Equipped);
        if (equippedInternalSkill is not null)
        {
            character.EquipInternalSkill(equippedInternalSkill.Skill.Id);
        }

        character.UnlockedTalents.AddRange(definition.Talents);
        character.SpecialSkills.AddRange(definition.SpecialSkills.Select(skill => new SpecialSkillInstance(skill, character, true)));
        foreach (var equipmentDefinition in definition.Equipments)
        {
            character.AddEquipmentInstance(equipmentInstanceFactory.Create(equipmentDefinition));
        }

        character.RebuildSnapshot();
        return character;
    }

    public static CharacterInstance FromRecord(
        CharacterRecord record,
        IContentRepository contentRepository,
        GameConfig? config = null)
    {
        var configuredExternalSkillMaxLevel = config?.MaxExternalSkillLevel ?? SkillInstance.DefaultMaxLevel;
        var configuredInternalSkillMaxLevel = config?.MaxInternalSkillLevel ?? SkillInstance.DefaultMaxLevel;
        var character = new CharacterInstance
        {
            Id = record.Id,
            Definition = contentRepository.GetCharacter(record.DefinitionId),
            Name = record.Name,
            Portrait = record.Portrait,
            Model = record.Model,
            GrowTemplateId = record.GrowTemplateId,
        };
        
        character.SetLevel(record.Level);
        character.GrantExperience(record.Experience);
        character.SetUnspentStatPoints(record.UnspentStatPoints);
        CopyStats(record.BaseStats, character.BaseStats);

        EnsureSingleEquippedInternalSkill(record.InternalSkills.Count(skill => skill.Equipped));
        character.UnlockedTalents.AddRange(record.UnlockedTalentIds.Select(contentRepository.GetTalent));
        character.SpecialSkills.AddRange(record.SpecialSkills.Select(skill =>
            new SpecialSkillInstance(
                contentRepository.GetSpecialSkill(skill.SpecialSkillDefinitionId),
                character,
                skill.IsActive)));
        character.ExternalSkills.AddRange(record.ExternalSkills.Select(skill =>
            new ExternalSkillInstance(
                contentRepository.GetExternalSkill(skill.ExternalSkillDefinitionId),
                character,
                skill.IsActive)
            {
                MaxLevel = Math.Max(configuredExternalSkillMaxLevel, skill.Level),
                Level = skill.Level,
                Exp = skill.Exp,
                Proficiency = skill.Proficiency,
            }));
        character.InternalSkills.AddRange(record.InternalSkills.Select(skill =>
            new InternalSkillInstance(
                contentRepository.GetInternalSkill(skill.InternalSkillDefinitionId),
                character)
            {
                MaxLevel = Math.Max(configuredInternalSkillMaxLevel, skill.Level),
                Level = skill.Level,
                Exp = skill.Exp,
                Proficiency = skill.Proficiency,
            }));

        var equippedInternalSkill = record.InternalSkills.FirstOrDefault(skill => skill.Equipped);
        if (equippedInternalSkill is not null)
        {
            character.EquipInternalSkill(equippedInternalSkill.InternalSkillDefinitionId);
        }

        foreach (var equipment in record.EquippedItems)
        {
            character.AddEquipmentInstance(EquipmentMapper.FromRecord(equipment.Value, contentRepository));
        }

        ApplyCultivationStates(character, record.CultivationStates);

        // 加载心魔状态
        if (record.HeartDemonState is not null)
        {
            character.HeartDemonState = record.HeartDemonState;
        }

        // 初始化修炼属性加成缓存（如果有 CultivationRepository）
        if (contentRepository is IHasCultivationRepository hasCultivation && hasCultivation.CultivationRepository is { } cultRepo)
        {
            var total = new Dictionary<StatType, double>();
            foreach (var (pid, state) in character.CultivationStates)
            {
                if (cultRepo.TryGetRealm(state.RealmId, out var realm))
                {
                    var bonuses = CultivationStatModifier.CalculateBonuses(state, realm);
                    foreach (var (stat, value) in bonuses)
                    {
                        total.TryGetValue(stat, out var existing);
                        total[stat] = existing + value;
                    }
                }
            }
            character.CachedCultivationBonuses = total;
            character.CachedPathPassiveAffixes = CultivationPathPassive.GetPassives(
                CultivationBattleHookInjector.GetPrimaryPath(character.CultivationStates, cultRepo));
        }

        character.RebuildSnapshot();
        if (record.CurrentHp is not null || record.CurrentMp is not null)
        {
            character.SetCurrentResources(
                record.CurrentHp ?? character.MaxHp,
                record.CurrentMp ?? character.MaxMp);
        }
        return character;
    }

    private static readonly Dictionary<string, CharacterCultivationState> DefaultCultivationStates =
        new()
        {
            ["tong"] = new CharacterCultivationState("tong", "duanti"),
        };

    public static CharacterRecord ToRecord(CharacterInstance character) =>
        new(
            character.Id,
            character.Definition.Id,
            character.Name,
            character.Portrait,
            character.Model,
            character.GrowTemplateId,
            character.Level,
            character.Experience,
            character.UnspentStatPoints,
            character.CurrentHp,
            character.CurrentMp,
            new Dictionary<StatType, int>(character.BaseStats),
            character.UnlockedTalents.Select(talent => talent.Id).ToList(),
            character.SpecialSkills.Select(skill => new SpecialSkillRecord(skill.Definition.Id, skill.IsActive)).ToList(),
            character.ExternalSkills.Select(skill => new ExternalSkillRecord(skill.Definition.Id, skill.Level, skill.Exp, skill.IsActive, skill.Proficiency)).ToList(),
            character.InternalSkills.Select(skill => new InternalSkillRecord(skill.Definition.Id, skill.Level, skill.Exp, skill.IsEquipped, skill.Proficiency)).ToList(),
            character.EquippedItems.ToDictionary(
                entry => entry.Key,
                entry => EquipmentMapper.ToRecord(entry.Value)),
            character.CultivationStates.Count > 0
                ? new Dictionary<string, CharacterCultivationState>(character.CultivationStates)
                : null,
            HeartDemonState: character.HeartDemonState.Value > 0 || character.HeartDemonState.IsDemonized
                ? character.HeartDemonState
                : null);

    private static void CopyStats(IReadOnlyDictionary<StatType, int> source, Dictionary<StatType, int> target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        foreach (var entry in source)
        {
            if (entry.Value < 0)
            {
                throw new InvalidOperationException($"Character stat '{entry.Key}' has invalid value '{entry.Value}'.");
            }

            if (entry.Value > 0)
            {
                target[entry.Key] = entry.Value;
            }
        }
    }

    private static void EnsureSingleEquippedInternalSkill(int equippedCount)
    {
        if (equippedCount > 1)
        {
            throw new InvalidOperationException("A character can equip only one internal skill.");
        }
    }

    private static void EnsureMinimumExperienceForCurrentLevel(CharacterInstance character)
    {
        var requiredExperience = CharacterLevelProgression.GetTotalExperienceRequiredForLevel(character.Level);
        if (character.Experience < requiredExperience)
        {
            character.GrantExperience(requiredExperience - character.Experience);
        }
    }

    private static void ApplyCultivationStates(
        CharacterInstance character,
        IReadOnlyDictionary<string, CharacterCultivationState>? states)
    {
        if (states is null)
        {
            // 无记录时初始化默认路线（武道·锻体境）
            foreach (var (pathId, state) in DefaultCultivationStates)
            {
                character.CultivationStates[pathId] = state;
            }
            return;
        }

        foreach (var (pathId, state) in states)
        {
            character.CultivationStates[pathId] = state;
        }
    }
}
