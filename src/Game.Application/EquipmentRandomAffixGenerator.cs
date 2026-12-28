using System.Globalization;
using Game.Core;
using Game.Foundation.Abstractions;
using Game.Core.Affix;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Foundation.Engine;

namespace Game.Application;

public static class EquipmentRandomAffixGenerator
{
    private static readonly StatType[] RandomAttributeStats =
    [
        StatType.Quanzhang,
        StatType.Jianfa,
        StatType.Daofa,
        StatType.Qimen,
        StatType.Gengu,
        StatType.Bili,
        StatType.Fuyuan,
        StatType.Shenfa,
        StatType.Dingli,
        StatType.Wuxing,
    ];

    public static IReadOnlyList<GeneratedEquipmentAffixRoll> GenerateRolls(
        EquipmentDefinition equipment,
        IContentRepository contentRepository,
        int round,
        IRandomService? random = null)
    {
        ArgumentNullException.ThrowIfNull(equipment);
        ArgumentNullException.ThrowIfNull(contentRepository);
        ArgumentOutOfRangeException.ThrowIfLessThan(round, 1);

        random ??= SystemRandomService.Instance;
        var options = ResolveOptions(equipment, contentRepository);
        if (options.Length == 0)
        {
            return [];
        }

        var rollCount = RollEquipmentAffixCount(random);
        var rolls = new List<GeneratedEquipmentAffixRoll>(rollCount);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var totalWeight = options.Sum(option => option.Weight);

        for (var index = 0; index < rollCount; index++)
        {
            var roll = GenerateUniqueRoll(
                options,
                totalWeight,
                equipment.Level,
                round,
                contentRepository,
                keys,
                random);
            if (roll is null)
            {
                break;
            }

            rolls.Add(roll);
        }

        return rolls;
    }

    public static GeneratedEquipmentAffixRoll GenerateSingleRoll(
        EquipmentDefinition equipment,
        IContentRepository contentRepository,
        int round,
        IRandomService? random = null)
    {
        ArgumentNullException.ThrowIfNull(equipment);
        ArgumentNullException.ThrowIfNull(contentRepository);
        ArgumentOutOfRangeException.ThrowIfLessThan(round, 1);

        random ??= SystemRandomService.Instance;
        var options = ResolveOptions(equipment, contentRepository);
        if (options.Length == 0)
        {
            throw new InvalidOperationException($"Equipment '{equipment.Id}' has no random affix options.");
        }

        return GenerateRoll(
            SelectOption(options, options.Sum(option => option.Weight), random),
            equipment.Level,
            round,
            contentRepository,
            random);
    }

    private static EquipmentRandomAffixOptionDefinition[] ResolveOptions(
        EquipmentDefinition equipment,
        IContentRepository contentRepository) =>
        contentRepository.GetEquipmentRandomAffixTables()
            .Where(table => equipment.Level >= table.MinItemLevel && equipment.Level <= table.MaxItemLevel)
            .SelectMany(static table => table.Options)
            .ToArray();

    private static GeneratedEquipmentAffixRoll? GenerateUniqueRoll(
        IReadOnlyList<EquipmentRandomAffixOptionDefinition> options,
        int totalWeight,
        int itemLevel,
        int round,
        IContentRepository contentRepository,
        ISet<string> existingKeys,
        IRandomService random)
    {
        for (var attempt = 0; attempt < 1024; attempt++)
        {
            var option = SelectOption(options, totalWeight, random);
            var roll = GenerateRoll(option, itemLevel, round, contentRepository, random);
            if (existingKeys.Add(roll.Key))
            {
                return roll;
            }
        }

        return null;
    }

    private static EquipmentRandomAffixOptionDefinition SelectOption(
        IReadOnlyList<EquipmentRandomAffixOptionDefinition> options,
        int totalWeight,
        IRandomService random)
    {
        while (true)
        {
            foreach (var option in options)
            {
                if (Probability.RollChance(random, option.Weight / (double)totalWeight))
                {
                    return option;
                }
            }
        }
    }

    private static GeneratedEquipmentAffixRoll GenerateRoll(
        EquipmentRandomAffixOptionDefinition option,
        int itemLevel,
        int round,
        IContentRepository contentRepository,
        IRandomService random) =>
        option.Kind switch
        {
            EquipmentRandomAffixKind.AttackCombo => BuildAttackComboRoll(itemLevel, round, random),
            EquipmentRandomAffixKind.DefenceCombo => BuildDefenceComboRoll(option, random),
            EquipmentRandomAffixKind.RandomAttribute => BuildRandomAttributeRoll(itemLevel, round, random),
            EquipmentRandomAffixKind.Talent => BuildTalentRoll(option, contentRepository, random),
            EquipmentRandomAffixKind.Accuracy => BuildStatRangeRoll("accuracy", StatType.Accuracy, option, random),
            EquipmentRandomAffixKind.ExternalSkillBonus => BuildExternalSkillBonusRoll(itemLevel, round, contentRepository, random),
            EquipmentRandomAffixKind.InternalSkillBonus => BuildInternalSkillBonusRoll(itemLevel, round, contentRepository, random),
            EquipmentRandomAffixKind.FormSkillBonus => BuildFormSkillBonusRoll(itemLevel, round, contentRepository, random),
            EquipmentRandomAffixKind.LegendSkillBonus => BuildLegendSkillBonusRoll(itemLevel, round, contentRepository, random),
            EquipmentRandomAffixKind.CritChance => BuildDirectCritChanceRoll(itemLevel, random),
            EquipmentRandomAffixKind.CritMult => BuildStatRangeRoll("crit_mult", StatType.CritMult, option, random),
            EquipmentRandomAffixKind.Lifesteal => BuildStatRangeRoll("lifesteal", StatType.Lifesteal, option, random),
            EquipmentRandomAffixKind.Speed => BuildSpeedRoll(option, random),
            EquipmentRandomAffixKind.AntiDebuff => BuildStatRangeRoll("anti_debuff", StatType.AntiDebuff, option, random),
            EquipmentRandomAffixKind.WeaponBonus => BuildWeaponBonusRoll(option, random),
            _ => throw new InvalidOperationException($"Unsupported equipment random affix kind '{option.Kind}'."),
        };

    private static GeneratedEquipmentAffixRoll BuildAttackComboRoll(int itemLevel, int round, IRandomService random)
    {
        var attackMin = itemLevel * (1 + round * 2);
        var attackMax = itemLevel * 2 * (1 + round * 2);
        var attack = random.Next(attackMin, attackMax + 1);
        var critChance = random.Next(1, itemLevel + 1);

        return new GeneratedEquipmentAffixRoll(
            "attack_combo",
            EquipmentRandomAffixKind.AttackCombo,
            [
                new StatModifierAffix(StatType.Attack, ModifierValue.Add(attack)),
                new StatModifierAffix(StatType.CritChance, ModifierValue.Add(AsRatio(critChance))),
            ]);
    }

    private static GeneratedEquipmentAffixRoll BuildDefenceComboRoll(EquipmentRandomAffixOptionDefinition option, IRandomService random)
    {
        var defence = RollRange(option, 0, random);
        var antiCritChance = RollRange(option, 1, random);

        return new GeneratedEquipmentAffixRoll(
            "defence_combo",
            EquipmentRandomAffixKind.DefenceCombo,
            [
                new StatModifierAffix(StatType.Defence, ModifierValue.Add(defence)),
                new StatModifierAffix(StatType.AntiCritChance, ModifierValue.Add(AsRatio(antiCritChance))),
            ]);
    }

    private static GeneratedEquipmentAffixRoll BuildRandomAttributeRoll(int itemLevel, int round, IRandomService random)
    {
        var stat = PickRandom(RandomAttributeStats, random);
        var min = (int)(itemLevel * ((round + 3) / 4d)) + itemLevel;
        var max = (int)(itemLevel * ((round + 3) / 3d)) + itemLevel * 2;
        var value = random.Next(min, max + 1);
        var key = $"random_attribute:{stat}";

        return new GeneratedEquipmentAffixRoll(
            key,
            EquipmentRandomAffixKind.RandomAttribute,
            [new StatModifierAffix(stat, ModifierValue.Add(value))]);
    }

    private static GeneratedEquipmentAffixRoll BuildTalentRoll(
        EquipmentRandomAffixOptionDefinition option,
        IContentRepository contentRepository,
        IRandomService random)
    {
        if (option.Pool.Count == 0)
        {
            throw new InvalidOperationException("Talent affix option requires a non-empty pool.");
        }

        var talentId = PickRandom(option.Pool, random);
        var affix = new GrantTalentAffix(talentId);
        affix.Resolve(contentRepository);
        return new GeneratedEquipmentAffixRoll(
            $"talent:{talentId}",
            EquipmentRandomAffixKind.Talent,
            [affix]);
    }

    private static GeneratedEquipmentAffixRoll BuildExternalSkillBonusRoll(
        int itemLevel,
        int round,
        IContentRepository contentRepository,
        IRandomService random)
    {
        var candidates = contentRepository.GetExternalSkills()
            .Where(skill => IsHardMatch(skill.Hard, itemLevel))
            .ToArray();
        var skill = PickRandom(candidates, random);
        var value = RollSkillBonusValue(
            skill.Hard,
            round,
            minFactor: 3d,
            maxFactor: 15d,
            easyTierBonusFactor: 15d,
            random);

        return new GeneratedEquipmentAffixRoll(
            $"external_skill_bonus:{skill.Id}",
            EquipmentRandomAffixKind.ExternalSkillBonus,
            [new SkillBonusModifierAffix(skill.Id, ModifierValue.Add(AsRatio(value)))]);
    }

    private static GeneratedEquipmentAffixRoll BuildInternalSkillBonusRoll(
        int itemLevel,
        int round,
        IContentRepository contentRepository,
        IRandomService random)
    {
        var candidates = contentRepository.GetInternalSkills()
            .Where(skill => IsHardMatch(skill.Hard, itemLevel))
            .ToArray();
        var skill = PickRandom(candidates, random);
        var value = RollSkillBonusValue(
            skill.Hard,
            round,
            minFactor: 2d,
            maxFactor: 10d,
            easyTierBonusFactor: 10d,
            random);

        return new GeneratedEquipmentAffixRoll(
            $"internal_skill_bonus:{skill.Id}",
            EquipmentRandomAffixKind.InternalSkillBonus,
            [new SkillBonusModifierAffix(skill.Id, ModifierValue.Add(AsRatio(value)))]);
    }

    private static GeneratedEquipmentAffixRoll BuildFormSkillBonusRoll(
        int itemLevel,
        int round,
        IContentRepository contentRepository,
        IRandomService random)
    {
        var candidates = contentRepository.GetExternalSkills()
            .SelectMany(static skill => skill.FormSkills)
            .Concat(contentRepository.GetInternalSkills().SelectMany(static skill => skill.FormSkills))
            .Where(formSkill => IsHardMatch(formSkill.Hard, itemLevel))
            .ToArray();
        var formSkill = PickRandom(candidates, random);
        var value = RollSkillBonusValue(
            formSkill.Hard,
            round,
            minFactor: 10d,
            maxFactor: 25d,
            easyTierBonusFactor: 15d,
            random);

        return new GeneratedEquipmentAffixRoll(
            $"form_skill_bonus:{formSkill.Id}",
            EquipmentRandomAffixKind.FormSkillBonus,
            [new SkillBonusModifierAffix(formSkill.Id, ModifierValue.Add(AsRatio(value)))]);
    }

    private static GeneratedEquipmentAffixRoll BuildLegendSkillBonusRoll(
        int itemLevel,
        int round,
        IContentRepository contentRepository,
        IRandomService random)
    {
        var candidates = contentRepository.GetLegendSkills()
            .Select(skill => (Skill: skill, Hard: ResolveLegendSkillHard(skill, contentRepository)))
            .Where(entry => entry.Hard is not null && IsHardMatch(entry.Hard.Value, itemLevel))
            .ToArray();
        var candidate = PickRandom(candidates, random);
        var power = RollSkillBonusValue(
            candidate.Hard!.Value,
            round,
            minFactor: 15d,
            maxFactor: 30d,
            easyTierBonusFactor: 15d,
            random);
        var chance = random.Next(0, 11);

        return new GeneratedEquipmentAffixRoll(
            $"legend_skill_bonus:{candidate.Skill.Id}",
            EquipmentRandomAffixKind.LegendSkillBonus,
            [
                new SkillBonusModifierAffix(candidate.Skill.Id, ModifierValue.Add(AsRatio(power))),
                new LegendSkillChanceModifierAffix(candidate.Skill.Id, ModifierValue.Add(AsRatio(chance))),
            ]);
    }

    private static GeneratedEquipmentAffixRoll BuildDirectCritChanceRoll(int itemLevel, IRandomService random)
    {
        var percent = Math.Round(random.NextDouble() * (itemLevel - 0.5d) + 0.5d, 2);
        return new GeneratedEquipmentAffixRoll(
            "crit_chance",
            EquipmentRandomAffixKind.CritChance,
            [new StatModifierAffix(StatType.CritChance, ModifierValue.Add(percent / 100d))]);
    }

    private static GeneratedEquipmentAffixRoll BuildSpeedRoll(
        EquipmentRandomAffixOptionDefinition option,
        IRandomService random)
    {
        if (option.Pool.Count == 0)
        {
            throw new InvalidOperationException("Speed affix option requires a non-empty value pool.");
        }

        var value = double.Parse(PickRandom(option.Pool, random), CultureInfo.InvariantCulture);
        return new GeneratedEquipmentAffixRoll(
            "speed",
            EquipmentRandomAffixKind.Speed,
            [new StatModifierAffix(StatType.Speed, ModifierValue.Add(value))]);
    }

    private static GeneratedEquipmentAffixRoll BuildWeaponBonusRoll(
        EquipmentRandomAffixOptionDefinition option,
        IRandomService random)
    {
        if (option.WeaponType is null)
        {
            throw new InvalidOperationException("Weapon bonus affix option requires weaponType.");
        }

        var value = RollRange(option, 0, random);
        return new GeneratedEquipmentAffixRoll(
            $"weapon_bonus:{option.WeaponType.Value}",
            EquipmentRandomAffixKind.WeaponBonus,
            [new WeaponBonusModifierAffix(option.WeaponType.Value, ModifierValue.Add(AsRatio(value)))]);
    }

    private static GeneratedEquipmentAffixRoll BuildStatRangeRoll(
        string key,
        StatType stat,
        EquipmentRandomAffixOptionDefinition option,
        IRandomService random)
    {
        var value = RollRange(option, 0, random);
        var delta = stat is StatType.Accuracy or StatType.CritMult or StatType.Lifesteal or StatType.AntiDebuff
            ? AsRatio(value)
            : value;

        return new GeneratedEquipmentAffixRoll(
            key,
            option.Kind,
            [new StatModifierAffix(stat, ModifierValue.Add(delta))]);
    }

    private static int RollRange(
        EquipmentRandomAffixOptionDefinition option,
        int index,
        IRandomService random)
    {
        if (option.Ranges.Count <= index)
        {
            throw new InvalidOperationException(
                $"Equipment random affix option '{option.Kind}' is missing range index {index}.");
        }

        var range = option.Ranges[index];
        return random.Next(range.Min, range.Max + 1);
    }

    private static int RollSkillBonusValue(
        double hard,
        int round,
        double minFactor,
        double maxFactor,
        double easyTierBonusFactor,
        IRandomService random)
    {
        var scale = (round + 3d) / (hard / 2d + 1d);
        var min = (int)(minFactor * scale);
        var max = (int)(maxFactor * scale);
        if (hard < 6d)
        {
            max += (int)(round * easyTierBonusFactor);
        }

        return random.Next(min, max + 1);
    }

    private static bool IsHardMatch(double hard, int itemLevel) =>
        itemLevel + 4d >= hard && hard + 1d >= itemLevel;

    private static double? ResolveLegendSkillHard(
        LegendSkillDefinition skill,
        IContentRepository contentRepository)
    {
        if (!contentRepository.TryGetExternalSkill(skill.StartSkill, out var startSkill))
        {
            return null;
        }

        return startSkill.Hard;
    }

    private static int RollEquipmentAffixCount(IRandomService random)
    {
        if (Probability.RollChance(random, 0.1d))
        {
            return 4;
        }

        if (Probability.RollChance(random, 0.2d))
        {
            return 3;
        }

        return Probability.RollChance(random, 0.4d) ? 2 : 1;
    }

    private static T PickRandom<T>(IReadOnlyList<T> values, IRandomService random)
    {
        if (values.Count == 0)
        {
            throw new InvalidOperationException("Random selection candidates cannot be empty.");
        }

        return values[random.Next(0, values.Count)];
    }

    private static double AsRatio(int value) => value / 100d;
}
