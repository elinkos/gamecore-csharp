using Game.Application;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Model.Skills;

namespace Game.Tests;

public sealed class BattleServiceTopologyTests
{
    [Fact]
    public void BuildBattleState_UsesBattleFieldTopologyAndGridData()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var battle = new BattleDefinition
        {
            Id = "hex_battle",
            Name = "hex_battle",
            MapId = "test_map",
            Field = new BattleFieldDefinition
            {
                Width = 7,
                Height = 6,
                Topology = BattleGridTopologyIds.HexPointy,
                Blocked = [new GridPosition(6, 5)],
                Movement = new BattleMovementRuleDefinition
                {
                    DefaultMoveCost = 2,
                    EnemyZoneOfControlExtraCost = 3,
                },
                Cells =
                [
                    new BattleFieldCellDefinition
                    {
                        Position = new GridPosition(1, 1),
                        MoveCost = 4,
                        Tags = ["mud"],
                    },
                ],
                Objects =
                [
                    new BattleFieldObjectDefinition
                    {
                        Id = "gate",
                        Name = "Gate",
                        Position = new GridPosition(3, 3),
                        BlocksMovement = true,
                        Interactable = true,
                        InteractionRange = 1,
                        Tags = ["switch"],
                        Effects =
                        [
                            new AddRageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 1),
                        ],
                    },
                ],
                Triggers =
                [
                    new BattleFieldTriggerDefinition
                    {
                        Id = "spring",
                        Name = "Spring",
                        Timing = BattleFieldTriggerTimings.OnEnter,
                        Position = new GridPosition(2, 2),
                        Radius = 1,
                        Team = 1,
                        Tags = ["field"],
                        Effects =
                        [
                            new AddHpBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 5),
                        ],
                    },
                ],
            },
            Participants =
            [
                new BattleParticipantDefinition
                {
                    Position = new GridPosition(1, 1),
                    Team = 1,
                    Facing = 1,
                    PartyIndex = 0,
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            battles: [battle]);
        var state = new GameState();
        var party = new Party();
        party.AddMember(TestContentFactory.CreateCharacterInstance(
            "hero",
            heroDefinition,
            state.EquipmentInstanceFactory));
        state.SetParty(party);
        var session = new GameSession(state, repository);

        var battleState = session.BattleService.BuildBattleState(
            battle,
            selectedCharacterIds: ["hero"]);

        Assert.Equal(7, battleState.Grid.Width);
        Assert.Equal(6, battleState.Grid.Height);
        Assert.Equal(BattleGridTopologyKind.HexPointy, battleState.Grid.Topology.Kind);
        Assert.True(battleState.Grid.IsBlocked(new GridPosition(6, 5)));
        Assert.Equal(2, battleState.Grid.MovementRule.DefaultMoveCost);
        Assert.Equal(3, battleState.Grid.MovementRule.EnemyZoneOfControlExtraCost);
        Assert.Equal(4, battleState.Grid.GetMovementCost(new GridPosition(1, 1)));
        Assert.Contains("mud", battleState.Grid.GetTags(new GridPosition(1, 1)));
        var battleObject = Assert.Single(battleState.Objects);
        Assert.Equal("gate", battleObject.Id);
        Assert.Equal("Gate", battleObject.Name);
        Assert.Equal(new GridPosition(3, 3), battleObject.Position);
        Assert.True(battleObject.BlocksMovement);
        Assert.True(battleObject.Interactable);
        Assert.Contains("switch", battleObject.Tags);
        var effect = Assert.IsType<AddRageBattleEffectDefinition>(Assert.Single(battleObject.Effects));
        Assert.Equal(1, effect.Value);
        var trigger = Assert.Single(battleState.Triggers);
        Assert.Equal("spring", trigger.Id);
        Assert.Equal("Spring", trigger.Name);
        Assert.Equal(BattleFieldTriggerTimings.OnEnter, trigger.Timing);
        Assert.Equal(new GridPosition(2, 2), trigger.Position);
        Assert.Equal(1, trigger.Radius);
        Assert.Equal(1, trigger.Team);
        Assert.Contains("field", trigger.Tags);
        var triggerEffect = Assert.IsType<AddHpBattleEffectDefinition>(Assert.Single(trigger.Effects));
        Assert.Equal(5, triggerEffect.Value);
    }

    [Fact]
    public void BuildBattleState_WithSameSeed_RebuildsRandomParticipants()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var randomTemplates = new[]
        {
            "玄海散修刀客",
            "玄海散修符师",
            "合一宫戒律弟子",
            "合一宫归元阵师",
            "停云楼夜袭统领",
            "焚账使",
            "商仓纵火佣兵",
            "断药使",
            "伤兵院截门刀手",
            "调档针使",
            "灯台残印阵师",
            "议盟旗舰统领",
            "议盟潮阵水手",
            "海盗王庭回潮守卫",
            "旧海盟决斗手",
            "潮牢守卫",
        }.Select(static id => TestContentFactory.CreateCharacterDefinition(id)).ToArray();
        var battle = new BattleDefinition
        {
            Id = "seeded_battle",
            Name = "seeded_battle",
            MapId = "test_map",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    UnitId = "hero_unit",
                    Position = new GridPosition(0, 0),
                    Team = 1,
                    PartyIndex = 0,
                },
            ],
            RandomParticipants =
            [
                new BattleRandomParticipantDefinition
                {
                    UnitId = "random_enemy",
                    Position = new GridPosition(2, 0),
                    Team = 2,
                    Tier = 0,
                },
            ],
        };
        var externalSkill = TestContentFactory.CreateExternalSkill("random_skill", hard: 1);
        var internalSkill = TestContentFactory.CreateInternalSkill("基本炼气");
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, .. randomTemplates],
            battles: [battle],
            externalSkills: [externalSkill],
            internalSkills: [internalSkill]);
        var state = new GameState();
        state.Party.AddMember(TestContentFactory.CreateCharacterInstance(
            "hero",
            heroDefinition,
            state.EquipmentInstanceFactory));
        var session = new GameSession(state, repository);

        var first = session.BattleService.BuildBattleState(battle, ["hero"], randomSeed: 9127);
        var second = session.BattleService.BuildBattleState(battle, ["hero"], randomSeed: 9127);

        Assert.Equal(9127, first.RandomSeed);
        Assert.Equal(9127, second.RandomSeed);
        Assert.Equal(first.InitialUnits, second.InitialUnits);
        Assert.Equal(
            first.GetUnit("random_enemy").Character.GetExternalSkills().Single().Level,
            second.GetUnit("random_enemy").Character.GetExternalSkills().Single().Level);
    }

    [Fact]
    public void BuildBattleState_ProjectsPartyCharacterWithoutLeakingBattleCooldowns()
    {
        var skill = TestContentFactory.CreateExternalSkill(
            "strike",
            cooldown: 3,
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            externalSkills: [new InitialExternalSkillEntryDefinition(skill, 1)]);
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition("enemy");
        var battle = new BattleDefinition
        {
            Id = "projection_battle",
            Name = "projection_battle",
            MapId = "test_map",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    UnitId = "hero_unit",
                    Position = new GridPosition(0, 0),
                    Team = 1,
                    PartyIndex = 0,
                },
                new BattleParticipantDefinition
                {
                    UnitId = "enemy_unit",
                    Position = new GridPosition(1, 0),
                    Team = 2,
                    CharacterId = "enemy",
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, enemyDefinition],
            battles: [battle],
            externalSkills: [skill]);
        var state = new GameState();
        var persistentHero = TestContentFactory.CreateCharacterInstance(
            "hero",
            heroDefinition,
            state.EquipmentInstanceFactory);
        state.Party.AddMember(persistentHero);
        var session = new GameSession(state, repository);
        var battleState = session.BattleService.BuildBattleState(battle, ["hero"], randomSeed: 27);
        var battleHero = battleState.GetUnit("hero_unit");
        var battleEnemy = battleState.GetUnit("enemy_unit");
        battleHero.SetActionGauge(100);
        var engine = new BattleEngine();
        engine.BeginAction(battleState, battleHero.Id);

        var result = engine.CastSkill(
            battleState,
            battleHero.Id,
            battleHero.Character.GetExternalSkills().Single(),
            battleEnemy.Position);

        Assert.True(result.Success);
        Assert.NotSame(persistentHero, battleHero.Character);
        Assert.Equal(3, battleHero.Character.GetExternalSkills().Single().CurrentCooldown);
        Assert.Equal(0, persistentHero.GetExternalSkills().Single().CurrentCooldown);

        battleHero.TakeDamage(10);
        session.BattleService.SyncPlayerResources(battleState);

        Assert.Equal(battleHero.Hp, persistentHero.CurrentHp);
        Assert.Equal(battleHero.Mp, persistentHero.CurrentMp);
        Assert.Equal(0, persistentHero.GetExternalSkills().Single().CurrentCooldown);
    }

    [Fact]
    public void BuildBattleState_RejectsSelectedCombatantsBeyondDeploySlots()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var allyDefinition = TestContentFactory.CreateCharacterDefinition("ally");
        var battle = new BattleDefinition
        {
            Id = "one_slot_battle",
            Name = "one_slot_battle",
            MapId = "test_map",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    Position = new GridPosition(0, 0),
                    Team = 1,
                    PartyIndex = 0,
                },
            ],
        };
        var session = CreateBattleSession(
            battle,
            [heroDefinition, allyDefinition],
            ["hero", "ally"]);

        var error = Assert.Throws<InvalidOperationException>(() =>
            session.BattleService.BuildBattleState(
                battle,
                selectedCharacterIds: ["hero", "ally"]));

        Assert.Contains("only 1 deploy slots", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildBattleState_RejectsNonContiguousPlayerDeploySlots()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var allyDefinition = TestContentFactory.CreateCharacterDefinition("ally");
        var battle = new BattleDefinition
        {
            Id = "gapped_slots_battle",
            Name = "gapped_slots_battle",
            MapId = "test_map",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    Position = new GridPosition(0, 0),
                    Team = 1,
                    PartyIndex = 0,
                },
                new BattleParticipantDefinition
                {
                    Position = new GridPosition(1, 0),
                    Team = 1,
                    PartyIndex = 2,
                },
            ],
        };
        var session = CreateBattleSession(
            battle,
            [heroDefinition, allyDefinition],
            ["hero", "ally"]);

        var error = Assert.Throws<InvalidOperationException>(() =>
            session.BattleService.BuildBattleState(
                battle,
                selectedCharacterIds: ["hero", "ally"]));

        Assert.Contains("contiguous from 0", error.Message, StringComparison.Ordinal);
    }

    private static GameSession CreateBattleSession(
        BattleDefinition battle,
        IReadOnlyList<CharacterDefinition> characterDefinitions,
        IReadOnlyList<string> partyCharacterIds)
    {
        var repository = TestContentFactory.CreateRepository(
            characters: characterDefinitions,
            battles: [battle]);
        var state = new GameState();
        foreach (var characterId in partyCharacterIds)
        {
            state.Party.AddMember(TestContentFactory.CreateCharacterInstance(
                characterId,
                repository.GetCharacter(characterId),
                state.EquipmentInstanceFactory));
        }

        return new GameSession(state, repository);
    }
}
