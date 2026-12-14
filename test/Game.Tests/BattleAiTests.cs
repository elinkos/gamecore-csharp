using Game.Core.Affix;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;

namespace Game.Tests;

public sealed class BattleAiTests
{
    [Fact]
    public void Decide_DoesNotChooseSkillThatOnlyHitsSelf()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "self_plus",
            powerBase: 10,
            impactType: SkillImpactType.Plus,
            impactSize: 1,
            castSize: 0);
        var enemy = CreateUnit(
            "enemy",
            team: 2,
            new GridPosition(1, 1),
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var player = CreateUnit("player", team: 1, new GridPosition(4, 4));
        enemy.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 6), [enemy, player]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var agent = new BasicEnemyBattleAgent(new BattleTurnCandidateGenerator(engine));

        var plan = agent.Decide(state, enemy.Id);

        Assert.Equal(BattleMainActionKind.Rest, plan.MainAction.Kind);
    }

    [Fact]
    public void Decide_PrefersLowerFriendlyFireWhenEnemyDamageIsEqual()
    {
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "cross_blast",
            powerBase: 10,
            impactType: SkillImpactType.Plus,
            impactSize: 1,
            castSize: 3);
        var enemy = CreateUnit(
            "enemy",
            team: 2,
            new GridPosition(2, 2),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Quanzhang] = 100,
                [StatType.Bili] = 120,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var ally = CreateUnit("ally", team: 2, new GridPosition(3, 2), maxHp: 500);
        var player = CreateUnit("player", team: 1, new GridPosition(4, 2), maxHp: 500);
        enemy.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 6), [enemy, ally, player]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var agent = new BasicEnemyBattleAgent(new BattleTurnCandidateGenerator(engine));

        var plan = agent.Decide(state, enemy.Id);

        Assert.Equal(BattleMainActionKind.CastSkill, plan.MainAction.Kind);
        Assert.Equal(new GridPosition(4, 1), plan.MainAction.TargetPosition);
    }

    [Fact]
    public void Decide_DoesNotChooseSkill_WhenResolvedMpCostExceedsCurrentMp()
    {
        var internalInjury = new BuffDefinition
        {
            Id = "内伤",
            Name = "内伤",
            IsDebuff = true,
            Affixes =
            [
                new HookAffix
                {
                    Timing = HookTiming.BeforeSkillCost,
                    Effects =
                    [
                        new ModifyMpCostBattleHookEffectDefinition(ModifierOp.Increase, DeltaPerBuffLevel: 0.1d),
                    ],
                },
            ],
        };
        var skillDefinition = TestContentFactory.CreateExternalSkill(
            "strike",
            mpCost: 10,
            powerBase: 10,
            impactType: SkillImpactType.Single,
            impactSize: 0,
            castSize: 3);
        var enemy = CreateUnit(
            "enemy",
            team: 2,
            new GridPosition(1, 1),
            maxMp: 30,
            mp: 11,
            externalSkills: [new InitialExternalSkillEntryDefinition(skillDefinition, 1)]);
        var player = CreateUnit("player", team: 1, new GridPosition(2, 1));
        enemy.ApplyBuff(new BattleBuffInstance(internalInjury, level: 2, remainingTurns: 3, player.Id, 1));
        enemy.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 6), [enemy, player]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var agent = new BasicEnemyBattleAgent(new BattleTurnCandidateGenerator(engine));

        var plan = agent.Decide(state, enemy.Id);

        Assert.Equal(BattleMainActionKind.Rest, plan.MainAction.Kind);
    }

    [Fact]
    public void Decide_UsesConfiguredDistanceWeights()
    {
        var enemy = CreateUnit(
            "enemy",
            team: 2,
            new GridPosition(1, 1),
            hp: 20,
            stats: new Dictionary<StatType, int>
            {
                [StatType.Movement] = 3,
            });
        var player = CreateUnit("player", team: 1, new GridPosition(4, 1));
        enemy.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 3), [enemy, player]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var controller = new BattleAiController(new BattleTurnCandidateGenerator(engine));
        var fleeProfile = CreateDistanceOnlyProfile("flee", lowHpDistance: 100d);
        var engageProfile = CreateDistanceOnlyProfile("engage", lowHpDistance: -100d);

        var fleeDecision = controller.Decide(state, enemy.Id, fleeProfile);
        var engageDecision = controller.Decide(state, enemy.Id, engageProfile);

        Assert.True(
            state.Grid.Topology.GetDistance(fleeDecision.Plan.MoveDestination, player.Position) >
            state.Grid.Topology.GetDistance(engageDecision.Plan.MoveDestination, player.Position));
    }

    [Fact]
    public void ExecuteTurn_UsesApplicationServiceAndRecordsCommands()
    {
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 1), aiProfileId: "cautious");
        var player = CreateUnit("player", team: 1, new GridPosition(4, 1));
        enemy.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 3), [enemy, player]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var session = new Game.Application.GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(
                battleAiProfiles:
                [
                    new BattleAiProfileDefinition
                    {
                        Id = BattleAiProfileIds.Default,
                        Name = "Default",
                    },
                    new BattleAiProfileDefinition
                    {
                        Id = "cautious",
                        Name = "Cautious",
                    },
                ]));

        var execution = session.BattleAiTurnService.ExecuteTurn(state, engine, enemy.Id);

        Assert.Equal("cautious", execution.ProfileId);
        Assert.Equal(BattleCommandKinds.Rest, execution.MainAction.Kind);
        Assert.True(execution.MainAction.Result.Success);
        Assert.Contains(state.CommandTrace, command => command.Kind == BattleCommandKinds.Rest);
        Assert.Contains("profile=cautious", execution.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Decide_UsesConfiguredGuardWeight()
    {
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 1));
        var player = CreateUnit("player", team: 1, new GridPosition(4, 1));
        enemy.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 3), [enemy, player]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var controller = new BattleAiController(new BattleTurnCandidateGenerator(engine));

        var decision = controller.Decide(state, enemy.Id, CreateSimpleActionProfile("guard", guard: 100d));

        Assert.Equal(BattleMainActionKind.Guard, decision.Plan.MainAction.Kind);
    }

    [Fact]
    public void ExecuteTurn_CanUseConfiguredWaitAction()
    {
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 1), aiProfileId: "waiter");
        var player = CreateUnit("player", team: 1, new GridPosition(4, 1));
        enemy.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 3), [enemy, player]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var session = new Game.Application.GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(
                battleAiProfiles:
                [
                    CreateSimpleActionProfile(BattleAiProfileIds.Default),
                    CreateSimpleActionProfile("waiter", wait: 100d),
                ]));

        var execution = session.BattleAiTurnService.ExecuteTurn(state, engine, enemy.Id);

        Assert.Equal("waiter", execution.ProfileId);
        Assert.Equal(BattleCommandKinds.Wait, execution.MainAction.Kind);
        Assert.True(execution.MainAction.Result.Success);
        Assert.Contains(state.CommandTrace, command => command.Kind == BattleCommandKinds.Wait);
    }

    [Fact]
    public void ExecuteTurn_CanUseConfiguredGuardAction()
    {
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 1), aiProfileId: "guarder");
        var player = CreateUnit("player", team: 1, new GridPosition(4, 1));
        enemy.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 3), [enemy, player]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var session = new Game.Application.GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(
                battleAiProfiles:
                [
                    CreateSimpleActionProfile(BattleAiProfileIds.Default),
                    CreateSimpleActionProfile("guarder", guard: 100d),
                ]));

        var execution = session.BattleAiTurnService.ExecuteTurn(state, engine, enemy.Id);

        Assert.Equal("guarder", execution.ProfileId);
        Assert.Equal(BattleCommandKinds.Guard, execution.MainAction.Kind);
        Assert.True(execution.MainAction.Result.Success);
        Assert.True(enemy.IsGuarding);
        Assert.Contains(state.CommandTrace, command => command.Kind == BattleCommandKinds.Guard);
    }

    [Fact]
    public void ExecuteTurn_CanUseConfiguredReactionAction()
    {
        var reactions = CreateCounterReactionDefinitions();
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 1), aiProfileId: "counter_ai");
        var player = CreateUnit("player", team: 1, new GridPosition(4, 1));
        enemy.ActionGauge = 100;
        var state = new BattleState(new BattleGrid(6, 3), [enemy, player]);
        var engine = new BattleEngine(reactions: reactions);
        engine.BeginAction(state, enemy.Id);
        var session = new Game.Application.GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(
                battleAiProfiles:
                [
                    CreateSimpleActionProfile(BattleAiProfileIds.Default),
                    CreateSimpleActionProfile("counter_ai", reaction: 100d),
                ]));

        var execution = session.BattleAiTurnService.ExecuteTurn(state, engine, enemy.Id);

        Assert.Equal("counter_ai", execution.ProfileId);
        Assert.Equal(BattleCommandKinds.SelectReaction, execution.MainAction.Kind);
        Assert.True(execution.MainAction.Result.Success);
        Assert.Equal("counter", enemy.SelectedReactionId);
        Assert.Contains(state.CommandTrace, command =>
            command.Kind == BattleCommandKinds.SelectReaction &&
            command.ReactionId == "counter");
    }

    [Fact]
    public void Decide_CanUseConfiguredBattleObjectInteraction()
    {
        var enemy = CreateUnit(
            "enemy",
            team: 2,
            new GridPosition(1, 1),
            stats: new Dictionary<StatType, int>
            {
                [StatType.Movement] = 1,
            });
        var player = CreateUnit("player", team: 1, new GridPosition(5, 1));
        enemy.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(6, 3),
            [enemy, player],
            [
                new BattleObject(
                    "banner",
                    "Banner",
                    new GridPosition(2, 1),
                    blocksMovement: false,
                    interactable: true,
                    effects:
                    [
                        new AddRageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 1),
                    ]),
            ]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var controller = new BattleAiController(new BattleTurnCandidateGenerator(engine));

        var decision = controller.Decide(state, enemy.Id, CreateSimpleActionProfile("object", battleObjectInteract: 100d));

        Assert.Equal(BattleMainActionKind.InteractBattleObject, decision.Plan.MainAction.Kind);
        Assert.Equal("banner", decision.Plan.MainAction.BattleObjectId);
        Assert.Equal(new GridPosition(2, 1), decision.Plan.MainAction.TargetPosition);
    }

    [Fact]
    public void ExecuteTurn_CanUseConfiguredBattleObjectInteraction()
    {
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(1, 1), aiProfileId: "object");
        var player = CreateUnit("player", team: 1, new GridPosition(5, 1));
        enemy.ActionGauge = 100;
        var state = new BattleState(
            new BattleGrid(6, 3),
            [enemy, player],
            [
                new BattleObject(
                    "banner",
                    "Banner",
                    new GridPosition(2, 1),
                    blocksMovement: false,
                    interactable: true,
                    effects:
                    [
                        new AddRageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 1),
                    ]),
            ]);
        var engine = new BattleEngine();
        engine.BeginAction(state, enemy.Id);
        var session = new Game.Application.GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(
                battleAiProfiles:
                [
                    CreateSimpleActionProfile(BattleAiProfileIds.Default),
                    CreateSimpleActionProfile("object", battleObjectInteract: 100d),
                ]));

        var execution = session.BattleAiTurnService.ExecuteTurn(state, engine, enemy.Id);

        Assert.Equal(BattleCommandKinds.InteractBattleObject, execution.MainAction.Kind);
        Assert.True(execution.MainAction.Result.Success);
        Assert.Equal(1, enemy.Rage);
        Assert.Contains(state.CommandTrace, command =>
            command.Kind == BattleCommandKinds.InteractBattleObject &&
            command.BattleObjectId == "banner");
    }

    private static BattleUnit CreateUnit(
        string id,
        int team,
        GridPosition position,
        int maxHp = 100,
        int maxMp = 30,
        int? hp = null,
        int? mp = null,
        IReadOnlyDictionary<StatType, int>? stats = null,
        IReadOnlyList<InitialExternalSkillEntryDefinition>? externalSkills = null,
        string? aiProfileId = null)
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

        var definition = TestContentFactory.CreateCharacterDefinition(id, stats: mergedStats, externalSkills: externalSkills);
        var character = TestContentFactory.CreateCharacterInstance(id, definition);
        return new BattleUnit(id, character, team, position, maxHp: maxHp, maxMp: maxMp, hp: hp, mp: mp, aiProfileId: aiProfileId);
    }

    private static BattleAiProfileDefinition CreateDistanceOnlyProfile(string id, double lowHpDistance) =>
        new()
        {
            Id = id,
            Name = id,
            ScoreWeights = new BattleAiScoreWeightsDefinition
            {
                EnemyDamage = 0d,
                AllyDamage = 0d,
                EnemyKill = 0d,
                AllyKill = 0d,
                ExtraEnemyHit = 0d,
                RestRecovery = 0d,
                RestWhenLowHp = 0d,
                RestWhenHealthy = 0d,
                LowHpDistance = lowHpDistance,
                HealthyDistance = 0d,
                LowHpThreshold = 1d,
            },
        };

    private static BattleAiProfileDefinition CreateSimpleActionProfile(
        string id,
        double wait = 0d,
        double guard = 0d,
        double reaction = 0d,
        double battleObjectInteract = 0d) =>
        new()
        {
            Id = id,
            Name = id,
            ScoreWeights = new BattleAiScoreWeightsDefinition
            {
                EnemyDamage = 0d,
                AllyDamage = 0d,
                EnemyKill = 0d,
                AllyKill = 0d,
                ExtraEnemyHit = 0d,
                RestRecovery = 0d,
                RestWhenLowHp = 0d,
                RestWhenHealthy = 0d,
                Wait = wait,
                Guard = guard,
                GuardWhenLowHp = 0d,
                Reaction = reaction,
                BattleObjectInteract = battleObjectInteract,
                LowHpDistance = 0d,
                HealthyDistance = 0d,
                LowHpThreshold = 0d,
            },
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
                new DamageBattleEffectDefinition(new TargetBattleTargetSelectorDefinition(), 20),
            ],
        },
    ];
}
