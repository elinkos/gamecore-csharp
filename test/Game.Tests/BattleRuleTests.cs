using Game.Foundation.Abstractions;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Model.Skills;

namespace Game.Tests;

public sealed class BattleRuleTests
{
    [Fact]
    public void CastSkill_DoesNotTargetSelf_WhenImpactCoversCaster()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "whirlwind",
            powerBase: 10,
            impactType: SkillImpactType.Plus,
            impactSize: 1,
            castSize: 0);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(1, 1),
            maxHp: 500,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine(new BattleDamageCalculator(new FixedRandomService(0.5d)));
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), hero.Position);

        Assert.True(result.Success);
        Assert.Equal(500, hero.Hp);
        Assert.Empty(result.AffectedUnitIds);
        Assert.Contains(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.SkillCast);
        Assert.DoesNotContain(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == hero.Id);
    }

    [Fact]
    public void CastSkill_AppliesQuarterDamageToFriendlyUnits()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "line_strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var stats = new Dictionary<StatType, int>
        {
            [StatType.Quanzhang] = 100,
            [StatType.Bili] = 120,
        };
        var enemySource = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: stats,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(2, 0), maxHp: 500);
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        enemySource.ActionGauge = 100;

        var enemyState = new BattleState(new BattleGrid(4, 4), [enemySource, enemy]);
        var enemyEngine = new BattleEngine(calculator);
        enemyEngine.BeginAction(enemyState, enemySource.Id);
        enemyEngine.CastSkill(enemyState, enemySource.Id, enemySource.Character.GetExternalSkills().Single(), enemy.Position);
        var enemyDamage = 500 - enemy.Hp;

        var allySource = CreateUnit(
            "source_ally",
            team: 1,
            new GridPosition(0, 0),
            stats: stats,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var ally = CreateUnit("ally", team: 1, new GridPosition(1, 0), maxHp: 500);
        allySource.ActionGauge = 100;
        var allyState = new BattleState(new BattleGrid(4, 4), [allySource, ally]);
        var allyEngine = new BattleEngine(calculator);
        allyEngine.BeginAction(allyState, allySource.Id);
        var result = allyEngine.CastSkill(allyState, allySource.Id, allySource.Character.GetExternalSkills().Single(), ally.Position);
        var allyDamage = 500 - ally.Hp;

        Assert.True(result.Success);
        Assert.Equal((int)Math.Floor(enemyDamage * BattleDamageRules.FriendlyFireDamageMultiplier), allyDamage);
    }

    [Fact]
    public void CalculateSkillDamage_DirectDamage_IgnoresDefence()
    {
        var skill = TestContentFactory.CreateExternalSkill(
            "direct_strike",
            powerBase: 10,
            damageType: DamageType.Direct);
        var attacker = CreateUnit(
            "attacker",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int> { [StatType.Quanzhang] = 100, [StatType.Bili] = 120 },
            externalSkills: [new InitialExternalSkillEntryDefinition(skill, 1)]);
        var lowDefence = CreateUnit("low", team: 2, new GridPosition(1, 0), maxHp: 500);
        var highDefence = CreateUnit(
            "high",
            team: 2,
            new GridPosition(2, 0),
            maxHp: 500,
            stats: new Dictionary<StatType, int> { [StatType.Defence] = 5000 });
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        var skillInstance = attacker.Character.GetExternalSkills().Single();

        var lowResult = calculator.CalculateSkillDamage(new BattleDamageContext(attacker, lowDefence, skillInstance));
        var highResult = calculator.CalculateSkillDamage(new BattleDamageContext(attacker, highDefence, skillInstance));

        Assert.Equal(lowResult.Amount, highResult.Amount);
        Assert.Equal(0d, lowResult.DefenceReduction);
        Assert.Equal(DamageType.Direct, lowResult.DamageType);
    }

    [Fact]
    public void CalculateSkillDamage_Pierce_ReducesDefenceByHalf()
    {
        var pierceSkill = TestContentFactory.CreateExternalSkill(
            "pierce_strike",
            powerBase: 10,
            damageType: DamageType.Pierce);
        var slashSkill = TestContentFactory.CreateExternalSkill(
            "slash_strike",
            powerBase: 10,
            damageType: DamageType.Slash);
        var attacker = CreateUnit(
            "attacker",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int> { [StatType.Quanzhang] = 100, [StatType.Bili] = 120 },
            externalSkills: [new InitialExternalSkillEntryDefinition(pierceSkill, 1), new InitialExternalSkillEntryDefinition(slashSkill, 1)]);
        var target = CreateUnit(
            "target",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            stats: new Dictionary<StatType, int> { [StatType.Defence] = 5000 });
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        var pierceInstance = attacker.Character.GetExternalSkills().First(skill => skill.Id == "pierce_strike");
        var slashInstance = attacker.Character.GetExternalSkills().First(skill => skill.Id == "slash_strike");

        var pierceResult = calculator.CalculateSkillDamage(new BattleDamageContext(attacker, target, pierceInstance));
        var slashResult = calculator.CalculateSkillDamage(new BattleDamageContext(attacker, target, slashInstance));

        Assert.True(pierceResult.Amount > slashResult.Amount);
    }

    [Fact]
    public void CalculateSkillDamage_FiveElementMatch_AddsBonus()
    {
        var fireSkill = TestContentFactory.CreateExternalSkill(
            "fire_strike",
            powerBase: 10,
            damageCategory: DamageCategory.Fire);
        var waterSkill = TestContentFactory.CreateExternalSkill(
            "water_strike",
            powerBase: 10,
            damageCategory: DamageCategory.Water);
        var fireUser = CreateUnit(
            "fire_user",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int> { [StatType.Quanzhang] = 100, [StatType.Bili] = 120 },
            externalSkills: [new InitialExternalSkillEntryDefinition(fireSkill, 1), new InitialExternalSkillEntryDefinition(waterSkill, 1)],
            fiveElement: FiveElement.Fire);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0), maxHp: 500);
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));

        var fireInstance = fireUser.Character.GetExternalSkills().First(skill => skill.Id == "fire_strike");
        var waterInstance = fireUser.Character.GetExternalSkills().First(skill => skill.Id == "water_strike");

        var fireResult = calculator.CalculateSkillDamage(new BattleDamageContext(fireUser, target, fireInstance));
        var waterResult = calculator.CalculateSkillDamage(new BattleDamageContext(fireUser, target, waterInstance));

        Assert.True(fireResult.Amount > waterResult.Amount);
    }

    [Fact]
    public void CalculateSkillDamage_ElementResistance_ReducesDamage()
    {
        var fireSkill = TestContentFactory.CreateExternalSkill(
            "fire_strike",
            powerBase: 10,
            damageCategory: DamageCategory.Fire);
        var attacker = CreateUnit(
            "attacker",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int> { [StatType.Quanzhang] = 100, [StatType.Bili] = 120 },
            externalSkills: [new InitialExternalSkillEntryDefinition(fireSkill, 1)]);
        var noResist = CreateUnit("no_resist", team: 2, new GridPosition(1, 0), maxHp: 500);
        var highResist = CreateUnit(
            "high_resist",
            team: 2,
            new GridPosition(2, 0),
            maxHp: 500,
            stats: new Dictionary<StatType, int> { [StatType.FireResist] = 5000 });
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        var skillInstance = attacker.Character.GetExternalSkills().Single();

        var noResistResult = calculator.CalculateSkillDamage(new BattleDamageContext(attacker, noResist, skillInstance));
        var highResistResult = calculator.CalculateSkillDamage(new BattleDamageContext(attacker, highResist, skillInstance));

        Assert.True(noResistResult.Amount > highResistResult.Amount);
    }

    private static BattleUnit CreateUnit(
        string id,
        int team,
        GridPosition position,
        int maxHp = 100,
        int maxMp = 30,
        IReadOnlyDictionary<StatType, int>? stats = null,
        IReadOnlyList<InitialExternalSkillEntryDefinition>? externalSkills = null,
        FiveElement? fiveElement = null)
    {
        var mergedStats = new Dictionary<StatType, int>
        {
            [StatType.MaxHp] = maxHp,
            [StatType.MaxMp] = maxMp,
        };
        foreach (var (stat, value) in stats ?? new Dictionary<StatType, int>())
        {
            mergedStats[stat] = value;
        }

        var definition = TestContentFactory.CreateCharacterDefinition(id, stats: mergedStats, externalSkills: externalSkills, fiveElement: fiveElement);
        var character = TestContentFactory.CreateCharacterInstance(id, definition);
        return new BattleUnit(id, character, team, position, maxHp: maxHp, maxMp: maxMp);
    }

    private sealed class FixedRandomService : IRandomService
    {
        private readonly double _value;

        public FixedRandomService(double value)
        {
            _value = value;
        }

        public double NextDouble() => _value;

        public int Next(int minInclusive, int maxExclusive) => minInclusive;
    }
}
