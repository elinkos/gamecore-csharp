using System.Collections.ObjectModel;
using Game.Core.Definitions;

namespace Game.Core.Affix;

public static class AffixResolver
{
    public static ResolvedAffixSet Resolve(
        IEnumerable<AffixDefinition> activeAffixes,
        IEnumerable<TalentDefinition> learnedTalents)
    {
        ArgumentNullException.ThrowIfNull(activeAffixes);
        ArgumentNullException.ThrowIfNull(learnedTalents);

        return TalentResolver.Resolve(learnedTalents, new ReadOnlyCollection<AffixDefinition>(activeAffixes.ToList()));
    }

    public static IReadOnlyList<AffixDefinition> ResolveProviderAffixes(
        IAffixProvider provider,
        ProviderKind sourceKind)
    {
        ArgumentNullException.ThrowIfNull(provider);

        var affixes = new List<AffixDefinition>();

        foreach (var affix in provider.Affixes)
        {
            ArgumentNullException.ThrowIfNull(affix);

            affixes.Add(affix with
            {
                SourceKind = sourceKind,
            });
        }

        return new ReadOnlyCollection<AffixDefinition>(affixes);
    }

    public static IReadOnlyList<AffixDefinition> ResolveSkillAffixes(
        IEnumerable<SkillAffixDefinition> skillAffixes,
        int skillLevel,
        bool isEquippedInternalSkill,
        ProviderKind sourceKind,
        string owningSkillId)
    {
        ArgumentNullException.ThrowIfNull(skillAffixes);
        ArgumentOutOfRangeException.ThrowIfLessThan(skillLevel, 1);

        var affixes = new List<AffixDefinition>();

        foreach (var affix in skillAffixes)
        {
            ArgumentNullException.ThrowIfNull(affix);
            ArgumentNullException.ThrowIfNull(affix.Effect);

            if (skillLevel < affix.MinimumLevel)
            {
                continue;
            }

            if (affix.RequiresEquippedInternalSkill && !isEquippedInternalSkill)
            {
                continue;
            }

            affixes.Add(ResolveSkillScopedEffect(affix.Effect, owningSkillId) with
            {
                SourceKind = sourceKind,
            });
        }

        return new ReadOnlyCollection<AffixDefinition>(affixes);
    }

    /// <summary>
    /// 技能自带 affix 中 skill-scoped 效果（<see cref="SkillBonusModifierAffix"/> /
    /// <see cref="LegendSkillChanceModifierAffix"/>）的 SkillId 为空表示作用于该技能自身：
    /// shipped 数据既有显式自引用约定（如 internal-skills.json 的 纯阳无极功 → 纯阳无极功），
    /// 也有遗留的空引用条目（如 玄岳心法 minimumLevel 14）。解析期以拥有者技能 id 补全空引用，
    /// 使空键不再进入快照桶（<c>SnapshotBuilder</c> 的桶字典不接受 null 键，原样放行会在
    /// <c>RebuildSnapshot</c> 抛 ArgumentNullException）。
    /// </summary>
    private static AffixDefinition ResolveSkillScopedEffect(AffixDefinition effect, string owningSkillId)
    {
        if (string.IsNullOrWhiteSpace(owningSkillId))
        {
            return effect;
        }

        return effect switch
        {
            SkillBonusModifierAffix { SkillId: null or "" } affix => affix with { SkillId = owningSkillId },
            LegendSkillChanceModifierAffix { SkillId: null or "" } affix => affix with { SkillId = owningSkillId },
            _ => effect,
        };
    }
}
