using Game.Foundation.Abstractions;
using Game.Core.Affix;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Model.Skills;
using Game.Core;
using Game.Foundation.Engine;

namespace Game.Core.Battle;

public sealed class BattleDamageCalculator
{
    private readonly IRandomService _random;

    public BattleDamageCalculator(IRandomService? random = null)
    {
        _random = random ?? new DeterministicRandomService(0);
    }

    internal IRandomService Random => _random;

    public BattleDamageResult CalculateSkillDamage(BattleDamageContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return CalculateSkillDamage(CreateSkillDamageContext(context));
    }

    public BattleDamageCalculationContext CreateSkillDamageContext(BattleDamageContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var damageContext = new BattleDamageCalculationContext(context.Source, context.Target, context.Skill);
        if (context.Skill.Power <= 0)
        {
            return damageContext;
        }

        var source = context.Source;
        var target = context.Target;
        var sourceCharacter = source.Character;
        var sourceInternalSkill = GetEquippedInternalSkill(sourceCharacter);
        var targetInternalSkill = GetEquippedInternalSkill(target.Character);

        var skillTypeStat = ResolveSkillTypeStat(context.Skill.WeaponType);
        var skillTypeValue = source.GetStat(skillTypeStat);
        var internalAffinity = ResolveInternalAffinity(context.Skill, sourceInternalSkill);
        var attackBase = context.Skill.Power
            * (2d + skillTypeValue / 200d)
            * 2.5d
            * (4d + source.GetStat(StatType.Bili) / 120d)
            * (1d + internalAffinity);

        var weaponBonusMultiplier = 1d + source.GetWeaponBonusValue(context.Skill.WeaponType, 0d);
        var attackLow = attackBase * weaponBonusMultiplier + source.GetStat(StatType.Attack) / 2d;
        var attackHigh = attackBase
            * (1d + (sourceInternalSkill?.AttackRatio ?? 0d))
            * weaponBonusMultiplier
            + source.GetStat(StatType.Attack);
        if (attackHigh < attackLow)
        {
            (attackLow, attackHigh) = (attackHigh, attackLow);
        }

        var criticalChance = source.GetStat(StatType.Fuyuan) / 1000d
            * (1d + (sourceInternalSkill?.CriticalRatio ?? 0d))
            * (1d + internalAffinity)
            + source.GetStat(StatType.CritChance)
            - target.GetStat(StatType.AntiCritChance);
        var defence = 150d
            + (10d + target.GetStat(StatType.Dingli) / 40d + target.GetStat(StatType.Gengu) / 70d)
            * 8d
            * (1d + (targetInternalSkill?.DefenceRatio ?? 0d))
            + target.GetStat(StatType.Defence);

        damageContext.AttackLow = attackLow;
        damageContext.AttackHigh = attackHigh;
        damageContext.CriticalChance = criticalChance;
        damageContext.CriticalMultiplier = 1.5d + source.GetStat(StatType.CritMult);
        damageContext.Defence = defence;
        return damageContext;
    }

    public BattleDamageResult CalculateSkillDamage(BattleDamageCalculationContext context)
        => CalculateSkillDamage(context, _random);

    public BattleDamageResult CalculateSkillDamage(
        BattleDamageCalculationContext context,
        IRandomService random)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(random);

        if (context.Skill.Power <= 0)
        {
            return new BattleDamageResult(0, IsCritical: false, CriticalChance: 0d, DefenceReduction: 0d);
        }

        var attackLow = context.Evaluate(
            BattleDamageContextField.SourceAttackLow,
            context.Evaluate(BattleDamageContextField.SourceAttack, context.AttackLow));
        var attackHigh = context.Evaluate(
            BattleDamageContextField.SourceAttackHigh,
            context.Evaluate(BattleDamageContextField.SourceAttack, context.AttackHigh));
        if (attackHigh < attackLow)
        {
            (attackLow, attackHigh) = (attackHigh, attackLow);
        }

        var criticalChance = Math.Clamp(
            context.Evaluate(BattleDamageContextField.CriticalChance, context.CriticalChance),
            0d,
            1d);
        var criticalMultiplier = Math.Max(
            1d,
            context.Evaluate(BattleDamageContextField.CriticalMultiplier, context.CriticalMultiplier));
        var defence = Math.Max(0d, context.Evaluate(BattleDamageContextField.TargetDefence, context.Defence));
        var effectiveDefence = ApplyDamageType(defence, context.Skill.DamageType);
        var isCritical = Probability.RollChance(random, criticalChance);
        var rolledAttack = Roll(attackLow, attackHigh, random);
        var defenceReduction = Math.Clamp(CalculateDefenceReduction(effectiveDefence), 0d, 0.9d);
        var fiveElementMultiplier = ResolveFiveElementMultiplier(context.Source, context.Skill);
        var resistMultiplier = ResolveElementResistMultiplier(context.Target, context.Skill);
        var baseAmount = rolledAttack * (isCritical ? criticalMultiplier : 1d) * (1d - defenceReduction) * fiveElementMultiplier * resistMultiplier;
        var amount = (int)context.Evaluate(BattleDamageContextField.FinalDamage, baseAmount);

        return new BattleDamageResult(
            Math.Max(0, amount),
            isCritical,
            criticalChance,
            defenceReduction,
            context.Skill.DamageType,
            context.Skill.DamageCategory);
    }

    public BattleDamageResult EstimateSkillDamage(BattleDamageContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return EstimateSkillDamage(CreateSkillDamageContext(context));
    }

    public BattleDamageResult EstimateSkillDamage(BattleDamageCalculationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Skill.Power <= 0)
        {
            return new BattleDamageResult(0, IsCritical: false, CriticalChance: 0d, DefenceReduction: 0d);
        }

        var attackLow = context.Evaluate(
            BattleDamageContextField.SourceAttackLow,
            context.Evaluate(BattleDamageContextField.SourceAttack, context.AttackLow));
        var attackHigh = context.Evaluate(
            BattleDamageContextField.SourceAttackHigh,
            context.Evaluate(BattleDamageContextField.SourceAttack, context.AttackHigh));
        if (attackHigh < attackLow)
        {
            (attackLow, attackHigh) = (attackHigh, attackLow);
        }

        var criticalChance = Math.Clamp(
            context.Evaluate(BattleDamageContextField.CriticalChance, context.CriticalChance),
            0d,
            1d);
        var criticalMultiplier = Math.Max(
            1d,
            context.Evaluate(BattleDamageContextField.CriticalMultiplier, context.CriticalMultiplier));
        var defence = Math.Max(0d, context.Evaluate(BattleDamageContextField.TargetDefence, context.Defence));
        var effectiveDefence = ApplyDamageType(defence, context.Skill.DamageType);
        var averagedAttack = (attackLow + attackHigh) / 2d;
        var defenceReduction = Math.Clamp(CalculateDefenceReduction(effectiveDefence), 0d, 0.9d);
        var fiveElementMultiplier = ResolveFiveElementMultiplier(context.Source, context.Skill);
        var resistMultiplier = ResolveElementResistMultiplier(context.Target, context.Skill);
        var baseAmount = averagedAttack * (1d + criticalChance * (criticalMultiplier - 1d)) * (1d - defenceReduction) * fiveElementMultiplier * resistMultiplier;
        var amount = (int)context.Evaluate(BattleDamageContextField.FinalDamage, baseAmount);

        return new BattleDamageResult(
            Math.Max(0, amount),
            IsCritical: false,
            criticalChance,
            defenceReduction,
            context.Skill.DamageType,
            context.Skill.DamageCategory);
    }

    public static double CalculateDefenceReduction(double defence) =>
        0.9d - Math.Pow(0.9d, 0.02d * (defence + 50d));

    private static double ApplyDamageType(double defence, DamageType damageType) =>
        damageType switch
        {
            DamageType.Direct => 0d,
            DamageType.Pierce => defence * 0.5,
            _ => defence,
        };

    private static double ResolveFiveElementMultiplier(BattleUnit source, SkillInstance skill)
    {
        var element = source.Character.Definition.FiveElement;
        if (element is null)
        {
            return 1d;
        }

        return FiveElementMapper.Matches(element.Value, skill.DamageCategory, skill.DamageType)
            ? 1d + FiveElementMapper.MatchDamageBonus
            : 1d;
    }

    internal static double ResolveElementResistMultiplier(BattleUnit target, DamageCategory category)
    {
        var resist = target.GetStat(DamageCategoryMapper.GetResistStat(category));
        return 1d - Math.Min(0.75, resist / (resist + 500d));
    }

    private static double ResolveElementResistMultiplier(BattleUnit target, SkillInstance skill)
    {
        if (skill.DamageType == DamageType.Direct || skill.DamageCategory is null)
        {
            return 1d;
        }

        return ResolveElementResistMultiplier(target, skill.DamageCategory.Value);
    }

    private static double Roll(double lowInclusive, double highInclusive, IRandomService random)
    {
        if (Math.Abs(highInclusive - lowInclusive) < double.Epsilon)
        {
            return lowInclusive;
        }

        return lowInclusive + (highInclusive - lowInclusive) * random.NextDouble();
    }

    private static InternalSkillInstance? GetEquippedInternalSkill(CharacterInstance character) =>
        character.GetInternalSkills()
            .FirstOrDefault(static skill => skill.IsEquipped);

    private static double ResolveInternalAffinity(SkillInstance skill, InternalSkillInstance? internalSkill)
    {
        if (internalSkill is null)
        {
            return 0d;
        }

        if (skill.IsHarmony)
        {
            return Math.Max(internalSkill.Yin, internalSkill.Yang) / 100d;
        }

        return skill.Affinity switch
        {
            > 0d => skill.Affinity * internalSkill.Yang / 100d,
            < 0d => -skill.Affinity * internalSkill.Yin / 100d,
            _ => 0d,
        };
    }

    private static StatType ResolveSkillTypeStat(WeaponType weaponType) =>
        weaponType switch
        {
            WeaponType.Quanzhang => StatType.Bili,
            WeaponType.Jianfa => StatType.Bili,
            WeaponType.Daofa => StatType.Bili,
            WeaponType.Qimen => StatType.Bili,
            WeaponType.InternalSkill => StatType.Neixi,
            _ => throw new InvalidOperationException($"Unsupported skill weapon type '{weaponType}'."),
        };

}

public sealed record BattleDamageContext(
    BattleUnit Source,
    BattleUnit Target,
    SkillInstance Skill);

public sealed record BattleDamageResult(
    int Amount,
    bool IsCritical,
    double CriticalChance,
    double DefenceReduction,
    DamageType DamageType = DamageType.Slash,
    DamageCategory? DamageCategory = null);
