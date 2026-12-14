using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class MudCommandServiceTests
{
    [Fact]
    public void EnterRoom_SetsCurrentRoomMarksVisitedAndAppendsDescription()
    {
        var session = CreateSession();

        var result = session.MudCommandService.EnterRoom("crossroad");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.RoomChanged, result.Outcome);
        Assert.Equal("crossroad", session.State.MudSession.CurrentRoomId);
        Assert.Contains("crossroad", session.State.MudSession.VisitedRoomIds);
        Assert.Contains("Room: Crossroad", result.Lines);
        Assert.Contains("A stone road splits here.", session.State.MudSession.OutputBuffer);
    }

    [Fact]
    public void Execute_Look_ReturnsCurrentRoomInformation()
    {
        var session = CreateSession();
        session.MudCommandService.EnterRoom("crossroad");

        var result = session.MudCommandService.Execute("look");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.Displayed, result.Outcome);
        Assert.Equal("crossroad", result.Room!.Id);
        Assert.Contains("Exits: north", result.Lines);
        Assert.Contains("Here: Gate Guard (talk guard)", result.Lines);
    }

    [Fact]
    public void Execute_GoDirection_MovesToTargetRoom()
    {
        var session = CreateSession();
        session.MudCommandService.EnterRoom("crossroad");

        var result = session.MudCommandService.Execute("go north");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.RoomChanged, result.Outcome);
        Assert.Equal("gate", session.State.MudSession.CurrentRoomId);
        Assert.Contains("gate", session.State.MudSession.VisitedRoomIds);
        Assert.Contains("Room: Gate", result.Lines);
    }

    [Fact]
    public void Execute_DirectionShortcut_MovesToTargetRoom()
    {
        var session = CreateSession();
        session.MudCommandService.EnterRoom("crossroad");

        var result = session.MudCommandService.Execute("n");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.RoomChanged, result.Outcome);
        Assert.Equal("gate", session.State.MudSession.CurrentRoomId);
    }

    [Fact]
    public void Execute_InteractCommand_DispatchesConfiguredFlow()
    {
        var session = CreateSession();
        session.MudCommandService.EnterRoom("crossroad");

        var result = session.MudCommandService.Execute("talk guard");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.ActionDispatched, result.Outcome);
        Assert.NotNull(result.ActionResult);
        Assert.Equal(GameActionOutcome.StoryRequested, result.ActionResult!.Outcome);
        Assert.Equal("story_guard", result.ActionResult.TargetId);
        Assert.NotNull(result.ActionResult.FlowRequest);
        Assert.Equal(InteractionFlowKind.Story, result.ActionResult.FlowRequest!.Kind);
        Assert.Equal("story_guard", result.ActionResult.FlowRequest.TargetId);
        Assert.Equal("The guard stops you.", result.ActionResult.Message);
        Assert.Equal(TimeSlot.Chen, session.State.Clock.TimeSlot);
    }

    [Fact]
    public void GetCurrentRoomView_ProjectsRoomActions()
    {
        var session = CreateSession();
        session.MudCommandService.EnterRoom("crossroad");

        var view = session.MudCommandService.GetCurrentRoomView();

        Assert.NotNull(view);
        Assert.Equal("crossroad", view!.Id);
        Assert.True(view.IsCurrent);
        Assert.Contains(view.Actions, action =>
            action.Id == "look" &&
            action.Kind == MudActionKinds.Look &&
            action.CommandLine == "look");
        Assert.Contains(view.Actions, action =>
            action.Id == "explore" &&
            action.Kind == MudActionKinds.Explore &&
            action.CommandLine == "explore");
        Assert.Contains(view.Actions, action =>
            action.Id == "go:north" &&
            action.Kind == MudActionKinds.Travel &&
            action.TargetId == "gate" &&
            action.CommandLine == "go north");
        Assert.Contains(view.Actions, action =>
            action.Id == "interact:talk:guard" &&
            action.Kind == MudActionKinds.Interact &&
            action.TargetId == "guard" &&
            action.FlowType == InteractionFlowTypes.Story &&
            action.FlowTargetId == "story_guard" &&
            action.WorldInteractionId == "mud-interactable:crossroad/guard" &&
            action.CommandLine == "talk guard");
    }

    [Fact]
    public void GetCurrentRoomView_BlocksUnavailableExitAndFlowTargets()
    {
        var rooms = new[]
        {
            new MudRoomDefinition
            {
                Id = "broken",
                Name = "Broken Room",
                Description = "A room with malformed links.",
                Exits =
                [
                    new MudExitDefinition
                    {
                        Direction = "east",
                        TargetRoomId = "missing_room",
                    },
                ],
                Interactables =
                [
                    new MudInteractableDefinition
                    {
                        Id = "scribe",
                        Name = "Scribe",
                        Command = "talk",
                        Flow = new InteractionFlowDefinition
                        {
                            Type = InteractionFlowTypes.Story,
                            TargetId = "missing_story",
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
            },
        };
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(mudRooms: rooms));
        session.MudCommandService.EnterRoom("broken");

        var view = session.MudCommandService.GetCurrentRoomView();

        Assert.NotNull(view);
        var exit = Assert.Single(view!.Actions, action => action.Id == "go:east");
        Assert.False(exit.IsAvailable);
        Assert.Equal("Mud room 'missing_room' does not exist.", exit.BlockedReason);
        Assert.Contains("Blocked: Mud room 'missing_room' does not exist.", exit.PreviewLines);

        var story = Assert.Single(view.Actions, action => action.Id == "interact:talk:scribe");
        Assert.False(story.IsAvailable);
        Assert.Equal("Story segment 'missing_story' does not exist.", story.BlockedReason);
        Assert.Equal(InteractionFlowTypes.Story, story.FlowType);
        Assert.Equal("missing_story", story.FlowTargetId);
        Assert.Equal("mud-interactable:broken/scribe", story.WorldInteractionId);

        var chest = Assert.Single(view.Actions, action => action.Id == "interact:open:chest");
        Assert.True(chest.IsAvailable);
        Assert.Equal(InteractionFlowTypes.Chest, chest.FlowType);
        Assert.Equal("mud-interactable:broken/chest", chest.WorldInteractionId);
    }

    [Fact]
    public void ExecuteAction_RoutesThroughExistingCommandExecution()
    {
        var session = CreateSession();
        session.MudCommandService.EnterRoom("crossroad");

        var result = session.MudCommandService.ExecuteAction("go:north");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.RoomChanged, result.Outcome);
        Assert.Equal("gate", session.State.MudSession.CurrentRoomId);
    }

    [Fact]
    public void ExecuteAction_DispatchesConfiguredFlow()
    {
        var session = CreateSession();
        session.MudCommandService.EnterRoom("crossroad");

        var result = session.MudCommandService.ExecuteAction("interact:talk:guard");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.ActionDispatched, result.Outcome);
        Assert.NotNull(result.ActionResult);
        Assert.Equal(GameActionOutcome.StoryRequested, result.ActionResult!.Outcome);
        Assert.Equal("story_guard", result.ActionResult.TargetId);
    }

    [Fact]
    public void ExecuteAction_ReturnsBlockedForUnknownAction()
    {
        var session = CreateSession();
        session.MudCommandService.EnterRoom("crossroad");

        var result = session.MudCommandService.ExecuteAction("missing");

        Assert.False(result.Success);
        Assert.Equal(MudCommandOutcome.Blocked, result.Outcome);
        Assert.Equal("Action 'missing' is not available here.", result.Message);
        Assert.Equal("crossroad", session.State.MudSession.CurrentRoomId);
    }

    [Fact]
    public void Execute_UnknownCommand_ReturnsBlockedWithoutChangingRoom()
    {
        var session = CreateSession();
        session.MudCommandService.EnterRoom("crossroad");

        var result = session.MudCommandService.Execute("dance guard");

        Assert.False(result.Success);
        Assert.Equal(MudCommandOutcome.Blocked, result.Outcome);
        Assert.Equal("crossroad", session.State.MudSession.CurrentRoomId);
        Assert.Equal("Command 'dance' is not available here.", result.Message);
    }

    [Fact]
    public void GetCurrentRoomView_BlocksRuleConditionAndShowsPreview()
    {
        var session = CreateRuleSession();
        session.InventoryService.AddItem("training_token", 2);
        session.MudCommandService.EnterRoom("dojo");

        var view = session.MudCommandService.GetCurrentRoomView();

        Assert.NotNull(view);
        var action = Assert.Single(view!.Actions, candidate => candidate.Id == "interact:train:master");
        Assert.False(action.IsAvailable);
        Assert.Equal("Need tuition.", action.BlockedReason);
        Assert.Equal(2, action.ConsumedTimeSlots);
        Assert.Contains("Requires silver: 20", action.PreviewLines);
        Assert.Contains("Requires item: training_token x2", action.PreviewLines);
        Assert.Contains("Effect time: 2 slot(s)", action.PreviewLines);
        Assert.Contains("Blocked: Need tuition.", action.PreviewLines);
    }

    [Fact]
    public void Execute_EffectsOnlyInteractable_AppliesDataDrivenEffects()
    {
        var session = CreateRuleSession();
        session.State.Currency.AddSilver(30);
        session.InventoryService.AddItem("training_token", 2);
        session.MudCommandService.EnterRoom("dojo");

        var result = session.MudCommandService.Execute("train master");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.ActionDispatched, result.Outcome);
        Assert.NotNull(result.ActionResult);
        Assert.Equal(GameActionOutcome.Completed, result.ActionResult!.Outcome);
        Assert.Equal(2, result.ActionResult.ConsumedTimeSlots);
        Assert.Equal(10, session.State.Currency.Silver);
        Assert.Equal(1, session.State.Currency.Gold);
        Assert.False(session.State.Inventory.ContainsStack(session.ContentRepository.GetItem("training_token"), 1));
        Assert.True(session.State.Inventory.ContainsStack(session.ContentRepository.GetItem("practice_note"), 1));
        Assert.True(session.State.Story.TryGetVariable("dojo_trained", out var flag));
        Assert.True(flag.Boolean);
        Assert.Equal(TimeSlot.Wu, session.State.Clock.TimeSlot);
        Assert.Contains(session.State.Journal.Entries, entry => entry.Text == "Completed a training session.");
        Assert.Contains("Silver spent: 20", result.Lines);
        Assert.Contains("Flag set: dojo_trained", result.Lines);
    }

    [Fact]
    public void Execute_EffectsPlusFlow_AppliesEffectsAndDispatchesFlow()
    {
        var session = CreateRuleSession(includeStoryFlow: true);
        session.State.Currency.AddSilver(30);
        session.InventoryService.AddItem("training_token", 2);
        session.MudCommandService.EnterRoom("dojo");

        var result = session.MudCommandService.Execute("ask elder");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.ActionDispatched, result.Outcome);
        Assert.NotNull(result.ActionResult);
        Assert.Equal(GameActionOutcome.StoryRequested, result.ActionResult!.Outcome);
        Assert.Equal("story_elder", result.ActionResult.TargetId);
        Assert.Equal(25, session.State.Currency.Silver);
        Assert.Contains("Silver spent: 5", result.Lines);
        Assert.Contains("Action: StoryRequested -> story_elder", result.Lines);
    }

    [Fact]
    public void Execute_FlowBlocked_DoesNotApplyEffects()
    {
        var session = CreateRuleSession(includeBrokenFlow: true);
        session.State.Currency.AddSilver(30);
        session.MudCommandService.EnterRoom("dojo");

        var result = session.MudCommandService.Execute("ask impostor");

        Assert.False(result.Success);
        Assert.Equal(MudCommandOutcome.Blocked, result.Outcome);
        Assert.Equal("Story segment 'missing_story' does not exist.", result.Message);
        Assert.Equal(30, session.State.Currency.Silver);
    }

    [Fact]
    public void ExecuteAction_BlockedEffectCostDoesNotMutateState()
    {
        var session = CreateRuleSession();
        session.State.Currency.AddSilver(10);
        session.InventoryService.AddItem("training_token", 2);
        session.MudCommandService.EnterRoom("dojo");

        var view = session.MudCommandService.GetCurrentRoomView();
        var action = Assert.Single(view!.Actions, candidate => candidate.Id == "interact:train:master");
        Assert.False(action.IsAvailable);
        Assert.Equal("Need tuition.", action.BlockedReason);

        var result = session.MudCommandService.ExecuteAction("interact:train:master");

        Assert.False(result.Success);
        Assert.Equal(MudCommandOutcome.Blocked, result.Outcome);
        Assert.Equal(10, session.State.Currency.Silver);
        Assert.True(session.State.Inventory.ContainsStack(session.ContentRepository.GetItem("training_token"), 2));
        Assert.False(session.State.Story.TryGetVariable("dojo_trained", out _));
    }

    [Fact]
    public void Execute_OneShotAction_DisablesAfterSuccessAndPersistsExecutionCount()
    {
        var session = CreateLifecycleSession();
        session.MudCommandService.EnterRoom("dojo");

        var result = session.MudCommandService.Execute("claim reward");

        Assert.True(result.Success);
        Assert.True(session.State.WorldInteractions.ActionStates.TryGetValue("mud:dojo|reward", out var state));
        Assert.Equal(1, state!.ExecutionCount);
        Assert.Null(state.NextAvailableAt);

        var view = session.MudCommandService.GetCurrentRoomView();
        var action = Assert.Single(view!.Actions, candidate => candidate.Id == "interact:claim:reward");
        Assert.False(action.IsAvailable);
        Assert.Equal("Reward already claimed.", action.BlockedReason);
        Assert.Contains("Uses: 1/1", action.PreviewLines);

        var repeat = session.MudCommandService.Execute("claim reward");

        Assert.False(repeat.Success);
        Assert.Equal(MudCommandOutcome.Blocked, repeat.Outcome);
        Assert.Equal("Reward already claimed.", repeat.Message);
        Assert.Equal(1, session.State.Currency.Silver);
        Assert.Equal(1, state.ExecutionCount);
    }

    [Fact]
    public void GetCurrentRoomView_HidesExhaustedActionWhenConfigured()
    {
        var session = CreateLifecycleSession();
        session.MudCommandService.EnterRoom("dojo");

        var result = session.MudCommandService.Execute("gather herb");

        Assert.True(result.Success);
        var view = session.MudCommandService.GetCurrentRoomView();
        Assert.DoesNotContain(view!.Actions, action => action.Id == "interact:gather:herb");

        var direct = session.MudCommandService.Execute("gather herb");

        Assert.False(direct.Success);
        Assert.Equal(MudCommandOutcome.Blocked, direct.Outcome);
        Assert.Equal("The herb has already been gathered.", direct.Message);
    }

    [Fact]
    public void Execute_CooldownAction_BlocksUntilClockPasses()
    {
        var session = CreateLifecycleSession();
        session.MudCommandService.EnterRoom("dojo");

        var first = session.MudCommandService.Execute("draw well");

        Assert.True(first.Success);
        Assert.Equal(1, session.State.Currency.Silver);
        Assert.True(session.State.WorldInteractions.ActionStates.TryGetValue("mud:dojo|well", out var state));
        Assert.Equal(1, state!.ExecutionCount);
        Assert.NotNull(state.NextAvailableAt);
        Assert.Equal(TimeSlot.Wu, state.NextAvailableAt!.TimeSlot);

        var blocked = session.MudCommandService.Execute("draw well");

        Assert.False(blocked.Success);
        Assert.Equal(MudCommandOutcome.Blocked, blocked.Outcome);
        Assert.Equal("The well needs time.", blocked.Message);
        Assert.Equal(1, session.State.Currency.Silver);
        Assert.Equal(1, state.ExecutionCount);

        session.State.Clock.AdvanceTimeSlots(1);
        Assert.False(session.MudCommandService.Execute("draw well").Success);

        session.State.Clock.AdvanceTimeSlots(1);
        var second = session.MudCommandService.Execute("draw well");

        Assert.True(second.Success);
        Assert.Equal(2, session.State.Currency.Silver);
        Assert.Equal(2, state.ExecutionCount);
    }

    [Fact]
    public void GetCurrentRoomView_HidesCooldownActionWhenConfigured()
    {
        var session = CreateLifecycleSession();
        session.MudCommandService.EnterRoom("dojo");

        var result = session.MudCommandService.Execute("gather mist");

        Assert.True(result.Success);
        var view = session.MudCommandService.GetCurrentRoomView();
        Assert.DoesNotContain(view!.Actions, action => action.Id == "interact:gather:mist");

        var direct = session.MudCommandService.Execute("gather mist");

        Assert.False(direct.Success);
        Assert.Equal("Mist is recovering.", direct.Message);
    }

    [Fact]
    public void Execute_FailedCondition_DoesNotIncrementExecutionCount()
    {
        var session = CreateLifecycleSession();
        session.MudCommandService.EnterRoom("dojo");

        var result = session.MudCommandService.Execute("unlock gate");

        Assert.False(result.Success);
        Assert.Equal("Need coins.", result.Message);
        Assert.False(session.State.WorldInteractions.ActionStates.ContainsKey("mud:dojo|locked_gate"));
        Assert.Equal(0, session.State.Currency.Gold);
    }

    [Fact]
    public void Execute_FlowBlocked_DoesNotIncrementExecutionCount()
    {
        var session = CreateLifecycleSession();
        session.MudCommandService.EnterRoom("dojo");

        var result = session.MudCommandService.Execute("ask impostor");

        Assert.False(result.Success);
        Assert.Equal("Story segment 'missing_story' does not exist.", result.Message);
        Assert.False(session.State.WorldInteractions.ActionStates.ContainsKey("mud:dojo|impostor"));
        Assert.Equal(0, session.State.Currency.Silver);
    }

    [Fact]
    public void ExecuteAction_HiddenAction_ReturnsBlockedForUnavailableAction()
    {
        var session = CreateLifecycleSession();
        session.MudCommandService.EnterRoom("dojo");
        Assert.True(session.MudCommandService.Execute("gather herb").Success);

        var result = session.MudCommandService.ExecuteAction("interact:gather:herb");

        Assert.False(result.Success);
        Assert.Equal(MudCommandOutcome.Blocked, result.Outcome);
        Assert.Equal("Action 'interact:gather:herb' is not available here.", result.Message);
    }

    [Fact]
    public void GetRooms_ProjectsWorldZonesWhenExplicitMudRoomsAreMissing()
    {
        var session = CreateWorldSession();

        var rooms = session.MudCommandService.GetRooms();

        Assert.Contains(rooms, room => room.Id == "fanchen_town" && room.Exits.Any(exit => exit.TargetRoomId == "central_shenzhou"));
        Assert.Contains(rooms, room => room.Id == "central_shenzhou" && room.Interactables.Any(item => item.Id == "npc_guard"));
    }

    [Fact]
    public void EnterRoom_WorldZoneSetsCurrentZoneAndMudRoom()
    {
        var session = CreateWorldSession();

        var result = session.MudCommandService.EnterRoom("fanchen_town");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.RoomChanged, result.Outcome);
        Assert.Equal("fanchen_town", session.State.MudSession.CurrentRoomId);
        Assert.Equal("fanchen_town", session.WorldMapService.CurrentZoneId);
        Assert.Contains("Room: Fanchen Town", result.Lines);
        Assert.Contains("Exits: central_shenzhou", result.Lines);
    }

    [Fact]
    public void Execute_GoProjectedWorldZone_TravelsThroughWorldMapService()
    {
        var session = CreateWorldSession();
        session.MudCommandService.EnterRoom("fanchen_town");

        var result = session.MudCommandService.Execute("go central_shenzhou");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.RoomChanged, result.Outcome);
        Assert.Equal("central_shenzhou", session.State.MudSession.CurrentRoomId);
        Assert.Equal("central_shenzhou", session.WorldMapService.CurrentZoneId);
        Assert.Contains("central_shenzhou", session.WorldMapService.UnlockedZoneIds);
    }

    [Fact]
    public void Execute_TalkProjectedWorldNpc_DisplaysNpcDescription()
    {
        var session = CreateWorldSession();
        session.MudCommandService.EnterRoom("central_shenzhou");

        var result = session.MudCommandService.Execute("talk guard");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.Displayed, result.Outcome);
        Assert.Contains("Gate Guard", result.Lines);
        Assert.Contains("Watches the road.", result.Lines);
        Assert.Contains("Level: 12", result.Lines);
    }

    [Fact]
    public void Execute_FightProjectedWorldNpc_DispatchesBoundBattle()
    {
        var battle = new BattleDefinition
        {
            Id = "guard_battle",
            Name = "Guard Battle",
            MapId = "sample_map",
            Participants = [],
            RandomParticipants = [],
        };
        var binding = new WorldNpcBattleDefinition
        {
            NpcId = "npc_guard",
            BattleId = "guard_battle",
            Description = "The guard draws his blade.",
        };
        var session = CreateWorldSession(battles: [battle], worldNpcBattles: [binding]);
        session.MudCommandService.EnterRoom("central_shenzhou");

        var result = session.MudCommandService.Execute("fight guard");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.ActionDispatched, result.Outcome);
        Assert.NotNull(result.ActionResult);
        Assert.Equal(GameActionOutcome.BattleRequested, result.ActionResult!.Outcome);
        Assert.Equal("guard_battle", result.ActionResult.TargetId);
        Assert.NotNull(result.ActionResult.FlowRequest);
        Assert.Equal(InteractionFlowKind.Battle, result.ActionResult.FlowRequest!.Kind);
        Assert.Equal("guard_battle", result.ActionResult.FlowRequest.TargetId);
        Assert.Contains("Action: BattleRequested -> guard_battle", result.Lines);
    }

    [Fact]
    public void GetCurrentRoomView_ProjectsWorldNpcTalkAndFightActions()
    {
        var session = CreateWorldSession();
        session.MudCommandService.EnterRoom("central_shenzhou");

        var view = session.MudCommandService.GetCurrentRoomView();

        Assert.NotNull(view);
        Assert.Equal("central_shenzhou", view!.Id);
        Assert.Contains(view.Actions, action =>
            action.Id == "interact:talk:npc_guard" &&
            action.Kind == MudActionKinds.Interact &&
            action.TargetId == "npc_guard" &&
            action.CommandLine == "talk npc_guard");
        Assert.Contains(view.Actions, action =>
            action.Id == "fight:npc_guard" &&
            action.Kind == MudActionKinds.Battle &&
            action.TargetId == "npc_guard" &&
            action.FlowType == InteractionFlowTypes.Battle &&
            action.CommandLine == "fight npc_guard");

        var fight = Assert.Single(view.Actions, action => action.Id == "fight:npc_guard");
        Assert.False(fight.IsAvailable);
        Assert.Equal("NPC 'npc_guard' level 12 has no encounter rule.", fight.BlockedReason);
    }

    [Fact]
    public void ExecuteAction_FightProjectedWorldNpc_DispatchesBoundBattle()
    {
        var battle = new BattleDefinition
        {
            Id = "guard_battle",
            Name = "Guard Battle",
            MapId = "sample_map",
            Participants = [],
            RandomParticipants = [],
        };
        var binding = new WorldNpcBattleDefinition
        {
            NpcId = "npc_guard",
            BattleId = "guard_battle",
            Description = "The guard draws his blade.",
        };
        var session = CreateWorldSession(battles: [battle], worldNpcBattles: [binding]);
        session.MudCommandService.EnterRoom("central_shenzhou");

        var view = session.MudCommandService.GetCurrentRoomView();
        var fight = Assert.Single(view!.Actions, action => action.Id == "fight:npc_guard");
        Assert.True(fight.IsAvailable);
        Assert.Equal("guard_battle", fight.FlowTargetId);

        var result = session.MudCommandService.ExecuteAction("fight:npc_guard");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.ActionDispatched, result.Outcome);
        Assert.NotNull(result.ActionResult);
        Assert.Equal(GameActionOutcome.BattleRequested, result.ActionResult!.Outcome);
        Assert.Equal("guard_battle", result.ActionResult.TargetId);
    }

    [Fact]
    public void Execute_FightProjectedWorldNpcWithoutBinding_ReturnsBlocked()
    {
        var session = CreateWorldSession();
        session.MudCommandService.EnterRoom("central_shenzhou");

        var result = session.MudCommandService.Execute("fight guard");

        Assert.False(result.Success);
        Assert.Equal(MudCommandOutcome.Blocked, result.Outcome);
        Assert.Null(result.ActionResult);
        Assert.Contains("NPC 'npc_guard' level 12 has no encounter rule.", result.Lines);
    }

    [Fact]
    public void Execute_FightProjectedWorldNpcWithoutBinding_GeneratesEncounterFromRule()
    {
        var rule = new WorldNpcEncounterRuleDefinition
        {
            Id = "level_1_20",
            MinNpcLevel = 1,
            MaxNpcLevel = 20,
            MapId = "sample_map",
            PlayerParticipants =
            [
                new BattleParticipantDefinition
                {
                    Position = new GridPosition(2, 1),
                    Team = 1,
                    Facing = 1,
                    PartyIndex = 0,
                },
            ],
            Enemies =
            [
                new WorldNpcEncounterEnemyDefinition
                {
                    Position = new GridPosition(8, 1),
                    Team = 2,
                    Facing = 0,
                    Tier = 1,
                    NameFormat = "{npcName} Lv{npcLevel}",
                },
            ],
        };
        var session = CreateWorldSession(worldNpcEncounterRules: [rule]);
        session.MudCommandService.EnterRoom("central_shenzhou");

        var result = session.MudCommandService.Execute("fight guard");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.ActionDispatched, result.Outcome);
        Assert.NotNull(result.ActionResult);
        Assert.Equal(GameActionOutcome.BattleRequested, result.ActionResult!.Outcome);
        Assert.NotNull(result.ActionResult.GeneratedBattle);
        Assert.NotNull(result.ActionResult.FlowRequest);
        Assert.Equal(InteractionFlowKind.Battle, result.ActionResult.FlowRequest!.Kind);
        Assert.Equal("world_npc_npc_guard", result.ActionResult.GeneratedBattle!.Id);
        Assert.Equal("world_npc_npc_guard", result.ActionResult.FlowRequest.TargetId);
        Assert.Equal("Gate Guard", result.ActionResult.GeneratedBattle.Name);
        var enemy = Assert.Single(result.ActionResult.GeneratedBattle.RandomParticipants);
        Assert.Equal("Gate Guard Lv12", enemy.Name);
        Assert.Equal(1, enemy.Tier);
    }

    [Fact]
    public void Execute_ExploreProjectedWorldRoom_TriggersWorldEvent()
    {
        var session = CreateWorldSession();
        session.MudCommandService.EnterRoom("fanchen_town");
        session.EventEngineService.EventPool.Clear();
        session.EventEngineService.EventPool.Add(new(
            "event_market",
            "Market News",
            "A rumor spreads through the streets.",
            Game.Core.Event.EventTrigger.OnTravel,
            Weight: 100));

        var result = session.MudCommandService.Execute("explore");

        Assert.True(result.Success);
        Assert.Equal(MudCommandOutcome.Displayed, result.Outcome);
        Assert.Contains("Market News", result.Lines);
        Assert.True(session.EventEngineService.HasTriggered("event_market"));
    }

    [Fact]
    public void ContentWorldData_ProjectsIntoMudRooms()
    {
        var session = CreateWorldSession();

        var rooms = session.MudCommandService.GetRooms();

        Assert.Contains(rooms, room => room.Id == "fanchen_town");
        Assert.Contains(rooms, room => room.Id == "central_shenzhou");
        session.MudCommandService.EnterRoom("fanchen_town");
        Assert.True(session.MudCommandService.Execute("go central_shenzhou").Success);
        Assert.True(session.MudCommandService.Execute("talk guard").Success);
    }

    private static GameSession CreateSession()
    {
        var storyScript = new StoryScript(1, [new Segment("story_guard", [])]);
        var rooms = new[]
        {
            new MudRoomDefinition
            {
                Id = "crossroad",
                Name = "Crossroad",
                Description = "A stone road splits here.",
                Exits =
                [
                    new MudExitDefinition
                    {
                        Direction = "north",
                        TargetRoomId = "gate",
                        Aliases = ["n"],
                    },
                ],
                Interactables =
                [
                    new MudInteractableDefinition
                    {
                        Id = "guard",
                        Name = "Gate Guard",
                        Command = "talk",
                        Description = "A watchful guard blocks the road.",
                        Aliases = ["gate guard"],
                        Flow = new InteractionFlowDefinition
                        {
                            Type = InteractionFlowTypes.Story,
                            TargetId = "story_guard",
                            Message = "The guard stops you.",
                        },
                    },
                ],
            },
            new MudRoomDefinition
            {
                Id = "gate",
                Name = "Gate",
                Description = "The city gate stands open.",
                Exits =
                [
                    new MudExitDefinition
                    {
                        Direction = "south",
                        TargetRoomId = "crossroad",
                        Aliases = ["s"],
                    },
                ],
            },
        };
        var repository = TestContentFactory.CreateRepository(storyScripts: [storyScript], mudRooms: rooms);
        return new GameSession(new GameState(), repository);
    }

    private static GameSession CreateRuleSession(
        bool includeStoryFlow = false,
        bool includeBrokenFlow = false)
    {
        var storyScripts = includeStoryFlow
            ? new[] { new StoryScript(1, [new Segment("story_elder", [])]) }
            : [];
        var interactables = new List<MudInteractableDefinition>
        {
            new()
            {
                Id = "master",
                Name = "Training Master",
                Command = "train",
                Conditions =
                [
                    new MudActionConditionDefinition
                    {
                        Type = MudActionConditionTypes.HasSilver,
                        Amount = 20,
                        Message = "Need tuition.",
                    },
                    new MudActionConditionDefinition
                    {
                        Type = MudActionConditionTypes.HasItem,
                        TargetId = "training_token",
                        Quantity = 2,
                    },
                    new MudActionConditionDefinition
                    {
                        Type = MudActionConditionTypes.MissingStoryFlag,
                        TargetId = "dojo_trained",
                    },
                    new MudActionConditionDefinition
                    {
                        Type = MudActionConditionTypes.TimeSlot,
                        TimeSlots = [TimeSlot.Chen],
                    },
                ],
                Effects =
                [
                    new MudActionEffectDefinition
                    {
                        Type = MudActionEffectTypes.SpendSilver,
                        Amount = 20,
                    },
                    new MudActionEffectDefinition
                    {
                        Type = MudActionEffectTypes.RemoveItem,
                        TargetId = "training_token",
                        Quantity = 2,
                    },
                    new MudActionEffectDefinition
                    {
                        Type = MudActionEffectTypes.AddGold,
                        Amount = 1,
                    },
                    new MudActionEffectDefinition
                    {
                        Type = MudActionEffectTypes.AddItem,
                        TargetId = "practice_note",
                    },
                    new MudActionEffectDefinition
                    {
                        Type = MudActionEffectTypes.AdvanceTime,
                        TimeSlots = 2,
                    },
                    new MudActionEffectDefinition
                    {
                        Type = MudActionEffectTypes.SetStoryFlag,
                        TargetId = "dojo_trained",
                    },
                    new MudActionEffectDefinition
                    {
                        Type = MudActionEffectTypes.Journal,
                        Text = "Completed a training session.",
                    },
                ],
            },
        };

        if (includeStoryFlow)
        {
            interactables.Add(new MudInteractableDefinition
            {
                Id = "elder",
                Name = "Dojo Elder",
                Command = "ask",
                Effects =
                [
                    new MudActionEffectDefinition
                    {
                        Type = MudActionEffectTypes.SpendSilver,
                        Amount = 5,
                    },
                ],
                Flow = new InteractionFlowDefinition
                {
                    Type = InteractionFlowTypes.Story,
                    TargetId = "story_elder",
                },
            });
        }

        if (includeBrokenFlow)
        {
            interactables.Add(new MudInteractableDefinition
            {
                Id = "impostor",
                Name = "Dojo Impostor",
                Command = "ask",
                Effects =
                [
                    new MudActionEffectDefinition
                    {
                        Type = MudActionEffectTypes.SpendSilver,
                        Amount = 5,
                    },
                ],
                Flow = new InteractionFlowDefinition
                {
                    Type = InteractionFlowTypes.Story,
                    TargetId = "missing_story",
                },
            });
        }

        var rooms = new[]
        {
            new MudRoomDefinition
            {
                Id = "dojo",
                Name = "Dojo",
                Interactables = interactables,
            },
        };
        var items = new[]
        {
            CreateNormalItem("training_token"),
            CreateNormalItem("practice_note"),
        };
        var repository = TestContentFactory.CreateRepository(
            storyScripts: storyScripts,
            mudRooms: rooms,
            items: items);
        return new GameSession(new GameState(), repository);
    }

    private static GameSession CreateLifecycleSession()
    {
        var rooms = new[]
        {
            new MudRoomDefinition
            {
                Id = "dojo",
                Name = "Dojo",
                Interactables =
                [
                    new MudInteractableDefinition
                    {
                        Id = "reward",
                        Name = "Reward Chest",
                        Command = "claim",
                        Execution = new InteractionExecutionPolicyDefinition
                        {
                            MaxExecutions = 1,
                            ExhaustedMessage = "Reward already claimed.",
                        },
                        Effects =
                        [
                            new MudActionEffectDefinition
                            {
                                Type = MudActionEffectTypes.AddSilver,
                                Amount = 1,
                            },
                        ],
                    },
                    new MudInteractableDefinition
                    {
                        Id = "herb",
                        Name = "Rare Herb",
                        Command = "gather",
                        Execution = new InteractionExecutionPolicyDefinition
                        {
                            MaxExecutions = 1,
                            ExhaustedBehavior = InteractionExecutionBehaviors.Hide,
                            ExhaustedMessage = "The herb has already been gathered.",
                        },
                        Effects =
                        [
                            new MudActionEffectDefinition
                            {
                                Type = MudActionEffectTypes.AddGold,
                                Amount = 1,
                            },
                        ],
                    },
                    new MudInteractableDefinition
                    {
                        Id = "well",
                        Name = "Training Well",
                        Command = "draw",
                        Execution = new InteractionExecutionPolicyDefinition
                        {
                            CooldownTimeSlots = 2,
                            CooldownMessage = "The well needs time.",
                        },
                        Effects =
                        [
                            new MudActionEffectDefinition
                            {
                                Type = MudActionEffectTypes.AddSilver,
                                Amount = 1,
                            },
                        ],
                    },
                    new MudInteractableDefinition
                    {
                        Id = "mist",
                        Name = "Spirit Mist",
                        Command = "gather",
                        Execution = new InteractionExecutionPolicyDefinition
                        {
                            CooldownTimeSlots = 2,
                            CooldownBehavior = InteractionExecutionBehaviors.Hide,
                            CooldownMessage = "Mist is recovering.",
                        },
                        Effects =
                        [
                            new MudActionEffectDefinition
                            {
                                Type = MudActionEffectTypes.AddGold,
                                Amount = 1,
                            },
                        ],
                    },
                    new MudInteractableDefinition
                    {
                        Id = "locked_gate",
                        Name = "Locked Gate",
                        Command = "unlock",
                        Aliases = ["gate"],
                        Execution = new InteractionExecutionPolicyDefinition
                        {
                            MaxExecutions = 1,
                        },
                        Conditions =
                        [
                            new MudActionConditionDefinition
                            {
                                Type = MudActionConditionTypes.HasSilver,
                                Amount = 10,
                                Message = "Need coins.",
                            },
                        ],
                        Effects =
                        [
                            new MudActionEffectDefinition
                            {
                                Type = MudActionEffectTypes.AddGold,
                                Amount = 1,
                            },
                        ],
                    },
                    new MudInteractableDefinition
                    {
                        Id = "impostor",
                        Name = "Dojo Impostor",
                        Command = "ask",
                        Execution = new InteractionExecutionPolicyDefinition
                        {
                            MaxExecutions = 1,
                        },
                        Effects =
                        [
                            new MudActionEffectDefinition
                            {
                                Type = MudActionEffectTypes.AddSilver,
                                Amount = 1,
                            },
                        ],
                        Flow = new InteractionFlowDefinition
                        {
                            Type = InteractionFlowTypes.Story,
                            TargetId = "missing_story",
                        },
                    },
                ],
            },
        };
        var repository = TestContentFactory.CreateRepository(mudRooms: rooms);
        return new GameSession(new GameState(), repository);
    }

    private static GameSession CreateWorldSession(
        IEnumerable<BattleDefinition>? battles = null,
        IEnumerable<WorldNpcBattleDefinition>? worldNpcBattles = null,
        IEnumerable<WorldNpcEncounterRuleDefinition>? worldNpcEncounterRules = null)
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository(
            battles: battles,
            worldNpcBattles: worldNpcBattles,
            worldNpcEncounterRules: worldNpcEncounterRules,
            worldZones:
            [
                new WorldZoneDefinition
                {
                    Id = "fanchen_town",
                    Name = "Fanchen Town",
                    Type = ZoneType.City,
                    Tier = 1,
                    Connects = ["central_shenzhou"],
                },
                new WorldZoneDefinition
                {
                    Id = "central_shenzhou",
                    Name = "Central Shenzhou",
                    Type = ZoneType.City,
                    Tier = 2,
                    Connects = ["fanchen_town"],
                },
            ],
            worldNpcs:
            [
                new WorldNpcDefinition
                {
                    Id = "npc_guard",
                    Name = "Gate Guard",
                    ZoneId = "central_shenzhou",
                    Description = "Watches the road.",
                    Level = 12,
                },
            ]));
        return session;
    }

    private static NormalItemDefinition CreateNormalItem(string id) =>
        new()
        {
            Id = id,
            Name = id,
            Type = ItemType.Consumable,
        };
}
