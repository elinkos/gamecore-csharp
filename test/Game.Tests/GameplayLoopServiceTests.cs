using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class GameplayLoopServiceTests
{
    [Fact]
    public void GetSnapshot_ProjectsIntegratedGameplaySurfacesAndActions()
    {
        var session = CreateIntegratedSession();
        session.MudCommandService.EnterRoom("crossroad");

        var snapshot = session.GameplayLoopService.GetSnapshot();

        Assert.Equal(GameplayLoopPhase.WorldExploration, snapshot.CurrentPhase);
        Assert.True(snapshot.Capabilities.IsIntegrated);
        Assert.All(
            [
                GameplayLoopSurfaceIds.LifeOrigin,
                GameplayLoopSurfaceIds.World,
                GameplayLoopSurfaceIds.Story,
                GameplayLoopSurfaceIds.Battle,
                GameplayLoopSurfaceIds.Settlement,
            ],
            surfaceId => Assert.Contains(snapshot.Surfaces, surface => surface.Id == surfaceId && surface.Enabled));
        Assert.Contains(snapshot.Actions, action =>
            action.FlowRequest?.Kind == InteractionFlowKind.Story &&
            action.DispatchKind == GameplayLoopDispatchKinds.InteractWorldLocation);
        Assert.Contains(snapshot.Actions, action =>
            action.FlowRequest?.Kind == InteractionFlowKind.Battle);
        Assert.Contains(snapshot.Actions, action =>
            action.FlowRequest?.Kind == InteractionFlowKind.Shop);
        Assert.Contains(snapshot.Actions, action =>
            action.FlowRequest?.Kind == InteractionFlowKind.Chest);
    }

    [Fact]
    public void ExecuteAction_RoutesWorldStoryActionThroughUnifiedResult()
    {
        var session = CreateIntegratedSession();
        session.MudCommandService.EnterRoom("crossroad");
        var action = session.GameplayLoopService.GetSnapshot().Actions.Single(action =>
            action.FlowRequest?.Kind == InteractionFlowKind.Story);

        var result = session.GameplayLoopService.ExecuteAction(action.Id);

        Assert.True(result.Success);
        Assert.Equal(GameplayLoopPhase.StoryPresentation, result.NextPhase);
        Assert.Equal(GameActionOutcome.StoryRequested, result.ActionOutcome);
        Assert.Equal("story_guard", result.FlowRequest!.TargetId);
    }

    [Fact]
    public void ExecuteAction_RoutesBattleActionThroughUnifiedResult()
    {
        var session = CreateIntegratedSession();
        session.MudCommandService.EnterRoom("crossroad");
        var action = session.GameplayLoopService.GetSnapshot().Actions.Single(action =>
            action.FlowRequest?.Kind == InteractionFlowKind.Battle);

        var result = session.GameplayLoopService.ExecuteAction(action);

        Assert.True(result.Success);
        Assert.Equal(GameplayLoopPhase.BattleEncounter, result.NextPhase);
        Assert.Equal(GameActionOutcome.BattleRequested, result.ActionOutcome);
        Assert.Equal("battle_bandits", result.ActionResult!.BattleId);
        Assert.Equal("encounter_bandits", result.ActionResult.BattleEncounterId);
    }

    [Fact]
    public void ExecuteMudCommand_RoutesCommandThroughUnifiedResult()
    {
        var session = CreateIntegratedSession();
        session.MudCommandService.EnterRoom("crossroad");

        var result = session.GameplayLoopService.ExecuteMudCommand("open chest");

        Assert.True(result.Success);
        Assert.Equal(GameplayLoopPhase.Settlement, result.NextPhase);
        Assert.Equal(GameActionOutcome.ChestRequested, result.ActionOutcome);
        Assert.Equal(InteractionFlowKind.Chest, result.FlowRequest!.Kind);
    }

    [Fact]
    public void ReadinessScan_IncludesIntegratedGameplayLoopChecks()
    {
        var session = CreateIntegratedSession();
        session.MudCommandService.EnterRoom("crossroad");

        var report = session.GameFrameworkReadinessService.Scan();

        Assert.Contains(report.Checks, check =>
            check.Id == "loop.integration_surfaces" &&
            check.Passed);
        Assert.Contains(report.Checks, check =>
            check.Id == "loop.action_dispatch" &&
            check.Passed);
        Assert.Contains(report.Checks, check =>
            check.Id == "loop.host_flow_boundaries" &&
            check.Passed);
    }

    private static GameSession CreateIntegratedSession()
    {
        var storyScript = new StoryScript(
            1,
            [
                new Segment("story_guard", [new DialogueStep("Guard", "Stop.")]),
                new Segment("story_after_battle", [new DialogueStep("Guard", "You win.")]),
            ]);
        var room = new MudRoomDefinition
        {
            Id = "crossroad",
            Name = "Crossroad",
            Description = "A road with several framework hooks.",
            Interactables =
            [
                new MudInteractableDefinition
                {
                    Id = "guard",
                    Name = "Guard",
                    Command = "talk",
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Story,
                        TargetId = "story_guard",
                    },
                },
                new MudInteractableDefinition
                {
                    Id = "bandits",
                    Name = "Bandits",
                    Command = "fight",
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Battle,
                        TargetId = "encounter_bandits",
                    },
                },
                new MudInteractableDefinition
                {
                    Id = "merchant",
                    Name = "Merchant",
                    Command = "shop",
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Shop,
                        TargetId = "shop_test",
                    },
                },
                new MudInteractableDefinition
                {
                    Id = "chest",
                    Name = "Chest",
                    Command = "open",
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Chest,
                    },
                },
            ],
        };
        var battle = new BattleDefinition
        {
            Id = "battle_bandits",
            Name = "Bandits",
            MapId = "test_battle_map",
        };
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_bandits",
            Name = "Bandit Encounter",
            BattleId = battle.Id,
            ResultProjections =
            [
                BuildProjection(BattleResultProjectionOutcomes.Win),
                BuildProjection(BattleResultProjectionOutcomes.Lose),
                BuildProjection(BattleResultProjectionOutcomes.Timeout),
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            storyScripts: [storyScript],
            mudRooms: [room],
            battles: [battle],
            battleEncounters: [encounter],
            shops:
            [
                new ShopDefinition
                {
                    Id = "shop_test",
                    Name = "Shop",
                },
            ],
            lifeOriginTalents:
            [
                new LifeOriginTalentDefinition
                {
                    Id = "born_ready",
                    Name = "Born Ready",
                    Weight = 1,
                },
            ]);
        return new GameSession(
            new GameState(),
            repository,
            config: new GameConfig
            {
                InitialStorySegmentId = "story_guard",
                InitialPartyCharacterIds = ["hero"],
            });
    }

    private static BattleResultProjectionDefinition BuildProjection(string outcome) =>
        new()
        {
            Outcome = outcome,
            JournalLog = $"battle {outcome}",
            Flow = outcome == BattleResultProjectionOutcomes.Win
                ? new InteractionFlowDefinition
                {
                    Type = InteractionFlowTypes.Story,
                    TargetId = "story_after_battle",
                }
                : null,
        };
}
