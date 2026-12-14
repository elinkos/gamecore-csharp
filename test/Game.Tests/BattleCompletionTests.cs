using Game.Application;
using Game.Content.Loading;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Serialization;
using System.Text.Json;

namespace Game.Tests;

public sealed class BattleCompletionTests
{
    [Fact]
    public void Evaluate_ProtectTargetLoseCondition_CompletesWhenUnitIsDefeated()
    {
        var escort = CreateUnit("escort", "escort_character", team: 1, new GridPosition(1, 1), hp: 0);
        var enemy = CreateUnit("enemy", "enemy_character", team: 2, new GridPosition(3, 1));
        var state = new BattleState(new BattleGrid(5, 3), [escort, enemy]);
        var completion = new BattleCompletionDefinition
        {
            WinConditions =
            [
                new BattleCompletionConditionDefinition
                {
                    Kind = BattleCompletionConditionKinds.AllEnemiesDefeated,
                },
            ],
            LoseConditions =
            [
                new BattleCompletionConditionDefinition
                {
                    Kind = BattleCompletionConditionKinds.UnitDefeated,
                    UnitId = "escort",
                },
            ],
        };

        var result = BattleCompletionEvaluator.Evaluate(completion, state, playerTeam: 1);

        Assert.True(result.IsCompleted);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, result.Outcome);
    }

    [Fact]
    public void Evaluate_ReachPositionCondition_UsesTopologyDistanceAndRadius()
    {
        var runner = CreateUnit("runner", "runner_character", team: 1, new GridPosition(3, 2));
        var enemy = CreateUnit("enemy", "enemy_character", team: 2, new GridPosition(0, 0));
        var state = new BattleState(
            new BattleGrid(6, 5, topology: HexPointyBattleGridTopology.Instance),
            [runner, enemy]);
        var completion = new BattleCompletionDefinition
        {
            WinConditions =
            [
                new BattleCompletionConditionDefinition
                {
                    Kind = BattleCompletionConditionKinds.TeamAnyReachedPosition,
                    Team = 1,
                    Position = new GridPosition(4, 2),
                    Radius = 1,
                },
            ],
            LoseConditions = [],
        };

        var result = BattleCompletionEvaluator.Evaluate(completion, state, playerTeam: 1);

        Assert.True(result.IsCompleted);
        Assert.Equal(BattleResultProjectionOutcomes.Win, result.Outcome);
    }

    [Fact]
    public void EvaluateCompletion_UsesDataDrivenActionCountOutcome()
    {
        var hero = CreateUnit("hero_unit", "hero", team: 1, new GridPosition(0, 0));
        var enemy = CreateUnit("enemy_unit", "enemy", team: 2, new GridPosition(2, 0));
        var battleState = new BattleState(new BattleGrid(3, 1), [hero, enemy]);
        hero.ActionGauge = 100;
        new BattleEngine().BeginAction(battleState, hero.Id);
        var battle = new BattleDefinition
        {
            Id = "timeout_battle",
            Name = "Timeout Battle",
            MapId = "test",
            Completion = new BattleCompletionDefinition
            {
                WinConditions =
                [
                    new BattleCompletionConditionDefinition
                    {
                        Kind = BattleCompletionConditionKinds.AllEnemiesDefeated,
                    },
                ],
                LoseConditions =
                [
                    new BattleCompletionConditionDefinition
                    {
                        Kind = BattleCompletionConditionKinds.ActionCountReached,
                        ActionCount = 1,
                    },
                ],
            },
        };
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(battles: [battle]));

        var result = session.BattleService.EvaluateCompletion(battle, battleState);

        Assert.True(result.IsCompleted);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, result.Outcome);
    }

    [Fact]
    public void BuildBattleState_UsesExplicitUnitIds()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var battle = new BattleDefinition
        {
            Id = "explicit_units",
            Name = "Explicit Units",
            MapId = "test",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    UnitId = "player_leader",
                    Position = new GridPosition(0, 0),
                    Team = 1,
                    PartyIndex = 0,
                },
                new BattleParticipantDefinition
                {
                    UnitId = "named_enemy",
                    Position = new GridPosition(2, 0),
                    Team = 2,
                    CharacterId = "enemy",
                },
            ],
        };
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition("enemy");
        var state = new GameState();
        var party = new Party();
        party.AddMember(TestContentFactory.CreateCharacterInstance(
            "hero",
            heroDefinition,
            state.EquipmentInstanceFactory));
        state.SetParty(party);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(
                characters: [heroDefinition, enemyDefinition],
                battles: [battle]));

        var result = session.BattleService.BuildBattleState(battle, ["hero"]);

        Assert.Contains(result.Units, unit => unit.Id == "player_leader");
        Assert.Contains(result.Units, unit => unit.Id == "named_enemy");
    }

    [Fact]
    public void ObjectiveProjection_FormatsExtendedConditions()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var battle = new BattleDefinition
        {
            Id = "objectives",
            Name = "Objectives",
            MapId = "test",
            Completion = new BattleCompletionDefinition
            {
                WinConditions =
                [
                    new BattleCompletionConditionDefinition
                    {
                        Kind = BattleCompletionConditionKinds.TeamAnyReachedPosition,
                        Team = 1,
                        Position = new GridPosition(4, 2),
                    },
                ],
                LoseConditions =
                [
                    new BattleCompletionConditionDefinition
                    {
                        Kind = BattleCompletionConditionKinds.UnitDefeated,
                        UnitId = "escort",
                    },
                ],
                MaxActionCount = 8,
            },
        };
        var hero = CreateUnit("hero", "hero", team: 1, new GridPosition(0, 0));
        var enemy = CreateUnit("enemy", "enemy", team: 2, new GridPosition(2, 0));
        var state = new BattleState(new BattleGrid(5, 3), [hero, enemy]);
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            battles: [battle]);

        var view = BattleObjectiveProjectionService.Create(
            battle,
            state,
            playerTeam: 1,
            repository);

        Assert.Contains("胜利：我方任意单位到达(4,2)", view.Lines);
        Assert.Contains("失败：击败单位escort", view.Lines);
        Assert.Contains("回合限制：8/8", view.Lines);
    }

    [Fact]
    public void ObjectivePreviewService_ReportsBattleObjectiveDiagnosticsWithoutSideEffects()
    {
        var battle = new BattleDefinition
        {
            Id = "objective_preview",
            Name = "Objective Preview",
            MapId = "test",
            Field = new BattleFieldDefinition
            {
                Width = 5,
                Height = 4,
                Topology = BattleGridTopologyIds.HexPointy,
            },
            Participants =
            [
                new BattleParticipantDefinition
                {
                    UnitId = "hero_unit",
                    Team = 1,
                    PartyIndex = 0,
                    Position = new GridPosition(0, 0),
                },
            ],
            Completion = new BattleCompletionDefinition
            {
                WinConditions =
                [
                    new BattleCompletionConditionDefinition
                    {
                        Kind = BattleCompletionConditionKinds.UnitDefeated,
                        UnitId = "missing_unit",
                    },
                ],
                LoseConditions = [],
            },
        };
        var state = new GameState();
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(battles: [battle]));
        var battleHistoryBefore = state.BattleHistory.Entries.Count;

        var preview = session.BattleObjectivePreviewService.GetPreview(battle.Id);
        var coverage = session.BattleObjectivePreviewService.GetCoverage();

        Assert.Equal("objective_preview", preview.BattleId);
        Assert.Equal(BattleGridTopologyIds.HexPointy, preview.Topology);
        Assert.Equal(5, preview.Width);
        Assert.Equal(4, preview.Height);
        Assert.True(preview.Objective.HasContent);
        Assert.Contains(preview.Issues, issue =>
            issue.Code == BattleObjectivePreviewService.CodeUnreachableExplicitUnitCondition);
        Assert.Contains(preview.Issues, issue =>
            issue.Code == BattleObjectivePreviewService.CodeNoEnemyDeployment);
        Assert.Equal(1, coverage.BattleCount);
        Assert.True(coverage.IssueCount >= 2);
        Assert.Equal(battleHistoryBefore, state.BattleHistory.Entries.Count);
    }

    [Fact]
    public void ObjectivePreviewService_ReportsReachPositionOutsideField()
    {
        var battle = new BattleDefinition
        {
            Id = "objective_outside_field",
            Name = "Objective Outside Field",
            MapId = "test",
            Field = new BattleFieldDefinition
            {
                Width = 4,
                Height = 3,
            },
            Participants =
            [
                new BattleParticipantDefinition
                {
                    UnitId = "hero_unit",
                    Team = 1,
                    PartyIndex = 0,
                    Position = new GridPosition(0, 0),
                },
                new BattleParticipantDefinition
                {
                    UnitId = "enemy_unit",
                    Team = 2,
                    CharacterId = "enemy",
                    Position = new GridPosition(2, 0),
                },
            ],
            Completion = new BattleCompletionDefinition
            {
                WinConditions =
                [
                    new BattleCompletionConditionDefinition
                    {
                        Kind = BattleCompletionConditionKinds.TeamAnyReachedPosition,
                        Team = 1,
                        Position = new GridPosition(4, 2),
                    },
                ],
                LoseConditions = [],
            },
        };
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(
                characters: [TestContentFactory.CreateCharacterDefinition("enemy")],
                battles: [battle]));

        var preview = session.BattleObjectivePreviewService.GetPreview(battle.Id);

        Assert.Contains(preview.Issues, issue =>
            issue.Severity == BattleObjectivePreviewService.SeverityError &&
            issue.Code == BattleObjectivePreviewService.CodeReachPositionOutsideField);
    }

    [Fact]
    public void ObjectivePreviewService_ReportsUnknownAndIncompleteObjectiveConditions()
    {
        var battle = new BattleDefinition
        {
            Id = "objective_unreadable_conditions",
            Name = "Objective Unreadable Conditions",
            MapId = "test",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    UnitId = "hero_unit",
                    Team = 1,
                    PartyIndex = 0,
                    Position = new GridPosition(0, 0),
                },
                new BattleParticipantDefinition
                {
                    UnitId = "enemy_unit",
                    Team = 2,
                    CharacterId = "enemy",
                    Position = new GridPosition(2, 0),
                },
            ],
            Completion = new BattleCompletionDefinition
            {
                WinConditions =
                [
                    new BattleCompletionConditionDefinition
                    {
                        Kind = "escort_survives",
                    },
                    new BattleCompletionConditionDefinition
                    {
                        Kind = BattleCompletionConditionKinds.TeamAnyReachedPosition,
                        Team = 1,
                    },
                ],
                LoseConditions = [],
            },
        };
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(
                characters: [TestContentFactory.CreateCharacterDefinition("enemy")],
                battles: [battle]));

        var preview = session.BattleObjectivePreviewService.GetPreview(battle.Id);
        var coverage = session.BattleObjectivePreviewService.GetCoverage();

        Assert.Contains(preview.Issues, issue =>
            issue.Severity == BattleObjectivePreviewService.SeverityError &&
            issue.Code == BattleObjectivePreviewService.CodeUnknownCompletionConditionKind);
        Assert.Contains(preview.Issues, issue =>
            issue.Severity == BattleObjectivePreviewService.SeverityError &&
            issue.Code == BattleObjectivePreviewService.CodeIncompleteCompletionCondition);
        Assert.Equal(2, coverage.ErrorCount);
        Assert.Equal(2, coverage.IssueCount);
    }

    private static BattleUnit CreateUnit(
        string unitId,
        string characterId,
        int team,
        GridPosition position,
        int hp = 100)
    {
        var definition = TestContentFactory.CreateCharacterDefinition(
            characterId,
            stats: new Dictionary<StatType, int>
            {
                [StatType.MaxHp] = 100,
                [StatType.MaxMp] = 10,
            });
        var character = TestContentFactory.CreateCharacterInstance(characterId, definition);
        return new BattleUnit(
            unitId,
            character,
            team,
            position,
            maxHp: 100,
            maxMp: 10,
            hp: hp);
    }
}
