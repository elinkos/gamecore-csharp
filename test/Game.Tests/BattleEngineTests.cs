using Game.Foundation.Abstractions;
using Game.Core.Affix;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Items;
using Game.Core.Model;
using Game.Core.Model.Skills;

namespace Game.Tests;

public sealed class BattleEngineTests
{
    [Fact]
    public void GetImpactPositions_ReturnsLegacyFaceSquare()
    {
        var target = new GridPosition(3, 3);

        var positions = BattleEngine.GetImpactPositions(
            new GridPosition(0, 0),
            target,
            SkillImpactType.Square,
            impactSize: 3);

        var expected = new HashSet<GridPosition>
        {
            new(2, 2),
            new(3, 2),
            new(4, 2),
            new(2, 3),
            new(3, 3),
            new(4, 3),
            new(2, 4),
            new(3, 4),
            new(4, 4),
        };

        Assert.Equal(expected.Count, positions.Count);
        foreach (var position in expected)
        {
            Assert.Contains(position, positions);
        }

        Assert.DoesNotContain(new GridPosition(1, 3), positions);
        Assert.DoesNotContain(new GridPosition(5, 3), positions);
    }

    [Fact]
    public void GetImpactPositions_ReturnsEightDirectionStar()
    {
        var target = new GridPosition(3, 3);

        var positions = BattleEngine.GetImpactPositions(
            new GridPosition(0, 0),
            target,
            SkillImpactType.Star,
            impactSize: 2);

        var expected = new HashSet<GridPosition>
        {
            new(3, 3),
            new(3, 1),
            new(3, 2),
            new(3, 4),
            new(3, 5),
            new(1, 3),
            new(2, 3),
            new(4, 3),
            new(5, 3),
            new(1, 1),
            new(2, 2),
            new(4, 4),
            new(5, 5),
            new(1, 5),
            new(2, 4),
            new(4, 2),
            new(5, 1),
        };

        Assert.Equal(expected.Count, positions.Count);
        foreach (var position in expected)
        {
            Assert.Contains(position, positions);
        }

        Assert.DoesNotContain(new GridPosition(2, 1), positions);
        Assert.DoesNotContain(new GridPosition(4, 5), positions);
    }

    [Fact]
    public void GetImpactPositions_WithHexTopology_ReturnsHexRadiusForStar()
    {
        var topology = HexPointyBattleGridTopology.Instance;
        var target = new GridPosition(3, 3);

        var positions = BattleEngine.GetImpactPositions(
            topology,
            new GridPosition(0, 0),
            target,
            SkillImpactType.Star,
            impactSize: 1);

        var expected = topology.GetNeighbors(target)
            .Append(target)
            .ToHashSet();

        Assert.Equal(expected.Count, positions.Count);
        foreach (var position in expected)
        {
            Assert.Contains(position, positions);
        }
    }

    [Fact]
    public void GetImpactPositions_WithHexTopology_ReturnsHexRing()
    {
        var topology = HexPointyBattleGridTopology.Instance;
        var target = new GridPosition(3, 3);

        var positions = BattleEngine.GetImpactPositions(
            topology,
            new GridPosition(0, 0),
            target,
            SkillImpactType.Ring,
            impactSize: 2);

        Assert.Equal(12, positions.Count);
        Assert.All(positions, position => Assert.Equal(2, topology.GetDistance(target, position)));
        Assert.DoesNotContain(target, positions);
    }

    [Fact]
    public void GetImpactPositions_WithHexTopology_ReturnsDirectionalLine()
    {
        var positions = BattleEngine.GetImpactPositions(
            HexPointyBattleGridTopology.Instance,
            new GridPosition(2, 2),
            new GridPosition(3, 2),
            SkillImpactType.Line,
            impactSize: 3);

        var expected = new HashSet<GridPosition>
        {
            new(3, 2),
            new(4, 2),
            new(5, 2),
        };

        Assert.Equal(expected.Count, positions.Count);
        foreach (var position in expected)
        {
            Assert.Contains(position, positions);
        }
    }

    [Fact]
    public void GetImpactPositions_WithHexTopology_ReturnsCleaveAroundTarget()
    {
        var positions = BattleEngine.GetImpactPositions(
            HexPointyBattleGridTopology.Instance,
            new GridPosition(2, 2),
            new GridPosition(3, 2),
            SkillImpactType.Cleave,
            impactSize: 0);

        var expected = new HashSet<GridPosition>
        {
            new(3, 2),
            new(2, 1),
            new(2, 3),
        };

        Assert.Equal(expected.Count, positions.Count);
        foreach (var position in expected)
        {
            Assert.Contains(position, positions);
        }
    }

    [Fact]
    public void AdvanceUntilNextAction_SelectsHighestReadyGauge()
    {
        var slow = CreateUnit("slow", team: 1, new GridPosition(0, 0), actionSpeed: 10);
        var fast = CreateUnit("fast", team: 1, new GridPosition(1, 0), actionSpeed: 30);
        var state = new BattleState(new BattleGrid(4, 4), [slow, fast]);
        var engine = new BattleEngine();

        var acting = engine.AdvanceUntilNextAction(state);

        Assert.Equal("fast", acting.Id);
        Assert.NotNull(state.CurrentAction);
        Assert.Equal("fast", state.CurrentAction.ActingUnitId);
    }

    [Fact]
    public void Rest_UsesLegacyBaseFormula()
    {
        var internalSkill = TestContentFactory.CreateInternalSkill("inner", yin: 150);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 1000,
            maxMp: 500,
            hp: 400,
            mp: 100,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Gengu] = 100,
            },
            internalSkills: [new InitialInternalSkillEntryDefinition(internalSkill, Level: 10, Equipped: true)]);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine(random: new FixedRandomService(0.5d));
        engine.BeginAction(state, hero.Id);

        var result = engine.Rest(state, hero.Id);

        Assert.True(result.Success);
        Assert.Equal(575, hero.Hp);
        Assert.Equal(430, hero.Mp);
        Assert.Equal(string.Empty, result.Message);
        var restEvent = Assert.Single(result.Events.Where(static battleEvent => battleEvent.Kind == BattleEventKind.Rested));
        Assert.Equal(new BattleRestRecovery(175, 330), restEvent.Rest);
        Assert.Null(state.CurrentAction);
    }

    [Fact]
    public void BattleStateRandom_WithSameSeed_ProducesIdenticalCombatEvents()
    {
        var first = ExecuteSeededStrike(31721);
        var second = ExecuteSeededStrike(31721);

        Assert.Equal(first.TargetHp, second.TargetHp);
        Assert.Equal(first.Events, second.Events);
        Assert.Equal(first.Commands, second.Commands);
    }

    [Fact]
    public void BattleStateRandom_WithDifferentSeeds_CanProduceDifferentCombatResults()
    {
        var results = Enumerable.Range(1, 32)
            .Select(ExecuteSeededStrike)
            .Select(static result => result.TargetHp)
            .Distinct()
            .ToArray();

        Assert.True(results.Length > 1);
    }

    [Fact]
    public void Wait_RecordsTraceAndReplays()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.Wait(state, hero.Id);

        Assert.True(result.Success);
        Assert.Null(state.CurrentAction);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(BattleCommandKinds.Wait, command.Kind);
        Assert.Equal(hero.Id, command.UnitId);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Waited &&
            battleEvent.UnitId == hero.Id);

        var replayHero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        replayHero.ActionGauge = 100;
        var replay = new BattleState(new BattleGrid(4, 4), [replayHero]);
        var replayResult = new BattleCommandReplayRunner(new BattleEngine())
            .Replay(replay, state.CommandTrace.ToArray());

        Assert.True(replayResult.Success, replayResult.Error);
        Assert.Null(replay.CurrentAction);
        AssertCommandTraceEqual(command, Assert.Single(replay.CommandTrace));
    }

    [Fact]
    public void Guard_ReducesIncomingSkillDamageAndClearsOnNextAction()
    {
        var guard = CreateUnit("guard", team: 1, new GridPosition(0, 0), maxHp: 500);
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var attacker = CreateUnit(
            "attacker",
            team: 2,
            new GridPosition(1, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        guard.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [guard, attacker]);
        var engine = new BattleEngine(new BattleDamageCalculator(new FixedRandomService(0.5d)));
        engine.BeginAction(state, guard.Id);

        var guardResult = engine.Guard(state, guard.Id);

        Assert.True(guardResult.Success);
        Assert.True(guard.IsGuarding);
        var expectedBaseDamage = new BattleDamageCalculator(new FixedRandomService(0.5d))
            .CalculateSkillDamage(new BattleDamageContext(attacker, guard, attacker.Character.GetExternalSkills().Single()))
            .Amount;

        attacker.ActionGauge = 100;
        engine.BeginAction(state, attacker.Id);
        var castResult = engine.CastSkill(state, attacker.Id, attacker.Character.GetExternalSkills().Single(), guard.Position);

        Assert.True(castResult.Success);
        var damageEvent = Assert.Single(state.Events.Where(battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == guard.Id &&
            battleEvent.Damage?.SourceUnitId == attacker.Id));
        Assert.Equal((int)Math.Floor(expectedBaseDamage * BattleDamageRules.GuardDamageMultiplier), damageEvent.Damage!.Amount);

        guard.ActionGauge = 100;
        engine.BeginAction(state, guard.Id);

        Assert.False(guard.IsGuarding);
    }

    [Fact]
    public void SelectReaction_RecordsReactionIdAndReplays()
    {
        var reactions = CreateCounterReactionDefinitions();
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine(reactions: reactions);
        engine.BeginAction(state, hero.Id);

        var result = engine.SelectReaction(state, hero.Id, "counter");

        Assert.True(result.Success);
        Assert.Equal("counter", hero.SelectedReactionId);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(BattleCommandKinds.SelectReaction, command.Kind);
        Assert.Equal("counter", command.ReactionId);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ReactionSelected &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "counter");

        var replayHero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        replayHero.ActionGauge = 100;
        var replay = new BattleState(new BattleGrid(4, 4), [replayHero]);
        var replayResult = new BattleCommandReplayRunner(new BattleEngine(reactions: reactions))
            .Replay(replay, state.CommandTrace.ToArray());

        Assert.True(replayResult.Success, replayResult.Error);
        Assert.Equal("counter", replayHero.SelectedReactionId);
        AssertCommandTraceEqual(command, Assert.Single(replay.CommandTrace));
    }

    [Fact]
    public void Reaction_TriggersAfterDamageTakenAndReplays()
    {
        var reactions = CreateCounterReactionDefinitions();
        var defender = CreateUnit("defender", team: 1, new GridPosition(0, 0), maxHp: 500);
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var attacker = CreateUnit(
            "attacker",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        defender.ActionGauge = 110;
        attacker.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [defender, attacker]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.5d),
            reactions: reactions);
        Assert.Equal(defender.Id, engine.AdvanceUntilNextAction(state).Id);
        var selectResult = engine.SelectReaction(state, defender.Id, "counter");
        Assert.True(selectResult.Success);

        Assert.Equal(attacker.Id, engine.AdvanceUntilNextAction(state).Id);
        var castResult = engine.CastSkill(state, attacker.Id, attacker.Character.GetExternalSkills().Single(), defender.Position);

        Assert.True(castResult.Success);
        Assert.Null(defender.SelectedReactionId);
        Assert.Equal(1, defender.GetReactionTriggerCount("counter"));
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ReactionTriggered &&
            battleEvent.UnitId == defender.Id &&
            battleEvent.Detail == "counter");
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == attacker.Id &&
            battleEvent.Detail == "reaction:counter" &&
            battleEvent.Damage?.SourceUnitId == defender.Id &&
            battleEvent.Damage.Amount == 40);

        var replayDefender = CreateUnit("defender", team: 1, new GridPosition(0, 0), maxHp: 500);
        var replayAttacker = CreateUnit(
            "attacker",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        replayDefender.ActionGauge = 110;
        replayAttacker.ActionGauge = 100;
        var replay = new BattleState(new BattleGrid(4, 4), [replayDefender, replayAttacker]);
        var replayResult = new BattleCommandReplayRunner(new BattleEngine(
                new BattleDamageCalculator(new FixedRandomService(0.5d)),
                random: new FixedRandomService(0.5d),
                reactions: reactions))
            .Replay(replay, state.CommandTrace.ToArray());

        Assert.True(replayResult.Success, replayResult.Error);
        Assert.Equal(state.CommandTrace.Count, replay.CommandTrace.Count);
        Assert.Contains(replay.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ReactionTriggered &&
            battleEvent.UnitId == replayDefender.Id &&
            battleEvent.Detail == "counter");
        Assert.Contains(replay.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == replayAttacker.Id &&
            battleEvent.Detail == "reaction:counter" &&
            battleEvent.Damage?.SourceUnitId == replayDefender.Id &&
            battleEvent.Damage.Amount == 40);
    }

    [Fact]
    public void Chain_TriggersAfterSkillHitAndReplays()
    {
        var chains = CreateComboChainDefinitions();
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 30,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 1000);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.5d),
            chains: chains);
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        Assert.Equal(1, hero.GetChainTriggerCount("double_strike"));
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ChainTriggered &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "combo:double_strike");
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == enemy.Id &&
            battleEvent.Detail == "chain:double_strike" &&
            battleEvent.Damage?.SourceUnitId == hero.Id &&
            battleEvent.Damage.Amount > 0);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(BattleCommandKinds.CastSkill, command.Kind);
        Assert.True(command.EventCount >= 4);

        var replayHero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var replayEnemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 1000);
        replayHero.ActionGauge = 100;
        var replay = new BattleState(new BattleGrid(4, 4), [replayHero, replayEnemy]);
        var replayResult = new BattleCommandReplayRunner(new BattleEngine(
                new BattleDamageCalculator(new FixedRandomService(0.5d)),
                random: new FixedRandomService(0.5d),
                chains: chains))
            .Replay(replay, state.CommandTrace.ToArray());

        Assert.True(replayResult.Success, replayResult.Error);
        AssertCommandTraceEqual(command, Assert.Single(replay.CommandTrace));
        Assert.Contains(replay.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ChainTriggered &&
            battleEvent.UnitId == replayHero.Id &&
            battleEvent.Detail == "combo:double_strike");
        Assert.Contains(replay.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == replayEnemy.Id &&
            battleEvent.Detail == "chain:double_strike" &&
            battleEvent.Damage?.SourceUnitId == replayHero.Id);
    }

    [Fact]
    public void Chain_CanUseNearbyAllyAsCoAttackActor()
    {
        var chains = CreateCoAttackChainDefinitions();
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 30,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var allySkillDefinition = TestContentFactory.CreateExternalSkill(
            "ally_strike",
            powerBase: 40,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var ally = CreateUnit(
            "ally",
            team: 1,
            new GridPosition(0, 1),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(allySkillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 1000);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, ally, enemy]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.5d),
            chains: chains);
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        Assert.Equal(0, hero.GetChainTriggerCount("nearby_co_attack"));
        Assert.Equal(1, ally.GetChainTriggerCount("nearby_co_attack"));
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ChainTriggered &&
            battleEvent.UnitId == ally.Id &&
            battleEvent.Detail == "co_attack:nearby_co_attack");
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == enemy.Id &&
            battleEvent.Detail == "chain:nearby_co_attack" &&
            battleEvent.Damage?.SourceUnitId == ally.Id &&
            battleEvent.Damage.Amount > 0);
    }

    [Fact]
    public void ChainSkillHit_CanConsumeActorResourcesAndApplyCooldown()
    {
        var chains = CreateResourceConsumingCoAttackChainDefinitions();
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 30,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var allySkillDefinition = TestContentFactory.CreateExternalSkill(
            "ally_strike",
            mpCost: 4,
            rageCost: 1,
            cooldown: 2,
            powerBase: 40,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var ally = CreateUnit(
            "ally",
            team: 1,
            new GridPosition(0, 1),
            maxMp: 20,
            mp: 10,
            rage: 3,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(allySkillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 1000);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, ally, enemy]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.5d),
            chains: chains);
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        Assert.Equal(6, ally.Mp);
        Assert.Equal(2, ally.Rage);
        Assert.Equal(2, ally.Character.GetExternalSkills().Single().CurrentCooldown);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ChainTriggered &&
            battleEvent.UnitId == ally.Id &&
            battleEvent.Detail == "co_attack:resource_co_attack");
    }

    [Fact]
    public void Retreat_RecordsTraceAndCompletionEvaluatorReturnsRetreat()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.Retreat(state, hero.Id);
        var completion = BattleCompletionEvaluator.Evaluate(new BattleCompletionDefinition(), state, playerTeam: 1);

        Assert.True(result.Success);
        Assert.True(hero.HasRetreated);
        Assert.True(completion.IsCompleted);
        Assert.Equal(BattleResultProjectionOutcomes.Retreat, completion.Outcome);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(BattleCommandKinds.Retreat, command.Kind);

        var replayHero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        var replayEnemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        replayHero.ActionGauge = 100;
        var replay = new BattleState(new BattleGrid(4, 4), [replayHero, replayEnemy]);
        var replayResult = new BattleCommandReplayRunner(new BattleEngine())
            .Replay(replay, state.CommandTrace.ToArray());

        Assert.True(replayResult.Success, replayResult.Error);
        Assert.True(replayHero.HasRetreated);
        AssertCommandTraceEqual(command, Assert.Single(replay.CommandTrace));
    }

    [Fact]
    public void EndAction_WhenCompletionIsMet_EndsBattleAndRejectsFurtherCommands()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ActionGauge = 100;
        enemy.TakeDamage(enemy.Hp);
        var state = new BattleState(
            new BattleGrid(4, 4),
            [hero, enemy],
            completion: new BattleCompletionDefinition
            {
                WinConditions =
                [
                    new BattleCompletionConditionDefinition
                    {
                        Kind = BattleCompletionConditionKinds.AllEnemiesDefeated,
                    },
                ],
            },
            playerTeam: 1);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.Wait(state, hero.Id);

        Assert.True(result.Success);
        Assert.True(state.IsEnded);
        Assert.Equal(BattlePhase.Ended, state.Phase);
        Assert.Equal(BattleResultProjectionOutcomes.Win, state.Outcome);
        Assert.Single(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.BattleEnded);
        var commandCount = state.CommandTrace.Count;
        var eventCount = state.Events.Count;

        var rejected = engine.Wait(state, hero.Id);

        Assert.False(rejected.Success);
        Assert.Equal(commandCount, state.CommandTrace.Count);
        Assert.Equal(eventCount, state.Events.Count);
        Assert.Throws<InvalidOperationException>(() => engine.AdvanceUntilNextAction(state));
    }

    [Fact]
    public void Surrender_EndsBattleExactlyOnce()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();

        var first = engine.Surrender(state, "player");
        var second = engine.Surrender(state, "player");

        Assert.True(first.Success);
        Assert.False(second.Success);
        Assert.True(state.IsEnded);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, state.Outcome);
        Assert.Single(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.BattleEnded);
        Assert.Single(state.CommandTrace);
    }

    [Fact]
    public void MoveTo_ChargesExtraCost_WhenEnteringEnemyZone()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 1), movePower: 3);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(2, 1));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.MoveTo(state, hero.Id, new GridPosition(1, 1));

        Assert.True(result.Success);
        Assert.Equal(new GridPosition(1, 1), hero.Position);
        Assert.Equal(1, state.CurrentAction!.RemainingMovePower);
    }

    [Fact]
    public void MoveTo_UnreachableDestination_DoesNotTriggerHooksOrRecordStateChanges()
    {
        var beforeMoveTalent = new TalentDefinition
        {
            Id = "before_move",
            Name = "before_move",
            Affixes = [new HookAffix { Timing = HookTiming.BeforeMove }],
        };
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            movePower: 1,
            talents: [beforeMoveTalent]);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);
        var eventCount = state.Events.Count;

        var result = engine.MoveTo(state, hero.Id, new GridPosition(3, 3));

        Assert.False(result.Success);
        Assert.Equal(new GridPosition(0, 0), hero.Position);
        Assert.Equal(BattlePhase.Movement, state.Phase);
        Assert.Equal(eventCount, state.Events.Count);
        Assert.Empty(state.CommandTrace);
    }

    [Fact]
    public void MoveTo_UsesGridCellMoveCost()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        hero.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(
                4,
                4,
                cellRules:
                [
                    new BattleGridCellRule(new GridPosition(1, 0), moveCost: 2),
                ]),
            [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.MoveTo(state, hero.Id, new GridPosition(1, 0));

        Assert.True(result.Success);
        Assert.Equal(new GridPosition(1, 0), hero.Position);
        Assert.Equal(1, state.CurrentAction!.RemainingMovePower);
    }

    [Fact]
    public void GetReachableMovementOptions_ReturnsCostAndPathForUiPreview()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        hero.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(
                4,
                4,
                cellRules:
                [
                    new BattleGridCellRule(new GridPosition(1, 0), moveCost: 2),
                ]),
            [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var options = engine.GetReachableMovementOptions(state, hero.Id);

        var option = options[new GridPosition(1, 0)];
        Assert.Equal(new GridPosition(1, 0), option.Destination);
        Assert.Equal(2, option.Cost);
        Assert.Equal([new GridPosition(1, 0)], option.Path);
        Assert.Contains(new GridPosition(0, 1), options.Keys);
    }

    [Fact]
    public void GetReachableMovementOptions_UsesStableBestPath_WhenCostsTie()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 1), movePower: 4);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(5, 5, topology: Square4BattleGridTopology.Instance), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var options = engine.GetReachableMovementOptions(state, hero.Id);

        var option = options[new GridPosition(2, 0)];
        Assert.Equal(3, option.Cost);
        Assert.Equal(
            [
                new GridPosition(0, 0),
                new GridPosition(1, 0),
                new GridPosition(2, 0),
            ],
            option.Path);
    }

    [Fact]
    public void MoveTo_UsesConfiguredZoneOfControlCost()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 1), movePower: 4);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(2, 1));
        hero.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(
                5,
                5,
                movementRule: new BattleGridMovementRule(
                    DefaultMoveCost: 1,
                    EnemyZoneOfControlExtraCost: 2)),
            [hero, enemy]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.MoveTo(state, hero.Id, new GridPosition(1, 1));

        Assert.True(result.Success);
        Assert.Equal(new GridPosition(1, 1), hero.Position);
        Assert.Equal(1, state.CurrentAction!.RemainingMovePower);
    }

    [Fact]
    public void MoveTo_CannotEnterBlockingBattleObjectCell()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        hero.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(4, 4),
            [hero],
            [new BattleObject("chest", "Chest", new GridPosition(1, 0), blocksMovement: true)]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.MoveTo(state, hero.Id, new GridPosition(1, 0));

        Assert.False(result.Success);
        Assert.Equal(new GridPosition(0, 0), hero.Position);
    }

    [Fact]
    public void InteractBattleObject_RecordsTraceConsumesObjectAndReplays()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        hero.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(4, 4),
            [hero],
            [
                new BattleObject(
                    "chest",
                    "Chest",
                    new GridPosition(1, 0),
                    blocksMovement: true,
                    interactable: true),
            ]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.InteractBattleObject(state, hero.Id, "chest");

        Assert.True(result.Success);
        Assert.Null(state.CurrentAction);
        Assert.True(state.GetObject("chest").IsConsumed);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(BattleCommandKinds.InteractBattleObject, command.Kind);
        Assert.Equal("chest", command.BattleObjectId);
        Assert.Equal(new GridPosition(1, 0), command.TargetPosition);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BattleObjectInteracted &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "chest");

        var replayHero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        replayHero.ActionGauge = 100;
        var replay = new BattleState(
            new BattleGrid(4, 4),
            [replayHero],
            [
                new BattleObject(
                    "chest",
                    "Chest",
                    new GridPosition(1, 0),
                    blocksMovement: true,
                    interactable: true),
            ]);
        var replayResult = new BattleCommandReplayRunner(new BattleEngine())
            .Replay(replay, state.CommandTrace.ToArray());

        Assert.True(replayResult.Success, replayResult.Error);
        Assert.True(replay.GetObject("chest").IsConsumed);
        AssertCommandTraceEqual(command, Assert.Single(replay.CommandTrace));
    }

    [Fact]
    public void InteractBattleObject_AppliesConfiguredEffects()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxHp: 100, hp: 40, rage: 0);
        hero.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(4, 4),
            [hero],
            [
                new BattleObject(
                    "spring",
                    "Spring",
                    new GridPosition(1, 0),
                    blocksMovement: false,
                    interactable: true,
                    effects:
                    [
                        new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 30),
                        new AddRageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 2),
                    ]),
            ]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.InteractBattleObject(state, hero.Id, "spring");

        Assert.True(result.Success);
        Assert.Equal(70, hero.Hp);
        Assert.Equal(2, hero.Rage);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Healed &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "battle_object:spring:30");
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.RageChanged &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "battle_object:spring:2");
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BattleObjectInteracted &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "spring");
    }

    [Fact]
    public void MoveTo_AppliesOnEnterBattleFieldTriggersAndReplays()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxHp: 100, hp: 40, rage: 0, movePower: 3);
        hero.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(4, 4),
            [hero],
            triggers:
            [
                new BattleFieldTrigger(
                    "spring",
                    "Spring",
                    BattleFieldTriggerTimings.OnEnter,
                    new GridPosition(1, 0),
                    effects:
                    [
                        new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 20),
                        new AddRageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 1),
                    ]),
            ]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.MoveTo(state, hero.Id, new GridPosition(1, 0));

        Assert.True(result.Success);
        Assert.Equal(60, hero.Hp);
        Assert.Equal(1, hero.Rage);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Healed &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "battle_trigger:spring:20");
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.RageChanged &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "battle_trigger:spring:1");
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BattleFieldTriggered &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "spring");

        var command = Assert.Single(state.CommandTrace);
        var replayHero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxHp: 100, hp: 40, rage: 0, movePower: 3);
        replayHero.ActionGauge = 100;
        var replay = new BattleState(
            new BattleGrid(4, 4),
            [replayHero],
            triggers:
            [
                new BattleFieldTrigger(
                    "spring",
                    "Spring",
                    BattleFieldTriggerTimings.OnEnter,
                    new GridPosition(1, 0),
                    effects:
                    [
                        new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 20),
                        new AddRageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 1),
                    ]),
            ]);
        var replayResult = new BattleCommandReplayRunner(new BattleEngine())
            .Replay(replay, state.CommandTrace.ToArray());

        Assert.True(replayResult.Success, replayResult.Error);
        Assert.Equal(60, replayHero.Hp);
        Assert.Equal(1, replayHero.Rage);
        AssertCommandTraceEqual(command, Assert.Single(replay.CommandTrace));
    }

    [Fact]
    public void Wait_AppliesActionEndBattleFieldTrigger()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), rage: 0);
        hero.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(4, 4),
            [hero],
            triggers:
            [
                new BattleFieldTrigger(
                    "focus",
                    "Focus",
                    BattleFieldTriggerTimings.ActionEnd,
                    new GridPosition(0, 0),
                    effects:
                    [
                        new AddRageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 2),
                    ]),
            ]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.Wait(state, hero.Id);

        Assert.True(result.Success);
        Assert.Equal(2, hero.Rage);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BattleFieldTriggered &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "focus");
    }

    [Fact]
    public void MoveTo_RecordsDurableCommandTrace()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.MoveTo(state, hero.Id, new GridPosition(2, 0));

        Assert.True(result.Success);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(1, command.Index);
        Assert.Equal(0, command.Tick);
        Assert.Equal(1, command.ActionSerial);
        Assert.Equal(BattleCommandKinds.Move, command.Kind);
        Assert.Equal(hero.Id, command.UnitId);
        Assert.Equal(new GridPosition(0, 0), command.SourcePosition);
        Assert.Equal(new GridPosition(2, 0), command.TargetPosition);
        Assert.Null(command.TargetUnitId);
        Assert.Null(command.SkillId);
        Assert.Null(command.ResolvedSkillId);
        Assert.Null(command.ItemId);
        Assert.Equal([new GridPosition(1, 0), new GridPosition(2, 0)], command.Path);
        Assert.Equal(1, command.EventStartIndex);
        Assert.Equal(state.Events.Count - command.EventStartIndex, command.EventCount);
        Assert.True(command.EventCount > 0);
    }

    [Fact]
    public void BattleCommandReplayRunner_ReplaysMoveCommandTrace()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        hero.ActionGauge = 100;
        var original = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(original, hero.Id);
        engine.MoveTo(original, hero.Id, new GridPosition(2, 0));
        var commandTrace = original.CommandTrace.ToArray();

        var replayHero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        replayHero.ActionGauge = 100;
        var replay = new BattleState(new BattleGrid(4, 4), [replayHero]);
        var replayRunner = new BattleCommandReplayRunner(new BattleEngine());

        var result = replayRunner.Replay(replay, commandTrace);

        Assert.True(result.Success, result.Error);
        Assert.Equal(1, result.ExecutedCommandCount);
        Assert.Equal(new GridPosition(2, 0), replayHero.Position);
        var expected = Assert.Single(commandTrace);
        var generated = Assert.Single(replay.CommandTrace);
        Assert.Equal(expected.Index, generated.Index);
        Assert.Equal(expected.Tick, generated.Tick);
        Assert.Equal(expected.ActionSerial, generated.ActionSerial);
        Assert.Equal(expected.Kind, generated.Kind);
        Assert.Equal(expected.UnitId, generated.UnitId);
        Assert.Equal(expected.SourcePosition, generated.SourcePosition);
        Assert.Equal(expected.TargetPosition, generated.TargetPosition);
        Assert.Equal(expected.Path, generated.Path);
        Assert.Equal(expected.EventStartIndex, generated.EventStartIndex);
        Assert.Equal(expected.EventCount, generated.EventCount);
    }

    [Fact]
    public void BattleCommandReplayRunner_RejectsMismatchedCommandTrace()
    {
        var command = new BattleCommandTraceEntry(
            Index: 1,
            Tick: 0,
            ActionSerial: 1,
            Kind: BattleCommandKinds.Move,
            UnitId: "hero",
            SourcePosition: new GridPosition(0, 0),
            TargetPosition: new GridPosition(2, 0),
            TargetUnitId: null,
            SkillId: null,
            ResolvedSkillId: null,
            ItemId: null,
            Path: [new GridPosition(1, 0), new GridPosition(2, 0)],
            EventStartIndex: 1,
            EventCount: 1);
        var tampered = command with
        {
            TargetPosition = new GridPosition(1, 0),
        };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        hero.ActionGauge = 100;
        var replay = new BattleState(new BattleGrid(4, 4), [hero]);
        var replayRunner = new BattleCommandReplayRunner(new BattleEngine());

        var result = replayRunner.Replay(replay, [tampered]);

        Assert.False(result.Success);
        Assert.Equal(0, result.ExecutedCommandCount);
        Assert.Equal(tampered, result.FailedCommand);
        Assert.Contains("path mismatch", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void MoveTo_DoesNotChargeZoneCost_WhenTraitIgnoresZoneOfControl()
    {
        var talent = new TalentDefinition
        {
            Id = "ignore_zoc",
            Name = "ignore_zoc",
            Affixes = [new TraitAffix(TraitId.IgnoreZoneOfControl)],
        };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 1), movePower: 3, talents: [talent]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(2, 1));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.MoveTo(state, hero.Id, new GridPosition(1, 1));

        Assert.True(result.Success);
        Assert.Equal(2, state.CurrentAction!.RemainingMovePower);
    }

    [Fact]
    public void HasTrait_ReturnsTrue_WhenActiveBuffProvidesTrait()
    {
        var buff = new BuffDefinition
        {
            Id = "ghost_step",
            Name = "ghost_step",
            IsDebuff = false,
            Affixes = [new TraitAffix(TraitId.IgnoreZoneOfControl)],
        };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));

        hero.ApplyBuff(new BattleBuffInstance(buff, level: 1, remainingTurns: 2, sourceUnitId: hero.Id, appliedAtActionSerial: 0));

        Assert.True(hero.HasTrait(TraitId.IgnoreZoneOfControl));
    }

    [Fact]
    public void RollbackMove_RestoresStartPositionAndMovePower()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);
        engine.MoveTo(state, hero.Id, new GridPosition(1, 0));

        var result = engine.RollbackMove(state, hero.Id);

        Assert.True(result.Success);
        Assert.Equal(new GridPosition(0, 0), hero.Position);
        Assert.Equal(3, state.CurrentAction!.RemainingMovePower);
        Assert.False(state.CurrentAction.HasMoved);
    }

    [Fact]
    public void CastSkill_UsesExistingSkillInstance_ConsumesResourcesAndAppliesBuff()
    {
        var buff = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 5,
            rageCost: 2,
            cooldown: 1,
            powerBase: 10,
            buffs: [new SkillBuffDefinition(buff, level: 2, duration: 3)],
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxMp: 20,
            rage: 10,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(2, 0), maxHp: 500);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(1d));
        engine.BeginAction(state, hero.Id);

        var skill = hero.Character.GetExternalSkills().Single();
        var result = engine.CastSkill(state, hero.Id, skill, enemy.Position);

        Assert.True(result.Success);
        Assert.Null(state.CurrentAction);
        Assert.Equal(15, hero.Mp);
        Assert.Equal(10, hero.Rage);
        Assert.True(enemy.Hp < 500);
        Assert.Equal(1, skill.CurrentCooldown);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == enemy.Id);
        var appliedBuff = Assert.Single(enemy.Buffs);
        Assert.Equal("中毒", appliedBuff.Definition.Id);
        Assert.Equal(2, appliedBuff.Level);
        Assert.Equal(3, appliedBuff.RemainingTurns);
    }

    [Fact]
    public void CastSkill_DoesNotApplyBuff_WhenChanceRollFails()
    {
        var buff = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            buffs: [new SkillBuffDefinition(buff, level: 1, duration: 2, chance: 50)],
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(random: new FixedRandomService(0.75d));
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        Assert.Empty(enemy.Buffs);
        Assert.DoesNotContain(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BuffApplied &&
            battleEvent.UnitId == enemy.Id &&
            battleEvent.Detail == "中毒");
    }

    [Fact]
    public void CastSkill_AppliesBuff_WhenChanceRollSucceeds()
    {
        var buff = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            buffs: [new SkillBuffDefinition(buff, level: 1, duration: 2, chance: 50)],
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(random: new FixedRandomService(0.25d));
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        var appliedBuff = Assert.Single(enemy.Buffs);
        Assert.Equal("中毒", appliedBuff.Definition.Id);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BuffApplied &&
            battleEvent.UnitId == enemy.Id &&
            battleEvent.Detail == "中毒");
    }

    [Fact]
    public void CastSkill_RecordsCriticalDamageEvent()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
                [StatType.CritChance] = 1,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 500);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(new BattleDamageCalculator(new FixedRandomService(0.5d)));
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        var damageEvent = Assert.Single(state.Events.Where(battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == enemy.Id));
        Assert.NotNull(damageEvent.Damage);
        Assert.True(damageEvent.Damage.IsCritical);
        Assert.Equal(hero.Id, damageEvent.Damage.SourceUnitId);
        Assert.True(damageEvent.Damage.Amount > 0);
    }

    [Fact]
    public void CastSkill_RequiresBaseRageBeforeLegendResolution()
    {
        var stagger = new BuffDefinition { Id = "stagger", Name = "stagger", IsDebuff = true };
        var heroic = new TalentDefinition { Id = "heroic", Name = "heroic" };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 3,
            rageCost: 4,
            cooldown: 2,
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3,
            audio: "base_audio",
            animation: "base_anim");
        var legendSkill = new LegendSkillDefinition(
            Id: "strike_legend",
            Name: "奥义.天外流星",
            StartSkill: "strike",
            Probability: 1d,
            Conditions: [new RequiredTalentLegendConditionDefinition("heroic")],
            Buffs: [new SkillBuffDefinition(stagger, level: 2, duration: 2)],
            PowerExtra: 12d,
            RequiredLevel: 1,
            Animation: "aoyi_fx");
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxMp: 20,
            mp: 10,
            rage: 0,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
                [StatType.Wuxing] = 100,
            },
            talents: [heroic],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 500);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(1d),
            legendSkillsProvider: () => [legendSkill]);
        engine.BeginAction(state, hero.Id);

        var skill = hero.Character.GetExternalSkills().Single();
        var result = engine.CastSkill(state, hero.Id, skill, enemy.Position);

        Assert.False(result.Success);
        Assert.Equal("Not enough rage.", result.Message);
        Assert.Equal(0, hero.Rage);
        Assert.Equal(10, hero.Mp);
        Assert.Equal(0, skill.CurrentCooldown);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.SkillCast);
        Assert.Empty(enemy.Buffs);
    }

    [Fact]
    public void CastSkill_UsesBaseRageValidationWhenLegendConditionsAreNotMet()
    {
        var heroic = new TalentDefinition { Id = "heroic", Name = "heroic" };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 3,
            rageCost: 4,
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var legendSkill = new LegendSkillDefinition(
            Id: "strike_legend",
            Name: "奥义.天外流星",
            StartSkill: "strike",
            Probability: 1d,
            Conditions: [new RequiredTalentLegendConditionDefinition("heroic")],
            Buffs: [],
            PowerExtra: 12d,
            RequiredLevel: 1,
            Animation: "aoyi_fx");
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxMp: 20,
            mp: 10,
            rage: 0,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 500);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(
            random: new FixedRandomService(1d),
            legendSkillsProvider: () => [legendSkill]);
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.False(result.Success);
        Assert.Equal("Not enough rage.", result.Message);
    }

    [Fact]
    public void CastSkill_AppliesLegendChanceBonusAsProbabilityMultiplier()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var legendSkill = new LegendSkillDefinition(
            Id: "strike_legend",
            Name: "奥义.天外流星",
            StartSkill: "strike",
            Probability: 0.2d,
            Conditions: [],
            Buffs: [],
            PowerExtra: 12d,
            RequiredLevel: 1,
            Animation: "aoyi_fx");
        var chanceAffix = new SkillAffixDefinition(
            new LegendSkillChanceModifierAffix("strike_legend", ModifierValue.Add(0.1d)));
        var chanceSkillDefinition = TestContentFactory.CreateExternalSkill(
            "chance_source",
            affixes: [chanceAffix]);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills:
            [
                new InitialExternalSkillEntryDefinition(skillDefinition, 1),
                new InitialExternalSkillEntryDefinition(chanceSkillDefinition, 1),
            ]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 500);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.25d),
            legendSkillsProvider: () => [legendSkill]);
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(
            state,
            hero.Id,
            hero.Character.GetExternalSkills().Single(skill => skill.Id == "strike"),
            enemy.Position);

        Assert.True(result.Success);
        Assert.False(result.SkillCast?.IsLegend);
    }

    [Fact]
    public void CastSkill_BroadLearningTraitAddsLegendChanceMultiplier()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var legendSkill = new LegendSkillDefinition(
            Id: "strike_legend",
            Name: "奥义.天外流星",
            StartSkill: "strike",
            Probability: 0.2d,
            Conditions: [],
            Buffs: [],
            PowerExtra: 12d,
            RequiredLevel: 1,
            Animation: "aoyi_fx");
        var broadLearning = new TalentDefinition
        {
            Id = "broad_learning",
            Name = "博览群书",
            Affixes = [new TraitAffix(TraitId.BroadLearning)],
        };
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            talents: [broadLearning],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 500);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.25d),
            legendSkillsProvider: () => [legendSkill]);
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(
            state,
            hero.Id,
            hero.Character.GetExternalSkills().Single(),
            enemy.Position);

        Assert.True(result.Success);
        Assert.True(result.SkillCast?.IsLegend);
    }

    [Fact]
    public void CastSkill_LegendAreaSkillDoesNotDamageAllies()
    {
        var heroic = new TalentDefinition { Id = "heroic", Name = "heroic" };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            rageCost: 2,
            powerBase: 10,
            impactType: SkillImpactType.Square,
            impactSize: 1,
            castSize: 3);
        var legendSkill = new LegendSkillDefinition(
            Id: "strike_legend",
            Name: "奥义.天外流星",
            StartSkill: "strike",
            Probability: 1d,
            Conditions: [new RequiredTalentLegendConditionDefinition("heroic")],
            Buffs: [],
            PowerExtra: 12d,
            RequiredLevel: 1,
            Animation: "aoyi_fx");
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            rage: 2,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            talents: [heroic],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var ally = CreateUnit("ally", team: 1, new GridPosition(1, 1), maxHp: 500);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0), maxHp: 500);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(5, 5), [hero, ally, enemy]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(1d),
            legendSkillsProvider: () => [legendSkill]);
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        Assert.True(result.SkillCast?.IsLegend);
        Assert.Equal(2, hero.Rage);
        Assert.Equal(500, ally.Hp);
        Assert.True(enemy.Hp < 500);
        Assert.DoesNotContain(ally.Id, result.AffectedUnitIds);
        Assert.Contains(enemy.Id, result.AffectedUnitIds);
    }

    [Fact]
    public void ActiveBuffs_ReturnOnlyHighestLevelPerBuffDefinition()
    {
        var buff = new BuffDefinition { Id = "shield", Name = "shield", IsDebuff = false };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        hero.ApplyBuff(new BattleBuffInstance(buff, level: 1, remainingTurns: 5, "hero", 1));
        hero.ApplyBuff(new BattleBuffInstance(buff, level: 3, remainingTurns: 1, "hero", 2));

        var active = hero.GetActiveBuffs();

        var activeBuff = Assert.Single(active);
        Assert.Equal(3, activeBuff.Level);
        Assert.Equal(5, activeBuff.RemainingTurns);
        Assert.Single(hero.Buffs);
    }

    [Fact]
    public void ApplyBuff_StackPolicy_UsesEffectiveLevelAndMaxStacks()
    {
        var buff = new BuffDefinition
        {
            Id = "stacking_power",
            Name = "stacking_power",
            IsDebuff = false,
            StackPolicy = BuffStackPolicies.Stack,
            MaxStacks = 2,
            Affixes =
            [
                new BuffLevelStatModifierAffix(StatType.Attack, AddPerLevel: 5),
            ],
        };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));

        hero.ApplyBuff(new BattleBuffInstance(buff, level: 2, remainingTurns: 2, hero.Id, 1));
        hero.ApplyBuff(new BattleBuffInstance(buff, level: 2, remainingTurns: 3, hero.Id, 2));
        hero.ApplyBuff(new BattleBuffInstance(buff, level: 2, remainingTurns: 1, hero.Id, 3));

        var active = Assert.Single(hero.Buffs);
        Assert.Equal(2, active.StackCount);
        Assert.Equal(4, active.EffectiveLevel);
        Assert.Equal(3, active.RemainingTurns);
        Assert.Equal(hero.Character.GetStat(StatType.Attack) + 20, hero.GetStat(StatType.Attack));
    }

    [Fact]
    public void TargetActionEndBuff_ExpiresAfterConfiguredTargetActions()
    {
        var buff = new BuffDefinition
        {
            Id = "short_guard",
            Name = "short_guard",
            IsDebuff = false,
            DurationTiming = BuffDurationTimings.TargetActionEnd,
        };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        hero.ApplyBuff(new BattleBuffInstance(buff, level: 1, remainingTurns: 1, hero.Id, 0));
        hero.ActionGauge = 100;
        engine.BeginAction(state, hero.Id);

        var result = engine.Wait(state, hero.Id);

        Assert.True(result.Success);
        Assert.Empty(hero.Buffs);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BuffRemoved &&
            battleEvent.UnitId == hero.Id);
    }

    [Fact]
    public void AddRage_ClampsToBattleRageCap()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), rage: 5);

        hero.AddRage(10);

        Assert.Equal(BattleUnit.MaxRage, hero.Rage);
    }

    [Fact]
    public void CastSkill_CanGrantRageToAttackerAndDamagedEnemy()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 1,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(new BattleDamageCalculator(new FixedRandomService(0.5d)), random: new FixedRandomService(0.1d));
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        Assert.Equal(2, hero.Rage);
        Assert.Equal(1, enemy.Rage);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.RageChanged &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "attack:2");
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.RageChanged &&
            battleEvent.UnitId == enemy.Id &&
            battleEvent.Detail == "damaged:1");
    }

    [Fact]
    public void AdvanceUntilNextAction_AppliesPoisonOnTimelineRound()
    {
        var poison = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), hp: 100, stats: new Dictionary<StatType, int>
        {
            [StatType.Dingli] = 0,
        }, actionSpeed: 1);
        hero.ApplyBuff(new BattleBuffInstance(poison, level: 2, remainingTurns: 2, "enemy", 0));
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine(random: new FixedRandomService(0.5d));

        Assert.Throws<InvalidOperationException>(() => engine.AdvanceUntilNextAction(state, maxTicks: 50));

        Assert.Equal(48, hero.Hp);
        Assert.Equal(1, Assert.Single(hero.Buffs).RemainingTurns);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "中毒" &&
            battleEvent.Damage is { Amount: 52, IsCritical: false });
    }

    [Fact]
    public void EndAction_PreservesActionGaugeOverflow()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        var ally = CreateUnit("ally", team: 1, new GridPosition(1, 0));
        var state = new BattleState(new BattleGrid(4, 4), [hero, ally]);
        var engine = new BattleEngine();

        hero.ActionGauge = 120d;
        engine.BeginAction(state, hero.Id);

        var result = engine.EndAction(state, hero.Id);

        Assert.True(result.Success);
        Assert.Equal(20d, hero.ActionGauge);
    }

    [Fact]
    public void DamageCalculator_UsesActiveBuffStatModifiers()
    {
        var attackUp = new BuffDefinition
        {
            Id = "attack_up",
            Name = "attack_up",
            IsDebuff = false,
            Affixes = [new StatModifierAffix(StatType.Attack, ModifierValue.Add(100))],
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            });
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0));
        var skillDefinition = TestContentFactory.CreateExternalSkill("strike", powerBase: 10);
        source.Character.SetExternalSkillState(skillDefinition, level: 1, exp: 0, active: true);
        var skill = source.Character.GetExternalSkills().Single();
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        var withoutBuff = calculator.CalculateSkillDamage(new BattleDamageContext(source, target, skill));
        source.ApplyBuff(new BattleBuffInstance(attackUp, level: 1, remainingTurns: 3, source.Id, 1));

        var withBuff = calculator.CalculateSkillDamage(new BattleDamageContext(source, target, skill));

        Assert.True(withBuff.Amount > withoutBuff.Amount);
    }

    [Fact]
    public void BeginAction_UsesBuffLevelMovementModifiers()
    {
        var light = new BuffDefinition
        {
            Id = "轻身",
            Name = "轻身",
            IsDebuff = false,
            Affixes = [new BuffLevelStatModifierAffix(StatType.Movement, AddBase: 1, AddPerLevel: 1)],
        };
        var slow = new BuffDefinition
        {
            Id = "缓速",
            Name = "缓速",
            IsDebuff = true,
            Affixes = [new BuffLevelStatModifierAffix(StatType.Movement, AddPerLevel: -1.5)],
        };
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            movePower: null,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Shenfa] = 101,
            });
        hero.ApplyBuff(new BattleBuffInstance(light, level: 2, remainingTurns: 3, hero.Id, 1));
        hero.ApplyBuff(new BattleBuffInstance(slow, level: 1, remainingTurns: 3, hero.Id, 2));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(8, 8), [hero]);
        var engine = new BattleEngine();

        engine.BeginAction(state, hero.Id);

        Assert.Equal(5, state.CurrentAction!.RemainingMovePower);
    }

    [Fact]
    public void CastSkill_UsesInternalInjuryCostHookForValidationAndSpending()
    {
        var internalInjury = new BuffDefinition
        {
            Id = "内伤",
            Name = "内伤",
            IsDebuff = true,
            Affixes = [CreateInternalInjuryCostHook()],
        };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 10,
            powerBase: 1,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxMp: 30,
            mp: 12,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ApplyBuff(new BattleBuffInstance(internalInjury, level: 2, remainingTurns: 3, enemy.Id, 1));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(new BattleDamageCalculator(new FixedRandomService(0.5d)));
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        Assert.Equal(0, hero.Mp);
    }

    [Fact]
    public void CastSkill_FailsWhenInternalInjuryCostHookExceedsCurrentMp()
    {
        var internalInjury = new BuffDefinition
        {
            Id = "内伤",
            Name = "内伤",
            IsDebuff = true,
            Affixes = [CreateInternalInjuryCostHook()],
        };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 10,
            powerBase: 1,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxMp: 30,
            mp: 11,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ApplyBuff(new BattleBuffInstance(internalInjury, level: 2, remainingTurns: 3, enemy.Id, 1));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.False(result.Success);
        Assert.Equal("Not enough MP.", result.Message);
        Assert.Equal(11, hero.Mp);
    }

    [Fact]
    public void EvaluateSkillAvailability_UsesResolvedMpCostAndReportsUnavailableStatus()
    {
        var internalInjury = new BuffDefinition
        {
            Id = "内伤",
            Name = "内伤",
            IsDebuff = true,
            Affixes = [CreateInternalInjuryCostHook()],
        };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 10,
            powerBase: 1,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxMp: 30,
            mp: 11,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ApplyBuff(new BattleBuffInstance(internalInjury, level: 2, remainingTurns: 3, enemy.Id, 1));
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine();

        var availability = engine.EvaluateSkillAvailability(state, hero.Id, hero.Character.GetExternalSkills().Single());

        Assert.Equal(12, availability.MpCost);
        Assert.False(availability.IsAvailable);
        Assert.Equal(BattleSkillAvailabilityStatus.NotEnoughMp, availability.Status);
    }

    [Fact]
    public void EvaluateSkillAvailability_ReportsCooldownBeforeAllowingSelection()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 3,
            cooldown: 2,
            powerBase: 1,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var skill = hero.Character.GetExternalSkills().Single();
        skill.CurrentCooldown = 2;
        var engine = new BattleEngine();

        var availability = engine.EvaluateSkillAvailability(state, hero.Id, skill);

        Assert.False(availability.IsAvailable);
        Assert.Equal(BattleSkillAvailabilityStatus.Cooldown, availability.Status);
        Assert.Equal(2, availability.RemainingCooldown);
    }

    [Fact]
    public void EvaluateSkillAvailability_RejectsRandomBeforeSkillCostHookInPreviewMode()
    {
        var randomCostBuff = new BuffDefinition
        {
            Id = "random_cost",
            Name = "random_cost",
            IsDebuff = true,
            Affixes =
            [
                new HookAffix
                {
                    Timing = HookTiming.BeforeSkillCost,
                    Conditions =
                    [
                        new ChanceBattleHookConditionDefinition(0.5d),
                    ],
                    Effects =
                    [
                        new ModifyMpCostBattleHookEffectDefinition(ModifierOp.Increase, Delta: 0.5d),
                    ],
                },
            ],
        };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 10,
            powerBase: 1,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ApplyBuff(new BattleBuffInstance(randomCostBuff, level: 1, remainingTurns: 3, enemy.Id, 1));
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine();

        Assert.Throws<InvalidOperationException>(() =>
            engine.EvaluateSkillAvailability(state, hero.Id, hero.Character.GetExternalSkills().Single()));
    }

    [Fact]
    public void CastSkill_PoisonMasteryStrengthensPoisonBeforeApplication()
    {
        var poison = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var talent = new TalentDefinition
        {
            Id = "毒系精通",
            Name = "毒系精通",
            Affixes = [CreatePoisonMasteryHook()],
        };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "poison_strike",
            powerBase: 1,
            buffs: [new SkillBuffDefinition(poison, level: 2, duration: 3)],
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            talents: [talent],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(new BattleDamageCalculator(new FixedRandomService(0.5d)));
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        var applied = Assert.Single(enemy.Buffs);
        Assert.Equal(5, applied.Level);
        Assert.Equal(5, applied.RemainingTurns);
    }

    [Fact]
    public void BeginAction_HookAppliedBuffRunsBeforeBuffAppliedLifecycle()
    {
        var recovery = new BuffDefinition { Id = "恢复", Name = "恢复", IsDebuff = false };
        var applyBuffHook = new HookAffix
        {
            Timing = HookTiming.BeforeActionStart,
            Effects =
            [
                new ApplyBuffBattleEffectDefinition(
                    new SelfBattleTargetSelectorDefinition(),
                    recovery.Id,
                    Level: 1,
                    Duration: 2),
            ],
        };
        var strengthenHook = new HookAffix
        {
            Timing = HookTiming.BeforeBuffApplied,
            Conditions = [new ContextBuffIdBattleHookConditionDefinition(recovery.Id)],
            Effects = [new StrengthenContextBuffBattleHookEffectDefinition(LevelDelta: 2, TurnDelta: 1)],
        };
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            talents:
            [
                CreateDamageContextTalent("普照", applyBuffHook),
                CreateDamageContextTalent("疗伤精通", strengthenHook),
            ]);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine(buffResolver: id => id == recovery.Id ? recovery : throw new KeyNotFoundException(id));

        var action = engine.BeginAction(state, hero.Id);

        Assert.NotNull(action);
        var applied = Assert.Single(hero.Buffs);
        Assert.Equal(3, applied.Level);
        Assert.Equal(3, applied.RemainingTurns);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BuffApplied &&
            battleEvent.UnitId == hero.Id &&
            battleEvent.Detail == "BeforeActionStart:恢复");
    }

    [Fact]
    public void CastSkill_HookRemovedBuffRunsOnBuffRemovedLifecycle()
    {
        var poison = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var removeBuffHook = new HookAffix
        {
            Timing = HookTiming.OnHitConfirmed,
            Effects =
            [
                new RemoveBuffBattleEffectDefinition(
                    new TargetBattleTargetSelectorDefinition(),
                    poison.Id),
            ],
        };
        var removedRageHook = new HookAffix
        {
            Timing = HookTiming.OnBuffRemoved,
            Conditions = [new ContextBuffIdBattleHookConditionDefinition(poison.Id)],
            Effects =
            [
                new AddRageBattleEffectDefinition(
                    new SelfBattleTargetSelectorDefinition(),
                    Value: 2),
            ],
        };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 1,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            talents: [CreateDamageContextTalent("净化攻击", removeBuffHook)],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit(
            "target",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            talents: [CreateDamageContextTalent("去毒回怒", removedRageHook)]);
        target.ApplyBuff(new BattleBuffInstance(poison, level: 1, remainingTurns: 3, source.Id, 1));
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.1d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.Empty(target.Buffs);
        Assert.Equal(3, target.Rage);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BuffRemoved &&
            battleEvent.UnitId == target.Id &&
            battleEvent.Detail == "OnHitConfirmed:中毒");
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.RageChanged &&
            battleEvent.UnitId == target.Id &&
            battleEvent.Detail == "OnBuffRemoved:2");
    }

    [Fact]
    public void CastSkill_AppliesDebuffsToTargetAndBuffsToSource()
    {
        var poison = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var recovery = new BuffDefinition { Id = "恢复", Name = "恢复", IsDebuff = false };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "mixed_buff_strike",
            powerBase: 1,
            buffs:
            [
                new SkillBuffDefinition(poison, level: 2, duration: 3),
                new SkillBuffDefinition(recovery, level: 1, duration: 2),
            ],
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [hero, enemy]);
        var engine = new BattleEngine(new BattleDamageCalculator(new FixedRandomService(0.5d)));
        engine.BeginAction(state, hero.Id);

        var result = engine.CastSkill(state, hero.Id, hero.Character.GetExternalSkills().Single(), enemy.Position);

        Assert.True(result.Success);
        var sourceBuff = Assert.Single(hero.Buffs);
        Assert.Equal(recovery.Id, sourceBuff.Definition.Id);
        var targetBuff = Assert.Single(enemy.Buffs);
        Assert.Equal(poison.Id, targetBuff.Definition.Id);
    }

    [Fact]
    public void BeginAction_PuzhaoAppliesRecoveryBuffToNearbyAllies()
    {
        var talent = new TalentDefinition
        {
            Id = "普照",
            Name = "普照",
            Affixes = [CreatePuzhaoHook()],
        };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), talents: [talent]);
        var ally = CreateUnit("ally", team: 1, new GridPosition(2, 0));
        var distant = CreateUnit("distant", team: 1, new GridPosition(4, 0));
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 0));
        var recoveryBuff = new BuffDefinition
        {
            Id = "恢复",
            Name = "恢复",
            IsDebuff = false,
        };
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 6), [hero, ally, distant, enemy]);
        var engine = new BattleEngine(
            random: new FixedRandomService(0.1d),
            buffResolver: id => id == recoveryBuff.Id
                ? recoveryBuff
                : throw new KeyNotFoundException(id));

        engine.BeginAction(state, hero.Id);

        Assert.Equal("恢复", Assert.Single(hero.Buffs).Definition.Id);
        Assert.Equal("恢复", Assert.Single(ally.Buffs).Definition.Id);
        Assert.Empty(distant.Buffs);
        Assert.Empty(enemy.Buffs);
    }

    [Fact]
    public void AdvanceUntilNextAction_ReducesCooldownEveryTimelineRound()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill("strike", cooldown: 3, powerBase: 1);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            actionSpeed: 1,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        hero.Character.GetExternalSkills().Single().CurrentCooldown = 2;
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();

        Assert.Throws<InvalidOperationException>(() => engine.AdvanceUntilNextAction(state, maxTicks: 50));

        Assert.Equal(1, hero.Character.GetExternalSkills().Single().CurrentCooldown);
    }

    [Fact]
    public void CastSkill_QiankunShiftCanHalveIncomingDamage()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var sourceStats = new Dictionary<StatType, int>
        {
            [StatType.Quanzhang] = 100,
            [StatType.Bili] = 120,
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: sourceStats,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var plainTarget = CreateUnit("plain", team: 2, new GridPosition(1, 0), maxHp: 500);
        var talent = new TalentDefinition
        {
            Id = "乾坤大挪移",
            Name = "乾坤大挪移",
            Affixes = [CreateQiankunShiftHook()],
        };
        var qiankunTarget = CreateUnit("qiankun", team: 2, new GridPosition(1, 1), maxHp: 500, talents: [talent]);
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        var expected = calculator.CalculateSkillDamage(new BattleDamageContext(source, plainTarget, source.Character.GetExternalSkills().Single())).Amount;
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, qiankunTarget]);
        var engine = new BattleEngine(calculator, random: new FixedRandomService(0.1d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), qiankunTarget.Position);

        Assert.True(result.Success);
        Assert.Equal(500 - expected / 2, qiankunTarget.Hp);
    }

    [Fact]
    public void CastSkill_BeforeHitResolvedCancelHit_SuppressesHitEffectsAndSkipsOnDamageTaken()
    {
        var debuff = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            buffs: [new SkillBuffDefinition(debuff, level: 1, duration: 2)],
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit(
            "target",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            talents:
            [
                CreateDamageContextTalent("易容", CreateBeforeHitCancelHook()),
                CreateDamageContextTalent(
                    "受击回怒",
                    new HookAffix
                    {
                        Timing = HookTiming.OnDamageTaken,
                        Conditions = [new DamagePositiveBattleHookConditionDefinition()],
                        Effects =
                        [
                            new AddRageBattleEffectDefinition(
                                new SelfBattleTargetSelectorDefinition(),
                                Value: 2),
                        ],
                    }),
            ]);
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.1d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.Equal(500, target.Hp);
        Assert.Equal(0, target.Rage);
        Assert.Empty(target.Buffs);

        var damageEvent = Assert.Single(state.Events.Where(battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == target.Id));
        Assert.Equal(0, damageEvent.Damage?.Amount ?? -1);
        Assert.DoesNotContain(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.RageChanged &&
            battleEvent.UnitId == target.Id &&
            string.Equals(battleEvent.Detail, "OnDamageTaken:2", StringComparison.Ordinal));
    }

    [Fact]
    public void CastSkill_BeforeHitResolvedSourceOverrideAndFumbleUseLegacyOrder()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            talents:
            [
                CreateDamageContextTalent("破闪避", CreateSetHitSuccessWhenMissHook()),
                CreateDamageContextTalent("白内障", CreateSourceFumbleHook()),
            ],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit(
            "target",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            talents:
            [
                CreateDamageContextTalent("闪避", CreateBeforeHitCancelHook()),
            ]);
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.1d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.Equal(500, target.Hp);
        var damageEvent = Assert.Single(state.Events.Where(battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == target.Id));
        Assert.Equal(0, damageEvent.Damage?.Amount ?? -1);
    }

    [Fact]
    public void CastSkill_BeforeHitResolvedSetHitSuccessRestoresHitEffects()
    {
        var debuff = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            buffs: [new SkillBuffDefinition(debuff, level: 1, duration: 2)],
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            talents:
            [
                CreateDamageContextTalent("破闪避", CreateSetHitSuccessWhenMissHook()),
            ],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit(
            "target",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            talents:
            [
                CreateDamageContextTalent("闪避", CreateBeforeHitCancelHook()),
            ]);
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.1d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.True(target.Hp < 500);
        var buff = Assert.Single(target.Buffs);
        Assert.Equal("中毒", buff.Definition.Id);
    }

    [Fact]
    public void CastSkill_BeforeHitResolvedGenderConditionMatchesFemaleAndEunuch()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var talent = CreateDamageContextTalent("段王爷的电眼", CreateFemaleOrEunuchMissHook());
        var femaleSource = CreateUnit(
            "female_source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)],
            gender: CharacterGender.Female);
        var eunuchSource = CreateUnit(
            "eunuch_source",
            team: 1,
            new GridPosition(0, 1),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)],
            gender: CharacterGender.Eunuch);
        var maleSource = CreateUnit(
            "male_source",
            team: 1,
            new GridPosition(0, 2),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)],
            gender: CharacterGender.Male);
        var femaleTarget = CreateUnit("female_target", team: 2, new GridPosition(1, 0), maxHp: 500, talents: [talent]);
        var eunuchTarget = CreateUnit("eunuch_target", team: 2, new GridPosition(1, 1), maxHp: 500, talents: [talent]);
        var maleTarget = CreateUnit("male_target", team: 2, new GridPosition(1, 2), maxHp: 500, talents: [talent]);
        var state = new BattleState(new BattleGrid(4, 4), [femaleSource, eunuchSource, maleSource, femaleTarget, eunuchTarget, maleTarget]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.1d));

        femaleSource.ActionGauge = 100;
        engine.BeginAction(state, femaleSource.Id);
        var femaleResult = engine.CastSkill(state, femaleSource.Id, femaleSource.Character.GetExternalSkills().Single(), femaleTarget.Position);

        eunuchSource.ActionGauge = 100;
        engine.BeginAction(state, eunuchSource.Id);
        var eunuchResult = engine.CastSkill(state, eunuchSource.Id, eunuchSource.Character.GetExternalSkills().Single(), eunuchTarget.Position);

        maleSource.ActionGauge = 100;
        engine.BeginAction(state, maleSource.Id);
        var maleResult = engine.CastSkill(state, maleSource.Id, maleSource.Character.GetExternalSkills().Single(), maleTarget.Position);

        Assert.True(femaleResult.Success);
        Assert.True(eunuchResult.Success);
        Assert.True(maleResult.Success);
        Assert.Equal(500, femaleTarget.Hp);
        Assert.Equal(500, eunuchTarget.Hp);
        Assert.True(maleTarget.Hp < 500);
    }

    [Fact]
    public void CastSkill_OnHitConfirmedRunsBeforeSkillBuffsAndSkipsOnMiss()
    {
        var stun = new BuffDefinition { Id = "晕眩", Name = "晕眩", IsDebuff = true };
        var poison = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            buffs: [new SkillBuffDefinition(poison, level: 1, duration: 2)],
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            talents:
            [
                CreateDamageContextTalent("段王爷的电眼", CreateOnHitConfirmedTargetStunHook(stun)),
            ],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var hitTarget = CreateUnit(
            "hit_target",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            gender: CharacterGender.Female);
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, hitTarget]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.1d),
            buffResolver: buffId => string.Equals(buffId, stun.Id, StringComparison.Ordinal)
                ? stun
                : throw new InvalidOperationException($"Unexpected buff '{buffId}'."));
        engine.BeginAction(state, source.Id);

        var hitResult = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), hitTarget.Position);

        Assert.True(hitResult.Success);
        Assert.Equal(["晕眩", "中毒"], hitTarget.Buffs.Select(buff => buff.Definition.Id).ToArray());

        var missSource = CreateUnit(
            "miss_source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            talents:
            [
                CreateDamageContextTalent("段王爷的电眼", CreateOnHitConfirmedTargetStunHook(stun)),
            ],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var missTarget = CreateUnit(
            "miss_target",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            talents:
            [
                CreateDamageContextTalent("易容", CreateBeforeHitCancelHook()),
            ],
            gender: CharacterGender.Female);
        missSource.ActionGauge = 100;
        var missState = new BattleState(new BattleGrid(4, 4), [missSource, missTarget]);
        var missEngine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.1d),
            buffResolver: buffId => string.Equals(buffId, stun.Id, StringComparison.Ordinal)
                ? stun
                : throw new InvalidOperationException($"Unexpected buff '{buffId}'."));
        missEngine.BeginAction(missState, missSource.Id);

        var missResult = missEngine.CastSkill(missState, missSource.Id, missSource.Character.GetExternalSkills().Single(), missTarget.Position);

        Assert.True(missResult.Success);
        Assert.Empty(missTarget.Buffs);
    }

    [Fact]
    public void CastSkill_EvasionBuffCanCauseMissBeforeHooks()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0), maxHp: 500);
        target.ApplyBuff(new BattleBuffInstance(
            new BuffDefinition
            {
                Id = "飘渺",
                Name = "飘渺",
                IsDebuff = false,
                Affixes = [new BuffLevelStatModifierAffix(StatType.Evasion, AddPerLevel: 0.07)],
            },
            level: 8,
            remainingTurns: 3,
            sourceUnitId: source.Id,
            appliedAtActionSerial: 0));
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.2d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.Equal(500, target.Hp);
        var damageEvent = Assert.Single(state.Events.Where(battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == target.Id));
        Assert.Equal(0, damageEvent.Damage?.Amount ?? -1);
    }

    [Fact]
    public void CastSkill_AccuracyCanTurnMissBackIntoHit()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
                [StatType.Accuracy] = 1,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0), maxHp: 500);
        target.ApplyBuff(new BattleBuffInstance(
            new BuffDefinition
            {
                Id = "飘渺",
                Name = "飘渺",
                IsDebuff = false,
                Affixes = [new BuffLevelStatModifierAffix(StatType.Evasion, AddPerLevel: 0.07)],
            },
            level: 8,
            remainingTurns: 3,
            sourceUnitId: source.Id,
            appliedAtActionSerial: 0));
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.2d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.True(target.Hp < 500);
        Assert.DoesNotContain(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged &&
            battleEvent.UnitId == target.Id &&
            battleEvent.Damage?.Amount == 0);
    }

    [Fact]
    public void CastSkill_AggregatesDamageContextHookModifiersBeforeDamageRoll()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var sourceStats = new Dictionary<StatType, int>
        {
            [StatType.Quanzhang] = 100,
            [StatType.Bili] = 120,
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: sourceStats,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var mixedYuan = TestContentFactory.CreateInternalSkill("混元功");
        var guardedTarget = CreateUnit(
            "guarded",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 500,
            level: 5,
            talents:
            [
                CreateDamageContextTalent("金刚", CreateJingangDamageContextHook()),
                CreateDamageContextTalent("混元一气", CreateInternalSkillDefenceMultiplierHook("混元功", 1.5d)),
                CreateDamageContextTalent("宝甲", CreateFinalDamageMultiplierHook(0.95d)),
            ],
            internalSkills: [new InitialInternalSkillEntryDefinition(mixedYuan, Equipped: true)]);
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        var expectedContext = calculator.CreateSkillDamageContext(new BattleDamageContext(source, guardedTarget, source.Character.GetExternalSkills().Single()));
        expectedContext.AddModifier(BattleDamageContextField.TargetDefence, ModifierOp.More, 1.2d);
        expectedContext.AddModifier(BattleDamageContextField.TargetDefence, ModifierOp.PostAdd, 50d);
        expectedContext.AddModifier(BattleDamageContextField.TargetDefence, ModifierOp.More, 1.5d);
        expectedContext.AddModifier(BattleDamageContextField.FinalDamage, ModifierOp.More, 0.95d);
        var expected = calculator.CalculateSkillDamage(expectedContext).Amount;
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, guardedTarget]);
        var engine = new BattleEngine(calculator);
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), guardedTarget.Position);

        Assert.True(result.Success);
        Assert.Equal(500 - expected, guardedTarget.Hp);
    }

    [Fact]
    public void CastSkill_IshirenDoublesSourceAttackAndCriticalChanceBelowTwentyPercentHp()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var sourceStats = new Dictionary<StatType, int>
        {
            [StatType.Quanzhang] = 100,
            [StatType.Bili] = 120,
            [StatType.Fuyuan] = 250,
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            hp: 20,
            stats: sourceStats,
            talents: [CreateIshirenTalent()],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0), maxHp: 3000);
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.3d));
        var expectedContext = calculator.CreateSkillDamageContext(
            new BattleDamageContext(source, target, source.Character.GetExternalSkills().Single()));
        expectedContext.AddModifier(BattleDamageContextField.SourceAttack, ModifierOp.More, 2d);
        expectedContext.AddModifier(BattleDamageContextField.CriticalChance, ModifierOp.More, 2d);
        var expected = calculator.CalculateSkillDamage(expectedContext).Amount;
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(calculator);
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.Equal(3000 - expected, target.Hp);
    }

    [Fact]
    public void CastSkill_IshirenDoesNotTriggerAtHalfHpWithoutCaotouBaixing()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var sourceStats = new Dictionary<StatType, int>
        {
            [StatType.Quanzhang] = 100,
            [StatType.Bili] = 120,
            [StatType.Fuyuan] = 250,
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            hp: 50,
            stats: sourceStats,
            talents: [CreateIshirenTalent()],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0), maxHp: 1000);
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.3d));
        var expected = calculator.CalculateSkillDamage(
            new BattleDamageContext(source, target, source.Character.GetExternalSkills().Single())).Amount;
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(calculator);
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.Equal(1000 - expected, target.Hp);
    }

    [Fact]
    public void CastSkill_IshirenRaisesTargetDefenceUpToHalfHpWithCaotouBaixing()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var sourceStats = new Dictionary<StatType, int>
        {
            [StatType.Quanzhang] = 100,
            [StatType.Bili] = 120,
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: sourceStats,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit(
            "target",
            team: 2,
            new GridPosition(1, 0),
            maxHp: 1000,
            hp: 500,
            talents:
            [
                CreateIshirenTalent(),
                new TalentDefinition
                {
                    Id = "草头百姓",
                    Name = "草头百姓",
                },
            ]);
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        var expectedContext = calculator.CreateSkillDamageContext(
            new BattleDamageContext(source, target, source.Character.GetExternalSkills().Single()));
        expectedContext.AddModifier(BattleDamageContextField.TargetDefence, ModifierOp.More, 1.5d);
        var expected = calculator.CalculateSkillDamage(expectedContext).Amount;
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(calculator);
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.Equal(500 - expected, target.Hp);
    }

    [Fact]
    public void CastSkill_TargetOnlyDamageContextHooksDoNotTriggerFromSource()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var sourceStats = new Dictionary<StatType, int>
        {
            [StatType.Quanzhang] = 100,
            [StatType.Bili] = 120,
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: sourceStats,
            talents:
            [
                CreateDamageContextTalent("金刚", CreateTargetOnlyJingangDamageContextHook()),
                CreateDamageContextTalent("宝甲", CreateTargetOnlyFinalDamageMultiplierHook(0.95d)),
            ],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0), maxHp: 500);
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        var expected = calculator.CalculateSkillDamage(new BattleDamageContext(source, target, source.Character.GetExternalSkills().Single())).Amount;
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(calculator);
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.Equal(500 - expected, target.Hp);
    }

    [Fact]
    public void CastSkill_AggregatesSourceSideDamageContextHookModifiers()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "太极拳",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var sourceStats = new Dictionary<StatType, int>
        {
            [StatType.Quanzhang] = 100,
            [StatType.Bili] = 120,
        };
        var northSea = TestContentFactory.CreateInternalSkill("归海吞涛功");
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: sourceStats,
            talents:
            [
                CreateDamageContextTalent("玄海真气", CreateSourceInternalSkillAttackMultiplierHook("归海吞涛功", 1.8d)),
                CreateDamageContextTalent("太极宗师", CreateSourceSkillNameAttackAndCritHook("太极", 1.2d, 0.15d)),
                CreateDamageContextTalent("神经病", CreateSourceAttackHighMultiplierHook(1.1d)),
                CreateDamageContextTalent("鲁莽", CreateSourceAttackMultiplierHook(1.06d)),
            ],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)],
            internalSkills: [new InitialInternalSkillEntryDefinition(northSea, Equipped: true)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0), maxHp: 1000);
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));
        var expectedContext = calculator.CreateSkillDamageContext(new BattleDamageContext(source, target, source.Character.GetExternalSkills().Single()));
        expectedContext.AddModifier(BattleDamageContextField.SourceAttack, ModifierOp.More, 1.8d);
        expectedContext.AddModifier(BattleDamageContextField.SourceAttack, ModifierOp.More, 1.2d);
        expectedContext.AddModifier(BattleDamageContextField.CriticalChance, ModifierOp.Add, 0.15d);
        expectedContext.AddModifier(BattleDamageContextField.SourceAttackHigh, ModifierOp.More, 1.1d);
        expectedContext.AddModifier(BattleDamageContextField.SourceAttack, ModifierOp.More, 1.06d);
        var expected = calculator.CalculateSkillDamage(expectedContext).Amount;
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(calculator);
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.Equal(1000 - expected, target.Hp);
    }

    [Fact]
    public void CastSkill_RequestsSpeechWhenBeforeSkillCastWeaponTypeHookMatches()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "剑圣九式",
            powerBase: 10,
            type: WeaponType.Jianfa,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var talent = new TalentDefinition
        {
            Id = "浪子剑客",
            Name = "浪子剑客",
            Affixes = [CreateSourceSkillWeaponTypeSpeechHook(WeaponType.Jianfa, "无招胜有招!")],
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Jianfa] = 100,
                [StatType.Bili] = 120,
            },
            talents: [talent],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0));
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.05d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        var speech = Assert.Single(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.SpeechRequested);
        Assert.Equal(source.Id, speech.UnitId);
        Assert.Equal("无招胜有招!", speech.Speech?.Text);
    }

    [Fact]
    public void CastSkill_DoesNotRequestSpeechWhenBeforeSkillCastWeaponTypeHookDoesNotMatch()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "碎星掌",
            powerBase: 10,
            type: WeaponType.Quanzhang,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var talent = new TalentDefinition
        {
            Id = "浪子剑客",
            Name = "浪子剑客",
            Affixes = [CreateSourceSkillWeaponTypeSpeechHook(WeaponType.Jianfa, "无招胜有招!")],
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            talents: [talent],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0));
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.05d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.SpeechRequested);
    }

    [Fact]
    public void CastSkill_AfterSkillCastWeaponTypeHookReceivesSkillContext()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "剑圣九式",
            powerBase: 10,
            type: WeaponType.Jianfa,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var talent = new TalentDefinition
        {
            Id = "浪子剑客",
            Name = "浪子剑客",
            Affixes = [CreateAfterSkillCastWeaponTypeSpeechHook(WeaponType.Jianfa, "剑随心动")],
        };
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Jianfa] = 100,
                [StatType.Bili] = 120,
            },
            talents: [talent],
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0));
        source.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [source, target]);
        var engine = new BattleEngine(
            new BattleDamageCalculator(new FixedRandomService(0.5d)),
            random: new FixedRandomService(0.05d));
        engine.BeginAction(state, source.Id);

        var result = engine.CastSkill(state, source.Id, source.Character.GetExternalSkills().Single(), target.Position);

        Assert.True(result.Success);
        var speech = Assert.Single(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.SpeechRequested);
        Assert.Equal(HookTiming.AfterSkillCast, speech.Timing);
        Assert.Equal("剑随心动", speech.Speech?.Text);
    }

    [Fact]
    public void DamageCalculator_UsesSkillPowerStatsAndDefenceReduction()
    {
        var source = CreateUnit(
            "source",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            });
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0));
        var skillDefinition = TestContentFactory.CreateExternalSkill("strike", powerBase: 10);
        source.Character.SetExternalSkillState(skillDefinition, level: 1, exp: 0, active: true);
        var skill = source.Character.GetExternalSkills().Single();
        var calculator = new BattleDamageCalculator(new FixedRandomService(0.5d));

        var result = calculator.CalculateSkillDamage(new BattleDamageContext(source, target, skill));

        var attack = 10d * (2d + 120d / 200d) * 2.5d * (4d + 120d / 120d);
        var defence = 150d + 10d * 8d;
        var expected = (int)(attack * (1d - BattleDamageCalculator.CalculateDefenceReduction(defence)));
        Assert.Equal(expected, result.Amount);
        Assert.False(result.IsCritical);
        Assert.Equal(0d, result.CriticalChance);
    }

    [Fact]
    public void UseItem_CanTargetAllyOnlyWithTraitAndRange()
    {
        var talent = new TalentDefinition
        {
            Id = "ally_item",
            Name = "ally_item",
            Affixes = [new TraitAffix(TraitId.CanUseItemOnAlly)],
        };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), talents: [talent]);
        var ally = CreateUnit("ally", team: 1, new GridPosition(2, 0), maxMp: 20, mp: 5);
        hero.ActionGauge = 100;
        var item = new NormalItemDefinition
        {
            Id = "mp_pill",
            Name = "mp_pill",
            Type = ItemType.Consumable,
            UseEffects = [new AddMpItemUseEffectDefinition(10)],
        };
        var state = new BattleState(new BattleGrid(5, 5), [hero, ally]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.UseItem(state, hero.Id, item, ally.Id);

        Assert.True(result.Success);
        Assert.Equal(15, ally.Mp);
        Assert.Null(state.CurrentAction);
    }

    [Fact]
    public void UseItem_AddsTargetItemCooldownAndBlocksRegularReuse()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxMp: 20, mp: 5);
        hero.ActionGauge = 100;
        var item = new NormalItemDefinition
        {
            Id = "mp_pill",
            Name = "mp_pill",
            Type = ItemType.Consumable,
            Cooldown = 2,
            UseEffects = [new AddMpItemUseEffectDefinition(1)],
        };
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var first = engine.UseItem(state, hero.Id, item, hero.Id);

        Assert.True(first.Success);
        Assert.Equal(2, hero.ItemCooldown);

        hero.ActionGauge = 100;
        engine.BeginAction(state, hero.Id);
        var second = engine.UseItem(state, hero.Id, item, hero.Id);

        Assert.False(second.Success);
        Assert.Equal("物品仍在冷却，剩余 2 回合。", second.Message);
    }

    [Fact]
    public void UseItem_CannotBypassTargetItemCooldownWithOnlyAllyItemTrait()
    {
        var talent = new TalentDefinition
        {
            Id = "ally_item",
            Name = "ally_item",
            Affixes = [new TraitAffix(TraitId.CanUseItemOnAlly)],
        };
        var healer = CreateUnit("healer", team: 1, new GridPosition(0, 0), talents: [talent]);
        var target = CreateUnit("target", team: 1, new GridPosition(1, 0), maxMp: 20, mp: 5);
        target.AddItemCooldown(2);
        healer.ActionGauge = 100;
        var item = new NormalItemDefinition
        {
            Id = "mp_pill",
            Name = "mp_pill",
            Type = ItemType.Consumable,
            Cooldown = 1,
            UseEffects = [new AddMpItemUseEffectDefinition(1)],
        };
        var state = new BattleState(new BattleGrid(4, 4), [healer, target]);
        var engine = new BattleEngine();
        engine.BeginAction(state, healer.Id);

        var result = engine.UseItem(state, healer.Id, item, target.Id);

        Assert.False(result.Success);
        Assert.Equal("物品仍在冷却，剩余 2 回合。", result.Message);
        Assert.Equal(2, target.ItemCooldown);
    }

    [Fact]
    public void UseItem_CanBypassTargetItemCooldownWithIgnoreItemCooldownTrait()
    {
        var talent = new TalentDefinition
        {
            Id = "ignore_item_cd",
            Name = "ignore_item_cd",
            Affixes = [new TraitAffix(TraitId.IgnoreItemCooldown)],
        };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), talents: [talent], maxMp: 20, mp: 5);
        hero.AddItemCooldown(2);
        hero.ActionGauge = 100;
        var item = new NormalItemDefinition
        {
            Id = "mp_pill",
            Name = "mp_pill",
            Type = ItemType.Consumable,
            Cooldown = 1,
            UseEffects = [new AddMpItemUseEffectDefinition(1)],
        };
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.UseItem(state, hero.Id, item, hero.Id);

        Assert.True(result.Success);
        Assert.Equal(3, hero.ItemCooldown);
    }

    [Fact]
    public void AdvanceUntilNextAction_ReducesItemCooldownEveryTimelineRound()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), actionSpeed: 1);
        hero.AddItemCooldown(2);
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();

        Assert.Throws<InvalidOperationException>(() => engine.AdvanceUntilNextAction(state, maxTicks: 50));

        Assert.Equal(1, hero.ItemCooldown);
    }

    [Fact]
    public void UseItem_AppliesBuffWithConfiguredLevelAndDuration()
    {
        var drunk = new BuffDefinition { Id = "醉酒", Name = "醉酒", IsDebuff = false };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        hero.ActionGauge = 100;
        var item = new NormalItemDefinition
        {
            Id = "wine",
            Name = "wine",
            Type = ItemType.Consumable,
            UseEffects = [new AddBuffItemUseEffectDefinition("醉酒", Level: 0, Duration: 3)],
        };
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine(buffResolver: id => id == drunk.Id ? drunk : throw new KeyNotFoundException(id));
        engine.BeginAction(state, hero.Id);

        var result = engine.UseItem(state, hero.Id, item, hero.Id);

        Assert.True(result.Success);
        var buff = Assert.Single(hero.Buffs);
        Assert.Equal("醉酒", buff.Definition.Id);
        Assert.Equal(0, buff.Level);
        Assert.Equal(3, buff.RemainingTurns);
    }

    [Fact]
    public void UseItem_RejectsFullResourceTargetWithoutCommittingAction()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxMp: 20, mp: 20);
        hero.ActionGauge = 100;
        var item = new NormalItemDefinition
        {
            Id = "mp_pill",
            Name = "mp_pill",
            Type = ItemType.Consumable,
            Cooldown = 2,
            UseEffects = [new AddMpItemUseEffectDefinition(10)],
        };
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.UseItem(state, hero.Id, item, hero.Id);

        Assert.False(result.Success);
        Assert.Equal("目标内力已满。", result.Message);
        Assert.NotNull(state.CurrentAction);
        Assert.Equal(0, hero.ItemCooldown);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.ItemUsed);
    }

    [Fact]
    public void UseItem_RejectsUnmetRequirementsBeforeApplyingEffects()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxMp: 20, mp: 5);
        hero.ActionGauge = 100;
        var item = new NormalItemDefinition
        {
            Id = "advanced_pill",
            Name = "advanced_pill",
            Type = ItemType.Consumable,
            Requirements = [new StatItemRequirementDefinition(StatType.Bili, 9999)],
            UseEffects = [new AddMpItemUseEffectDefinition(10)],
        };
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.UseItem(state, hero.Id, item, hero.Id);

        Assert.False(result.Success);
        Assert.Contains("9999", result.Message, StringComparison.Ordinal);
        Assert.Equal(5, hero.Mp);
        Assert.NotNull(state.CurrentAction);
    }

    [Fact]
    public void UseItem_DetoxifyRemovesPoisonBuff()
    {
        var poison = new BuffDefinition { Id = "中毒", Name = "中毒", IsDebuff = true };
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        hero.ApplyBuff(new BattleBuffInstance(poison, level: 2, remainingTurns: 3, hero.Id, appliedAtActionSerial: 0));
        hero.ActionGauge = 100;
        var item = new NormalItemDefinition
        {
            Id = "antidote",
            Name = "antidote",
            Type = ItemType.Consumable,
            UseEffects = [new DetoxifyItemUseEffectDefinition()],
        };
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.UseItem(state, hero.Id, item, hero.Id);

        Assert.True(result.Success);
        Assert.Empty(hero.Buffs);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BuffRemoved &&
            battleEvent.Detail == "detoxify:中毒");
    }

    [Fact]
    public void UseItem_RejectsMixedUnsupportedEffectsAtomically()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxMp: 20, mp: 5);
        hero.ActionGauge = 100;
        var item = new NormalItemDefinition
        {
            Id = "invalid_mixed_item",
            Name = "invalid_mixed_item",
            Type = ItemType.Consumable,
            UseEffects =
            [
                new AddMpItemUseEffectDefinition(10),
                new AddMaxHpItemUseEffectDefinition(10),
            ],
        };
        var state = new BattleState(new BattleGrid(4, 4), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.UseItem(state, hero.Id, item, hero.Id);

        Assert.False(result.Success);
        Assert.Equal(5, hero.Mp);
        Assert.NotNull(state.CurrentAction);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.ItemUsed);
    }

    private static (
        int TargetHp,
        IReadOnlyList<BattleEvent> Events,
        IReadOnlyList<BattleCommandTraceEntry> Commands) ExecuteSeededStrike(int seed)
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "seeded_strike",
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var attacker = CreateUnit(
            "attacker",
            team: 1,
            new GridPosition(0, 0),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
                [StatType.Fuyuan] = 200,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var target = CreateUnit("target", team: 2, new GridPosition(1, 0), maxHp: 2000);
        attacker.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(4, 4), [attacker, target], randomSeed: seed);
        var engine = new BattleEngine();
        engine.BeginAction(state, attacker.Id);

        var result = engine.CastSkill(
            state,
            attacker.Id,
            attacker.Character.GetExternalSkills().Single(),
            target.Position);

        Assert.True(result.Success);
        return (target.Hp, state.Events.ToArray(), state.CommandTrace.ToArray());
    }

    private static HookAffix CreateInternalInjuryCostHook() =>
        new()
        {
            Timing = HookTiming.BeforeSkillCost,
            Effects =
            [
                new ModifyMpCostBattleHookEffectDefinition(ModifierOp.Increase, DeltaPerBuffLevel: 0.1d),
            ],
        };

    private static IReadOnlyList<BattleReactionDefinition> CreateCounterReactionDefinitions() =>
    [
        new BattleReactionDefinition
        {
            Id = "counter",
            Name = "Counter",
            Timing = BattleReactionTimings.AfterDamageTaken,
            MaxDistance = 1,
            Effects =
            [
                new DamageBattleEffectDefinition(new TargetBattleTargetSelectorDefinition(), 40),
            ],
        },
    ];

    private static IReadOnlyList<BattleChainRuleDefinition> CreateComboChainDefinitions() =>
    [
        new BattleChainRuleDefinition
        {
            Id = "double_strike",
            Kind = BattleChainKinds.Combo,
            Timing = BattleChainTimings.AfterSkillHit,
            Chance = 100,
            MaxTriggersPerBattle = 1,
            MaxTriggersPerAction = 1,
            Actor = new SourceBattleChainActorSelectorDefinition(),
            Target = new TriggerTargetBattleChainTargetSelectorDefinition(),
            SkillHit = new BattleChainSkillHitDefinition
            {
                DamageMultiplier = 0.5d,
                TriggerNestedChains = false,
            },
            Conditions =
            [
                new DamagePositiveBattleChainConditionDefinition(),
            ],
        },
    ];

    private static IReadOnlyList<BattleChainRuleDefinition> CreateCoAttackChainDefinitions() =>
    [
        new BattleChainRuleDefinition
        {
            Id = "nearby_co_attack",
            Kind = BattleChainKinds.CoAttack,
            Timing = BattleChainTimings.AfterSkillHit,
            Chance = 100,
            MaxTriggersPerBattle = 1,
            MaxTriggersPerAction = 1,
            Actor = new NearbyAlliesOfSourceBattleChainActorSelectorDefinition(Radius: 2),
            Target = new TriggerTargetBattleChainTargetSelectorDefinition(),
            SkillHit = new BattleChainSkillHitDefinition
            {
                SkillId = "ally_strike",
                DamageMultiplier = 1d,
                TriggerNestedChains = false,
            },
            Conditions =
            [
                new DamagePositiveBattleChainConditionDefinition(),
            ],
        },
    ];

    private static IReadOnlyList<BattleChainRuleDefinition> CreateResourceConsumingCoAttackChainDefinitions() =>
    [
        new BattleChainRuleDefinition
        {
            Id = "resource_co_attack",
            Kind = BattleChainKinds.CoAttack,
            Timing = BattleChainTimings.AfterSkillHit,
            Chance = 100,
            MaxTriggersPerBattle = 1,
            MaxTriggersPerAction = 1,
            Actor = new NearbyAlliesOfSourceBattleChainActorSelectorDefinition(Radius: 2),
            Target = new TriggerTargetBattleChainTargetSelectorDefinition(),
            SkillHit = new BattleChainSkillHitDefinition
            {
                SkillId = "ally_strike",
                DamageMultiplier = 1d,
                TriggerNestedChains = false,
                RequireSkillAvailable = true,
                ConsumeResources = true,
                ApplyCooldown = true,
            },
            Conditions =
            [
                new DamagePositiveBattleChainConditionDefinition(),
            ],
        },
    ];

    private static void AssertCommandTraceEqual(BattleCommandTraceEntry expected, BattleCommandTraceEntry actual)
    {
        Assert.Equal(expected.Index, actual.Index);
        Assert.Equal(expected.Tick, actual.Tick);
        Assert.Equal(expected.ActionSerial, actual.ActionSerial);
        Assert.Equal(expected.Kind, actual.Kind);
        Assert.Equal(expected.UnitId, actual.UnitId);
        Assert.Equal(expected.SourcePosition, actual.SourcePosition);
        Assert.Equal(expected.TargetPosition, actual.TargetPosition);
        Assert.Equal(expected.TargetUnitId, actual.TargetUnitId);
        Assert.Equal(expected.SkillId, actual.SkillId);
        Assert.Equal(expected.ResolvedSkillId, actual.ResolvedSkillId);
        Assert.Equal(expected.ItemId, actual.ItemId);
        Assert.Equal(expected.Path, actual.Path);
        Assert.Equal(expected.EventStartIndex, actual.EventStartIndex);
        Assert.Equal(expected.EventCount, actual.EventCount);
        Assert.Equal(expected.ReactionId, actual.ReactionId);
        Assert.Equal(expected.BattleObjectId, actual.BattleObjectId);
    }

    private static HookAffix CreatePoisonMasteryHook() =>
        new()
        {
            Timing = HookTiming.BeforeBuffApplied,
            Conditions =
            [
                new ContextBuffIdBattleHookConditionDefinition("中毒"),
            ],
            Effects =
            [
                new StrengthenContextBuffBattleHookEffectDefinition(LevelDelta: 3, TurnDelta: 2),
            ],
        };

    private static HookAffix CreatePuzhaoHook() =>
        new()
        {
            Timing = HookTiming.BeforeActionStart,
            Conditions =
            [
                new ChanceBattleHookConditionDefinition(0.4d),
            ],
            Effects =
            [
                new ApplyBuffBattleEffectDefinition(
                    new NearbyAlliesBattleTargetSelectorDefinition(Radius: 2, IncludeSelf: true),
                    "恢复",
                    Level: 2,
                    Duration: 3),
            ],
        };

    private static HookAffix CreateQiankunShiftHook() =>
        new()
        {
            Timing = HookTiming.OnDamageTaken,
            Conditions =
            [
                new DamagePositiveBattleHookConditionDefinition(),
                new ChanceBattleHookConditionDefinition(0.5d),
            ],
            Effects =
            [
                new ModifyDamageBattleHookEffectDefinition(ModifierOp.Increase, Delta: -0.5d),
            ],
        };

    private static HookAffix CreateBeforeHitCancelHook(bool suppressHitEffects = true) =>
        new()
        {
            Timing = HookTiming.BeforeHitResolved,
            Conditions =
            [
                new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Target),
            ],
            Effects =
            [
                new CancelHitBattleHookEffectDefinition(suppressHitEffects),
            ],
        };

    private static HookAffix CreateSetHitSuccessWhenMissHook() =>
        new()
        {
            Timing = HookTiming.BeforeHitResolved,
            Conditions =
            [
                new ContextHitStateBattleHookConditionDefinition(BattleHitState.Miss),
            ],
            Effects =
            [
                new SetHitSuccessBattleHookEffectDefinition(),
            ],
        };

    private static HookAffix CreateSourceFumbleHook() =>
        new()
        {
            Timing = HookTiming.BeforeHitResolved,
            Conditions =
            [
                new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Source),
                new ChanceBattleHookConditionDefinition(1d),
            ],
            Effects =
            [
                new CancelHitBattleHookEffectDefinition(),
            ],
        };

    private static HookAffix CreateFemaleOrEunuchMissHook() =>
        new()
        {
            Timing = HookTiming.BeforeHitResolved,
            Conditions =
            [
                new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Target),
                new ContextUnitRelationBattleHookConditionDefinition(BattleHookContextUnitRole.Source, BattleHookRelation.Enemy),
                new ContextUnitGenderBattleHookConditionDefinition(BattleHookContextUnitRole.Source, [CharacterGender.Female, CharacterGender.Eunuch]),
            ],
            Effects =
            [
                new CancelHitBattleHookEffectDefinition(),
            ],
        };

    private static HookAffix CreateOnHitConfirmedTargetStunHook(BuffDefinition stun) =>
        new()
        {
            Timing = HookTiming.OnHitConfirmed,
            Conditions =
            [
                new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Source),
                new ContextUnitGenderBattleHookConditionDefinition(BattleHookContextUnitRole.Target, [CharacterGender.Female, CharacterGender.Eunuch]),
                new ChanceBattleHookConditionDefinition(1d),
            ],
            Effects =
            [
                new ApplyBuffBattleEffectDefinition(
                    new TargetBattleTargetSelectorDefinition(),
                    stun.Id,
                    Level: 0,
                    Duration: 2,
                    Chance: 100),
            ],
        };

    private static TalentDefinition CreateIshirenTalent() =>
        new()
        {
            Id = "异世人",
            Name = "异世人",
            Affixes =
            [
                CreateIshirenSourceHook(maxInclusive: 0.2d),
                CreateIshirenSourceHook(minExclusive: 0.2d, maxInclusive: 0.5d, requiredTalentId: "草头百姓"),
                CreateIshirenTargetHook(maxInclusive: 0.2d),
                CreateIshirenTargetHook(minExclusive: 0.2d, maxInclusive: 0.5d, requiredTalentId: "草头百姓"),
            ],
        };

    private static TalentDefinition CreateDamageContextTalent(string id, HookAffix hook) =>
        new()
        {
            Id = id,
            Name = id,
            Affixes = [hook],
        };

    private static HookAffix CreateJingangDamageContextHook() =>
        new()
        {
            Timing = HookTiming.BeforeDamageCalculation,
            Effects =
            [
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.TargetDefence,
                    ModifierOp.More,
                    1.2d),
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.TargetDefence,
                    ModifierOp.PostAdd,
                    0d,
                    DeltaPerUnitLevel: 10d),
            ],
        };

    private static HookAffix CreateTargetOnlyJingangDamageContextHook() =>
        CreateTargetOnly(CreateJingangDamageContextHook());

    private static HookAffix CreateInternalSkillDefenceMultiplierHook(string internalSkillId, double multiplier) =>
        new()
        {
            Timing = HookTiming.BeforeDamageCalculation,
            Conditions =
            [
                new ContextUnitEquippedInternalSkillBattleHookConditionDefinition([internalSkillId]),
            ],
            Effects =
            [
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.TargetDefence,
                    ModifierOp.More,
                    multiplier),
            ],
        };

    private static HookAffix CreateFinalDamageMultiplierHook(double multiplier) =>
        new()
        {
            Timing = HookTiming.BeforeDamageCalculation,
            Effects =
            [
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.FinalDamage,
                    ModifierOp.More,
                    multiplier),
            ],
        };

    private static HookAffix CreateTargetOnlyFinalDamageMultiplierHook(double multiplier) =>
        CreateTargetOnly(CreateFinalDamageMultiplierHook(multiplier));

    private static HookAffix CreateTargetOnly(HookAffix hook) =>
        hook with
        {
            Conditions = hook.Conditions.Prepend(new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Target)).ToList(),
        };

    private static HookAffix CreateSourceInternalSkillAttackMultiplierHook(string internalSkillId, double multiplier) =>
        new()
        {
            Timing = HookTiming.BeforeDamageCalculation,
            Conditions =
            [
                new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Source),
                new ContextUnitEquippedInternalSkillBattleHookConditionDefinition([internalSkillId]),
            ],
            Effects =
            [
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.SourceAttack,
                    ModifierOp.More,
                    multiplier),
            ],
        };

    private static HookAffix CreateSourceSkillNameAttackAndCritHook(
        string skillNameFragment,
        double attackMultiplier,
        double criticalChanceDelta) =>
        new()
        {
            Timing = HookTiming.BeforeDamageCalculation,
            Conditions =
            [
                new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Source),
                new ContextSkillNameContainsBattleHookConditionDefinition([skillNameFragment]),
            ],
            Effects =
            [
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.SourceAttack,
                    ModifierOp.More,
                    attackMultiplier),
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.CriticalChance,
                    ModifierOp.Add,
                    criticalChanceDelta),
            ],
        };

    private static HookAffix CreateSourceSkillWeaponTypeSpeechHook(WeaponType weaponType, string line) =>
        new()
        {
            Timing = HookTiming.BeforeSkillCast,
            Conditions =
            [
                new ContextSkillWeaponTypeBattleHookConditionDefinition([weaponType]),
            ],
            Speech = new BattleSpeechDefinition
            {
                Lines = [line], Chance= 0.1d
            }
        };

    private static HookAffix CreateAfterSkillCastWeaponTypeSpeechHook(WeaponType weaponType, string line) =>
        CreateSourceSkillWeaponTypeSpeechHook(weaponType, line) with
        {
            Timing = HookTiming.AfterSkillCast,
        };

    private static HookAffix CreateSourceAttackHighMultiplierHook(double multiplier) =>
        new()
        {
            Timing = HookTiming.BeforeDamageCalculation,
            Conditions =
            [
                new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Source),
            ],
            Effects =
            [
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.SourceAttackHigh,
                    ModifierOp.More,
                    multiplier),
            ],
        };

    private static HookAffix CreateSourceAttackMultiplierHook(double multiplier) =>
        new()
        {
            Timing = HookTiming.BeforeDamageCalculation,
            Conditions =
            [
                new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Source),
            ],
            Effects =
            [
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.SourceAttack,
                    ModifierOp.More,
                    multiplier),
            ],
        };

    private static HookAffix CreateIshirenSourceHook(
        double? minExclusive = null,
        double? maxInclusive = null,
        string? requiredTalentId = null)
    {
        var conditions = new List<BattleHookConditionDefinition>
        {
            new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Source),
            new ContextUnitHpRatioBattleHookConditionDefinition(minExclusive, maxInclusive),
        };
        if (!string.IsNullOrWhiteSpace(requiredTalentId))
        {
            conditions.Add(new ContextUnitEffectiveTalentBattleHookConditionDefinition([requiredTalentId]));
        }

        return new HookAffix
        {
            Timing = HookTiming.BeforeDamageCalculation,
            Conditions = conditions,
            Effects =
            [
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.SourceAttack,
                    ModifierOp.More,
                    2d),
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.CriticalChance,
                    ModifierOp.More,
                    2d),
            ],
        };
    }

    private static HookAffix CreateIshirenTargetHook(
        double? minExclusive = null,
        double? maxInclusive = null,
        string? requiredTalentId = null)
    {
        var conditions = new List<BattleHookConditionDefinition>
        {
            new ContextUnitRoleBattleHookConditionDefinition(BattleHookContextUnitRole.Target),
            new ContextUnitHpRatioBattleHookConditionDefinition(minExclusive, maxInclusive),
        };
        if (!string.IsNullOrWhiteSpace(requiredTalentId))
        {
            conditions.Add(new ContextUnitEffectiveTalentBattleHookConditionDefinition([requiredTalentId]));
        }

        return new HookAffix
        {
            Timing = HookTiming.BeforeDamageCalculation,
            Conditions = conditions,
            Effects =
            [
                new ModifyDamageContextBattleHookEffectDefinition(
                    BattleDamageContextField.TargetDefence,
                    ModifierOp.More,
                    1.5d),
            ],
        };
    }

    // ---- 本批新增回归：移动撤销不可逆效果 / 行动开始致死 / 预览与执行共享合法性 ----

    [Fact]
    public void RollbackMove_FailsAfterMoveAppliedBattlefieldTriggerEffects()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxHp: 100, hp: 40, rage: 0, movePower: 3);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3));
        var spring = new BattleFieldTrigger(
            "spring",
            "Spring",
            BattleFieldTriggerTimings.OnEnter,
            new GridPosition(1, 0),
            singleUse: true,
            effects:
            [
                new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 20),
                new AddRageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 1),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [spring]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var move = engine.MoveTo(state, hero.Id, new GridPosition(1, 0));
        Assert.True(move.Success);
        Assert.Equal(60, hero.Hp);
        Assert.Equal(1, hero.Rage);
        Assert.True(spring.IsConsumed);
        var eventCountAfterMove = state.Events.Count;

        var rollback = engine.RollbackMove(state, hero.Id);

        Assert.False(rollback.Success);
        Assert.Contains("rolled back", rollback.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new GridPosition(1, 0), hero.Position);
        Assert.Equal(60, hero.Hp);
        Assert.Equal(1, hero.Rage);
        Assert.True(spring.IsConsumed);
        Assert.Equal(eventCountAfterMove, state.Events.Count);
    }

    [Fact]
    public void RollbackMove_StillSucceeds_WhenMoveTriggeredNoEffects()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        hero.ActionGauge = 100;
        var spring = new BattleFieldTrigger(
            "spring",
            "Spring",
            BattleFieldTriggerTimings.OnEnter,
            new GridPosition(3, 3),
            singleUse: true,
            effects:
            [
                new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 20),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero], triggers: [spring]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var move = engine.MoveTo(state, hero.Id, new GridPosition(1, 0));
        Assert.True(move.Success);

        var rollback = engine.RollbackMove(state, hero.Id);
        Assert.True(rollback.Success);
        Assert.Equal(new GridPosition(0, 0), hero.Position);
        Assert.Equal(3, state.CurrentAction!.RemainingMovePower);
        Assert.False(state.CurrentAction.HasMoved);
        Assert.False(spring.IsConsumed);
    }

    [Fact]
    public void ActionStartTriggerDeath_CollapsesActionAndTimelineContinuesWithAliveUnit()
    {
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            hp: 100,
            stats: new Dictionary<StatType, int> { [StatType.Speed] = 200 });
        hero.ActionGauge = 100;
        var ally = CreateUnit(
            "ally",
            team: 1,
            new GridPosition(0, 1),
            stats: new Dictionary<StatType, int> { [StatType.Speed] = 100 });
        var enemy = CreateUnit(
            "enemy",
            team: 2,
            new GridPosition(1, 1),
            stats: new Dictionary<StatType, int> { [StatType.Speed] = 50 });
        var mine = new BattleFieldTrigger(
            "mine",
            "Mine",
            BattleFieldTriggerTimings.ActionStart,
            new GridPosition(0, 0),
            singleUse: false,
            effects:
            [
                new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 200),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero, ally, enemy], triggers: [mine]);
        var engine = new BattleEngine();

        var acting = engine.AdvanceUntilNextAction(state);

        // 行动开始触发器杀死当选的 hero：行动被收束（事件照记），时间轴不落在死者上，
        // 直接继续推进到下一个存活单位。
        Assert.Equal(ally.Id, acting.Id);
        Assert.False(hero.IsAlive);
        Assert.True(ally.IsAlive);
        Assert.Equal(ally.Id, state.CurrentAction!.ActingUnitId);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ActionStarted && battleEvent.UnitId == hero.Id);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.UnitDefeated && battleEvent.UnitId == hero.Id);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ActionEnded && battleEvent.UnitId == hero.Id);

        var move = engine.MoveTo(state, hero.Id, new GridPosition(1, 0));
        Assert.False(move.Success);
        Assert.False(string.IsNullOrWhiteSpace(move.Message));

        var rollback = engine.RollbackMove(state, hero.Id);
        Assert.False(rollback.Success);

        // 队友/对手仍在：战斗继续，时间轴健康运行。
        engine.EndAction(state, ally.Id);
        var next = engine.AdvanceUntilNextAction(state);
        Assert.NotEqual(hero.Id, next.Id);
        Assert.True(next.IsAlive);
    }

    [Fact]
    public void ActionStartTriggerDeath_WipingPlayerTeam_EndsBattle()
    {
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            hp: 100,
            stats: new Dictionary<StatType, int> { [StatType.Speed] = 200 });
        hero.ActionGauge = 100;
        var enemy = CreateUnit(
            "enemy",
            team: 2,
            new GridPosition(1, 1),
            stats: new Dictionary<StatType, int> { [StatType.Speed] = 50 });
        var mine = new BattleFieldTrigger(
            "mine",
            "Mine",
            BattleFieldTriggerTimings.ActionStart,
            new GridPosition(0, 0),
            singleUse: false,
            effects:
            [
                new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 200),
            ]);
        var state = new BattleState(
            new BattleGrid(5, 5),
            [hero, enemy],
            triggers: [mine],
            completion: new BattleCompletionDefinition
            {
                LoseConditions =
                [
                    new BattleCompletionConditionDefinition
                    {
                        Kind = BattleCompletionConditionKinds.PlayerTeamDefeated,
                    },
                ],
            });
        var engine = new BattleEngine();

        var acting = engine.AdvanceUntilNextAction(state);

        Assert.Equal(hero.Id, acting.Id);
        Assert.False(hero.IsAlive);
        Assert.Null(state.CurrentAction);
        Assert.True(state.IsEnded);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, state.Outcome);
    }

    [Fact]
    public void DefeatedActingUnit_IsRejectedForMoveRollbackCastRestAndEndAction()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 0,
            rageCost: 0,
            cooldown: 0,
            powerBase: 50,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 4);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 1), maxHp: 500);
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);
        hero.TakeDamage(hero.Hp);
        Assert.False(hero.IsAlive);
        Assert.NotNull(state.CurrentAction);

        var move = engine.MoveTo(state, hero.Id, new GridPosition(1, 0));
        Assert.False(move.Success);
        Assert.Contains("defeated", move.Message, StringComparison.OrdinalIgnoreCase);

        var rollback = engine.RollbackMove(state, hero.Id);
        Assert.False(rollback.Success);
        Assert.Contains("defeated", rollback.Message, StringComparison.OrdinalIgnoreCase);

        var skill = hero.Character.GetExternalSkills().Single();
        var cast = engine.CastSkill(state, hero.Id, skill, enemy.Position);
        Assert.False(cast.Success);
        Assert.Contains("defeated", cast.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(500, enemy.Hp);

        var rest = engine.Rest(state, hero.Id);
        Assert.False(rest.Success);

        var end = engine.EndAction(state, hero.Id);
        Assert.False(end.Success);
        Assert.NotNull(state.CurrentAction);
    }

    [Fact]
    public void MoveTo_StopsRemainingStepTriggersAndCollapsesAction_WhenActorDiesMidPath()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxHp: 100, hp: 100, movePower: 3);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(4, 4));
        var lethalMine = new BattleFieldTrigger(
            "lethal_mine",
            "Lethal Mine",
            BattleFieldTriggerTimings.OnEnter,
            new GridPosition(1, 0),
            singleUse: false,
            effects:
            [
                new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 500),
            ]);
        var spring = new BattleFieldTrigger(
            "spring",
            "Spring",
            BattleFieldTriggerTimings.OnEnter,
            new GridPosition(2, 0),
            singleUse: true,
            effects:
            [
                new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 20),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [lethalMine, spring]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var move = engine.MoveTo(state, hero.Id, new GridPosition(2, 0));

        Assert.True(move.Success);
        Assert.False(hero.IsAlive);
        Assert.Null(state.CurrentAction);
        Assert.False(spring.IsConsumed);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.Healed);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.UnitDefeated && battleEvent.UnitId == hero.Id);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ActionEnded && battleEvent.UnitId == hero.Id);
    }

    [Fact]
    public void GetReachableMovementOptions_ReturnsEmpty_ForDefeatedUnit()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), movePower: 3);
        hero.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(5, 5), [hero]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);
        hero.TakeDamage(hero.Hp);
        Assert.False(hero.IsAlive);

        var options = engine.GetReachableMovementOptions(state, hero.Id);

        Assert.Empty(options);
    }

    // ---- 本批新增回归（审查残留 1/2/3）：施法中死亡中止、死亡治疗守卫、交互致死收束 ----

    /// <summary>构造"hero 低血量 + e1 带必发反伤反应"的施法反杀场景（shipped smoke_counter 同型管线）。</summary>
    private static (BattleState State, BattleEngine Engine, BattleUnit Hero, BattleUnit E1, BattleUnit E2)
        CreateCastCounterDeathScene(BattleFieldTrigger? extraTrigger = null)
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 0,
            rageCost: 0,
            cooldown: 0,
            powerBase: 10,
            impactType: SkillImpactType.Square,
            impactSize: 2,
            castSize: 4);
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            hp: 60,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        hero.ActionGauge = 100;
        var e1 = CreateUnit("e1", team: 2, new GridPosition(2, 0), maxHp: 2000);
        var e2 = CreateUnit("e2", team: 2, new GridPosition(3, 0), maxHp: 2000);
        var counter = new BattleReactionDefinition
        {
            Id = "counter",
            Name = "Counter",
            Timing = BattleReactionTimings.AfterDamageTaken,
            Chance = 100,
            MaxTriggersPerBattle = 1,
            Effects =
            [
                new DamageBattleEffectDefinition(new TargetBattleTargetSelectorDefinition(), 250),
            ],
        };
        e1.SelectReaction(counter.Id);
        var triggers = extraTrigger is null ? [] : new[] { extraTrigger };
        var state = new BattleState(new BattleGrid(5, 5), [hero, e1, e2], triggers: triggers);
        var engine = new BattleEngine(reactions: [counter]);
        return (state, engine, hero, e1, e2);
    }

    [Fact]
    public void CastSkill_StopsRemainingTargets_WhenCasterDiesFromReaction()
    {
        var (state, engine, hero, e1, e2) = CreateCastCounterDeathScene();
        engine.BeginAction(state, hero.Id);
        var skill = hero.Character.GetExternalSkills().Single();

        var result = engine.CastSkill(state, hero.Id, skill, new GridPosition(2, 0));

        // e1 受击后反应反杀 hero；死者不得继续命中剩余目标 e2。
        Assert.True(result.Success);
        Assert.False(hero.IsAlive);
        Assert.True(e1.Hp < e1.MaxHp);
        Assert.Equal(e2.MaxHp, e2.Hp);
        Assert.DoesNotContain(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.Damaged && battleEvent.UnitId == e2.Id);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.UnitDefeated && battleEvent.UnitId == hero.Id);
        Assert.Null(state.CurrentAction);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(BattleCommandKinds.CastSkill, command.Kind);
    }

    [Fact]
    public void CastSkill_DoesNotReviveDefeatedCaster_ViaActionEndHealTrigger()
    {
        var healTrigger = new BattleFieldTrigger(
            "recovery_zone",
            "Recovery Zone",
            BattleFieldTriggerTimings.ActionEnd,
            new GridPosition(0, 0),
            singleUse: false,
            effects:
            [
                new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 250),
            ]);
        var (state, engine, hero, e1, e2) = CreateCastCounterDeathScene(healTrigger);
        engine.BeginAction(state, hero.Id);
        var skill = hero.Character.GetExternalSkills().Single();

        engine.CastSkill(state, hero.Id, skill, new GridPosition(2, 0));

        // 死亡不可逆：行动结束治疗触发器不得复活死者（死者也不得执行 ActionEnd 阶段）。
        Assert.False(hero.IsAlive);
        Assert.Equal(0, hero.Hp);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.Healed);
        Assert.Null(state.CurrentAction);
        _ = e2;
        _ = e1;
    }

    [Fact]
    public void Rest_DoesNotReviveDefeatedActor_AfterBeforeRestHookKill()
    {
        var lethalTalent = new TalentDefinition
        {
            Id = "rest_backlash",
            Name = "rest_backlash",
            Affixes =
            [
                new HookAffix
                {
                    Timing = HookTiming.BeforeRest,
                    Effects =
                    [
                        new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 500),
                    ],
                },
            ],
        };
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            hp: 60,
            talents: [lethalTalent]);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3));
        var healTrigger = new BattleFieldTrigger(
            "recovery_zone",
            "Recovery Zone",
            BattleFieldTriggerTimings.ActionEnd,
            new GridPosition(0, 0),
            singleUse: false,
            effects:
            [
                new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 250),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [healTrigger]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.Rest(state, hero.Id);

        // Rest 前钩子杀死行动者后，休息治疗与 ActionEnd 治疗触发器都不得复活死者。
        Assert.True(result.Success);
        Assert.False(hero.IsAlive);
        Assert.Equal(0, hero.Hp);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.Healed);
    }

    [Fact]
    public void InteractBattleObject_CollapsesAction_WhenObjectEffectDefeatsActor()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0));
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3));
        var lethalShrine = new BattleObject(
            "lethal_shrine",
            "Lethal Shrine",
            new GridPosition(0, 1),
            interactable: true,
            interactionRange: 1,
            consumeMainAction: false,
            singleUse: true,
            effects:
            [
                new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 999),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], objects: [lethalShrine]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.InteractBattleObject(state, hero.Id, lethalShrine.Id);

        // 对象效果致死且不消耗主行动：行动必须被收束，CurrentAction 不得永久卡在死者上。
        Assert.True(result.Success);
        Assert.False(hero.IsAlive);
        Assert.True(lethalShrine.IsConsumed);
        Assert.Null(state.CurrentAction);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.UnitDefeated && battleEvent.UnitId == hero.Id);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ActionEnded && battleEvent.UnitId == hero.Id);
        Assert.False(state.IsEnded);

        var end = engine.EndAction(state, hero.Id);
        Assert.False(end.Success);
    }

    // ---- 本批新增回归（审查后续收口①）：UseItem/Rest 行动内死亡不再进入 ActionEnd 阶段 ----

    private static TalentDefinition CreateLethalHookTalent(string id, HookTiming timing) => new()
    {
        Id = id,
        Name = id,
        Affixes =
        [
            new HookAffix
            {
                Timing = timing,
                Effects =
                [
                    new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 500),
                ],
            },
        ],
    };

    private static BattleFieldTrigger CreateActionEndHealTrigger(GridPosition position) => new(
        "recovery_zone",
        "Recovery Zone",
        BattleFieldTriggerTimings.ActionEnd,
        position,
        singleUse: true,
        effects:
        [
            new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 250),
        ]);

    [Fact]
    public void Rest_PrePhaseDeath_SkipsRestAndDoesNotConsumeActionEndTriggers()
    {
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            hp: 60,
            talents: [CreateLethalHookTalent("rest_backlash", HookTiming.BeforeRest)]);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3));
        var healTrigger = CreateActionEndHealTrigger(new GridPosition(0, 0));
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [healTrigger]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.Rest(state, hero.Id);

        // 行动前钩子致死：休息整体不再执行（无 Rested/Healed），行动收束，ActionEnd 触发器
        // 不被死者无效果消耗（trigger.Consume 对齐）。
        Assert.True(result.Success);
        Assert.False(hero.IsAlive);
        Assert.Equal(0, hero.Hp);
        Assert.False(healTrigger.IsConsumed);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.Rested);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.Healed);
        Assert.Null(state.CurrentAction);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(BattleCommandKinds.Rest, command.Kind);
    }

    [Fact]
    public void Rest_AfterRestHookDeath_CollapsesInsteadOfRunningActionEndPhase()
    {
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            hp: 60,
            talents: [CreateLethalHookTalent("rest_backlash", HookTiming.AfterRest)]);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3));
        var healTrigger = CreateActionEndHealTrigger(new GridPosition(0, 0));
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [healTrigger]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);

        var result = engine.Rest(state, hero.Id);

        // 休息已真实执行（Rested 在案），AfterRest 钩子致死：收束行动而不是让死者进入
        // ActionEnd 阶段消耗触发器。
        Assert.True(result.Success);
        Assert.False(hero.IsAlive);
        Assert.Contains(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.Rested);
        Assert.False(healTrigger.IsConsumed);
        Assert.Null(state.CurrentAction);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(BattleCommandKinds.Rest, command.Kind);
    }

    [Fact]
    public void UseItem_PrePhaseDeath_CollapsesWithoutUsingItem()
    {
        var hero = CreateUnit(
            "hero",
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            hp: 60,
            talents: [CreateLethalHookTalent("item_backlash", HookTiming.BeforeItemUse)]);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3));
        var healTrigger = CreateActionEndHealTrigger(new GridPosition(0, 0));
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [healTrigger]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);
        var item = new NormalItemDefinition
        {
            Id = "hp_pill",
            Name = "hp_pill",
            Type = ItemType.Consumable,
            UseEffects = [new AddHpItemUseEffectDefinition(50)],
        };

        var result = engine.UseItem(state, hero.Id, item, hero.Id);

        // 行动前钩子致死：物品未使用（无 ItemUsed），行动收束且 ActionEnd 触发器不被
        // 死者无效果消耗；结果成功以保持编排层流程继续（物品保留由服务层 ItemUsed
        // 门控保证）。
        Assert.True(result.Success);
        Assert.False(hero.IsAlive);
        Assert.Equal(0, hero.Hp);
        Assert.DoesNotContain(state.Events, battleEvent => battleEvent.Kind == BattleEventKind.ItemUsed);
        Assert.False(healTrigger.IsConsumed);
        Assert.Null(state.CurrentAction);
        var command = Assert.Single(state.CommandTrace);
        Assert.Equal(BattleCommandKinds.UseItem, command.Kind);
    }

    // ---- 本批新增回归（审查后续统一收口）：死者不受怒气/计量条/MP 效果，致死触发器中断同位置后续触发器 ----

    [Fact]
    public void DeadUnit_DoesNotGainRageFromSameTriggerEffectList()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxHp: 100, hp: 60, rage: 0);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3));
        var trap = new BattleFieldTrigger(
            "trap",
            "Trap",
            BattleFieldTriggerTimings.ActionStart,
            new GridPosition(0, 0),
            singleUse: false,
            effects:
            [
                new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 500),
                new AddRageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 2),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [trap]);
        var engine = new BattleEngine();

        engine.BeginAction(state, hero.Id);

        // 同一效果列表内先杀伤后施加怒气：死者不获得怒气（资源效果死亡守卫）。
        Assert.False(hero.IsAlive);
        Assert.Equal(0, hero.Rage);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.UnitDefeated && battleEvent.UnitId == hero.Id);
    }

    [Fact]
    public void DeadUnit_DoesNotGainMpFromSameTriggerEffectList()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxHp: 100, hp: 60, mp: 10);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3));
        var trap = new BattleFieldTrigger(
            "trap",
            "Trap",
            BattleFieldTriggerTimings.ActionStart,
            new GridPosition(0, 0),
            singleUse: false,
            effects:
            [
                new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 500),
                new AddMpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 10),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [trap]);
        var engine = new BattleEngine();

        engine.BeginAction(state, hero.Id);

        // 同一效果列表内先杀伤后施加 MP：死者不获得 MP。
        Assert.False(hero.IsAlive);
        Assert.Equal(10, hero.Mp);
    }

    [Fact]
    public void DeadUnit_DoesNotReceiveActionGaugeFromSkillEffectList()
    {
        var reap = new SpecialSkillDefinition(
            "reap",
            "reap",
            "",
            "",
            0,
            SkillCostDefinition.None,
            new SkillTargetingDefinition(CastSize: 4),
            "",
            "",
            null,
            [],
            Effects:
            [
                new DamageBattleEffectDefinition(new TargetBattleTargetSelectorDefinition(), 500),
                new SetActionGaugeBattleEffectDefinition(new TargetBattleTargetSelectorDefinition(), 50),
            ]);
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero", specialSkills: [reap]);
        var hero = new BattleUnit(
            "hero",
            TestContentFactory.CreateCharacterInstance("hero", heroDefinition),
            team: 1,
            new GridPosition(0, 0),
            maxHp: 100,
            maxMp: 30,
            hp: 100,
            mp: 30);
        hero.ActionGauge = 100;
        var e1 = CreateUnit("e1", team: 2, new GridPosition(2, 0), maxHp: 300);
        var state = new BattleState(new BattleGrid(5, 5), [hero, e1]);
        var engine = new BattleEngine();
        engine.BeginAction(state, hero.Id);
        var skill = hero.Character.GetSpecialSkills().Single();

        var result = engine.CastSkill(state, hero.Id, skill, new GridPosition(2, 0));

        // 技能效果列表内先杀伤后设计量条：死者计量条不变。
        Assert.True(result.Success);
        Assert.True(hero.IsAlive);
        Assert.False(e1.IsAlive);
        Assert.Equal(0, e1.ActionGauge);
    }

    [Fact]
    public void LethalTrigger_StopsSubsequentTriggersAtSamePosition()
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), maxHp: 100, hp: 60);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3));
        var lethalMine = new BattleFieldTrigger(
            "mine",
            "Mine",
            BattleFieldTriggerTimings.ActionStart,
            new GridPosition(0, 0),
            singleUse: true,
            effects:
            [
                new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 500),
            ]);
        var spring = new BattleFieldTrigger(
            "spring",
            "Spring",
            BattleFieldTriggerTimings.ActionStart,
            new GridPosition(0, 0),
            singleUse: true,
            effects:
            [
                new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 250),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [lethalMine, spring]);
        var engine = new BattleEngine();

        engine.BeginAction(state, hero.Id);

        // 致死触发器后同位置后续触发器不再触发/消耗（多触发器循环中断，与 MoveTo 步进中断对齐）。
        Assert.False(hero.IsAlive);
        Assert.True(lethalMine.IsConsumed);
        Assert.False(spring.IsConsumed);
        Assert.DoesNotContain(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.BattleFieldTriggered && battleEvent.Detail == "spring");
        Assert.Null(state.CurrentAction);
    }

    private static BattleUnit CreateUnit(
        string id,
        int team,
        GridPosition position,
        int maxHp = 100,
        int maxMp = 30,
        int? hp = null,
        int? mp = null,
        int rage = 0,
        double? actionSpeed = 10,
        int? movePower = 5,
        IReadOnlyDictionary<StatType, int>? stats = null,
        IReadOnlyList<TalentDefinition>? talents = null,
        IReadOnlyList<InitialExternalSkillEntryDefinition>? externalSkills = null,
        IReadOnlyList<InitialInternalSkillEntryDefinition>? internalSkills = null,
        int level = 1,
        CharacterGender gender = CharacterGender.Neutral)
    {
        var mergedStats = new Dictionary<StatType, int>
        {
            [StatType.MaxHp] = maxHp,
            [StatType.MaxMp] = maxMp,
        };
        if (actionSpeed is not null)
        {
            mergedStats[StatType.Speed] = (int)Math.Round(actionSpeed.Value, MidpointRounding.AwayFromZero);
        }

        if (movePower is not null)
        {
            mergedStats[StatType.Movement] = Math.Max(0, movePower.Value - 2);
        }

        foreach (var (stat, value) in stats ?? new Dictionary<StatType, int>())
        {
            mergedStats[stat] = value;
        }

        var definition = TestContentFactory.CreateCharacterDefinition(
            id,
            stats: mergedStats,
            externalSkills: externalSkills,
            internalSkills: internalSkills,
            talents: talents,
            level: level,
            gender: gender);
        var character = TestContentFactory.CreateCharacterInstance(id, definition);
        return new BattleUnit(
            id,
            character,
            team,
            position,
            maxHp: maxHp,
            maxMp: maxMp,
            hp: hp,
            mp: mp,
            rage: rage);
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
