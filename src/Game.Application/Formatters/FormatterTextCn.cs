using System.Globalization;
using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;

namespace Game.Application.Formatters;

internal static class FormatterTextCn
{
    public static string ResolveTalentName(string talentId, IContentRepository contentRepository)
        => contentRepository.TryGetTalent(talentId, out var talent)
            ? talent.Name
            : talentId;

    public static string ResolveExternalSkillName(string skillId, IContentRepository contentRepository)
        => contentRepository.TryGetExternalSkill(skillId, out var skill)
            ? skill.Name
            : skillId;

    public static string ResolveInternalSkillName(string skillId, IContentRepository contentRepository)
        => contentRepository.TryGetInternalSkill(skillId, out var skill)
            ? skill.Name
            : skillId;

    public static string ResolveSpecialSkillName(string skillId, IContentRepository contentRepository)
        => contentRepository.TryGetSpecialSkill(skillId, out var skill)
            ? skill.Name
            : skillId;

    public static string ResolveSkillName(string skillId, IContentRepository contentRepository)
    {
        if (contentRepository.TryGetExternalSkill(skillId, out var externalSkill))
        {
            return externalSkill.Name;
        }

        if (contentRepository.TryGetInternalSkill(skillId, out var internalSkill))
        {
            return internalSkill.Name;
        }

        if (contentRepository.TryGetSpecialSkill(skillId, out var specialSkill))
        {
            return specialSkill.Name;
        }

        var legendSkill = contentRepository.GetLegendSkills()
            .FirstOrDefault(definition =>
                string.Equals(definition.Id, skillId, StringComparison.Ordinal) ||
                string.Equals(definition.Name, skillId, StringComparison.Ordinal));

        return legendSkill?.Name ?? skillId;
    }

    public static string ResolveBuffName(string buffId, IContentRepository contentRepository)
        => contentRepository.TryGetBuff(buffId, out var buff)
            ? buff.Name
            : buffId;

    public static string GetStatNameCn(StatType statType) => StatCatalog.GetDisplayNameCn(statType);

    public static string GetWeaponTypeNameCn(WeaponType weaponType) =>
        weaponType switch
        {
            WeaponType.Quanzhang => "拳掌",
            WeaponType.Jianfa => "剑法",
            WeaponType.Daofa => "刀法",
            WeaponType.Qimen => "奇门",
            WeaponType.InternalSkill => "内功",
            WeaponType.Unknown => "未知",
            _ => throw new ArgumentOutOfRangeException(nameof(weaponType), weaponType, null)
        };

    public static string GetSkillDimensionNameCn(SkillDimension dimension) =>
        dimension switch
        {
            SkillDimension.Body => "体修",
            SkillDimension.Qi => "内蕴",
            SkillDimension.Mind => "心法",
            SkillDimension.Technique => "招式",
            SkillDimension.Ultimate => "绝学",
            SkillDimension.Arcane => "秘术",
            SkillDimension.Movement => "轻功",
            SkillDimension.Craft => "技艺",
            SkillDimension.Weapon => "兵诀",
            _ => throw new ArgumentOutOfRangeException(nameof(dimension), dimension, null)
        };

    public static string GetSkillDeliveryNameCn(SkillDelivery delivery) =>
        delivery switch
        {
            SkillDelivery.Melee => "近战",
            SkillDelivery.Ranged => "远程",
            SkillDelivery.Self => "自身",
            SkillDelivery.Ground => "地面",
            _ => throw new ArgumentOutOfRangeException(nameof(delivery), delivery, null)
        };

    public static string GetWeaponCategoryNameCn(WeaponCategory weaponCategory) =>
        weaponCategory switch
        {
            WeaponCategory.Slash => "斩类",
            WeaponCategory.Bludgeon => "打类",
            WeaponCategory.Pierce => "扎类",
            WeaponCategory.Shoot => "射类",
            WeaponCategory.Siege => "城类",
            WeaponCategory.Firearm => "火类",
            WeaponCategory.Hidden => "暗类",
            WeaponCategory.Armor => "甲类",
            WeaponCategory.None => "无类",
            _ => throw new ArgumentOutOfRangeException(nameof(weaponCategory), weaponCategory, null)
        };

    public static string GetSkillProficiencyStageNameCn(SkillProficiencyStage stage) =>
        stage switch
        {
            SkillProficiencyStage.Initiate => "入门",
            SkillProficiencyStage.Minor => "小成",
            SkillProficiencyStage.Major => "大成",
            SkillProficiencyStage.Complete => "圆满",
            SkillProficiencyStage.Peak => "登峰造极",
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, null)
        };

    public static string FormatNumber(double value) =>
        Math.Round(value, 6, MidpointRounding.AwayFromZero).ToString("0.######", CultureInfo.InvariantCulture);

    public static string FormatPercent(double ratio) => $"{FormatNumber(ratio * 100d)}%";
}
