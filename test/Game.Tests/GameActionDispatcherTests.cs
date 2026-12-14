using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;

namespace Game.Tests;

public sealed class GameActionDispatcherTests
{
    [Fact]
    public void Dispatch_EnterMapAction_ReturnsMapChangedResult()
    {
        var worldMap = CreateMap(
            "world",
            MapKind.Large,
            CreateLocation("village", position: new MapPosition(10, 20)));
        var repository = TestContentFactory.CreateRepository(maps: [worldMap]);
        var state = new GameState();
        var session = new GameSession(state, repository);

        var result = session.GameActionDispatcher.Dispatch(new EnterMapAction("world"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.MapChanged, result.Outcome);
        Assert.Equal("world", result.TargetId);
        Assert.Equal("world", state.Location.CurrentMapId);
        Assert.NotNull(result.MapEnterResult);
        Assert.Equal("world", result.MapEnterResult!.Map.Id);
        Assert.Null(result.MapInteractionResult);
    }

    [Fact]
    public void Dispatch_InteractMapLocationAction_UsesMapRulesAndReturnsStoryRequest()
    {
        var worldMap = CreateMap(
            "world",
            MapKind.Large,
            CreateLocation(
                "village",
                position: new MapPosition(30, 40),
                events:
                [
                    new MapEventDefinition
                    {
                        Type = "story",
                        TargetId = "story_intro",
                        Probability = 100,
                        Description = "story at village",
                    },
                ]));
        var repository = TestContentFactory.CreateRepository(maps: [worldMap]);
        var state = new GameState();
        state.Location.SetLargeMapPosition("world", MapPosition.Zero);
        var session = new GameSession(state, repository);
        session.GameActionDispatcher.Dispatch(new EnterMapAction("world"));

        var result = session.GameActionDispatcher.Dispatch(new InteractMapLocationAction("world", "village"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.StoryRequested, result.Outcome);
        Assert.Equal("story_intro", result.TargetId);
        Assert.Equal("story at village", result.Message);
        Assert.NotNull(result.FlowRequest);
        Assert.Equal(InteractionFlowKind.Story, result.FlowRequest!.Kind);
        Assert.Equal(InteractionFlowTypes.Story, result.FlowRequest.Type);
        Assert.Equal("story_intro", result.FlowRequest.TargetId);
        Assert.Equal(6, result.ConsumedTimeSlots);
        Assert.Equal(TimeSlot.Xu, state.Clock.TimeSlot);
        Assert.Equal(new MapPosition(30, 40), state.Location.GetLargeMapPosition("world"));
        Assert.NotNull(result.MapInteractionResult);
        Assert.Equal(MapService.MapInteractionOutcome.StoryRequested, result.MapInteractionResult!.Outcome);
    }

    [Fact]
    public void Dispatch_InteractMapLocationAction_ReturnsMapChangedWhenEventTransitionsMap()
    {
        var worldMap = CreateMap(
            "world",
            MapKind.Large,
            CreateLocation(
                "village",
                position: new MapPosition(30, 40),
                events:
                [
                    new MapEventDefinition
                    {
                        Type = "map",
                        TargetId = "inn",
                        Probability = 100,
                    },
                ]));
        var innMap = CreateMap(
            "inn",
            MapKind.Small,
            CreateLocation("keeper"));
        var repository = TestContentFactory.CreateRepository(maps: [worldMap, innMap]);
        var state = new GameState();
        state.Location.SetLargeMapPosition("world", MapPosition.Zero);
        var session = new GameSession(state, repository);
        session.GameActionDispatcher.Dispatch(new EnterMapAction("world"));

        var result = session.GameActionDispatcher.Dispatch(new InteractMapLocationAction("world", "village"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.MapChanged, result.Outcome);
        Assert.Equal("inn", result.TargetId);
        Assert.Equal("inn", state.Location.CurrentMapId);
        Assert.NotNull(result.MapEnterResult);
        Assert.Equal("inn", result.MapEnterResult!.Map.Id);
        Assert.NotNull(result.MapInteractionResult);
        Assert.Same(result.MapEnterResult, result.MapInteractionResult!.EnterResult);
    }

    [Fact]
    public void Dispatch_InteractMapLocationAction_WithEventIndex_UsesSelectedDisplayedEvent()
    {
        var map = CreateMap(
            "inn",
            MapKind.Small,
            CreateLocation(
                "keeper",
                events:
                [
                    new MapEventDefinition
                    {
                        Type = "story",
                        TargetId = "story_first",
                        Probability = 100,
                    },
                    new MapEventDefinition
                    {
                        Type = "shop",
                        TargetId = "shop_second",
                        Probability = 100,
                    },
                ]));
        var repository = TestContentFactory.CreateRepository(maps: [map]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(new InteractMapLocationAction("inn", "keeper", 1));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.ShopRequested, result.Outcome);
        Assert.Equal("shop_second", result.TargetId);
        Assert.NotNull(result.FlowRequest);
        Assert.Equal(InteractionFlowKind.Shop, result.FlowRequest!.Kind);
        Assert.Equal("shop_second", result.FlowRequest.TargetId);
        Assert.NotNull(result.MapInteractionResult);
        Assert.Equal(MapService.MapInteractionOutcome.ShopRequested, result.MapInteractionResult!.Outcome);
    }

    [Fact]
    public void Dispatch_InteractMapLocationAction_UsesStandardChestFlowType()
    {
        var map = CreateMap(
            "inn",
            MapKind.Small,
            CreateLocation(
                "chest",
                events:
                [
                    new MapEventDefinition
                    {
                        Type = InteractionFlowTypes.Chest,
                        Probability = 100,
                    },
                ]));
        var repository = TestContentFactory.CreateRepository(maps: [map]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(new InteractMapLocationAction("inn", "chest"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.ChestRequested, result.Outcome);
        Assert.NotNull(result.FlowRequest);
        Assert.Equal(InteractionFlowKind.Chest, result.FlowRequest!.Kind);
        Assert.Equal(InteractionFlowTypes.Chest, result.FlowRequest.Type);
    }

    [Fact]
    public void Dispatch_RequestBattleAction_ResolvesEncounterToBattle()
    {
        var battle = CreateBattle("battle_bandits");
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            Name = "Gate Ambush",
            BattleId = "battle_bandits",
        };
        var repository = TestContentFactory.CreateRepository(
            battles: [battle],
            battleEncounters: [encounter]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(
            new RequestBattleAction("encounter_gate", "Bandits appear."));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.BattleRequested, result.Outcome);
        Assert.Equal("battle_bandits", result.TargetId);
        Assert.Equal("battle_bandits", result.BattleId);
        Assert.Equal("encounter_gate", result.BattleEncounterId);
        Assert.NotNull(result.BattleEncounterRequest);
        Assert.Same(encounter, result.BattleEncounterRequest!.Encounter);
        Assert.Same(battle, result.BattleEncounterRequest.Battle);
        Assert.Equal("Bandits appear.", result.Message);
        Assert.NotNull(result.FlowRequest);
        Assert.Equal(InteractionFlowKind.Battle, result.FlowRequest!.Kind);
        Assert.Equal(InteractionFlowTypes.Battle, result.FlowRequest.Type);
        Assert.Equal("encounter_gate", result.FlowRequest.TargetId);
        Assert.Equal("Bandits appear.", result.FlowRequest.Message);
    }

    [Fact]
    public void Dispatch_RequestBattleAction_ResolvesDefaultEncounterForBattleId()
    {
        var battle = CreateBattle("battle_bandits");
        var repository = TestContentFactory.CreateRepository(battles: [battle]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(new RequestBattleAction("battle_bandits"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.BattleRequested, result.Outcome);
        Assert.Equal("battle_bandits", result.TargetId);
        Assert.Equal("battle_bandits", result.BattleId);
        Assert.Equal("battle_bandits", result.BattleEncounterId);
        Assert.NotNull(result.FlowRequest);
        Assert.Equal("battle_bandits", result.FlowRequest!.TargetId);
    }

    [Fact]
    public void Dispatch_InteractMapLocationAction_ResolvesBattleFlowToEncounter()
    {
        var battle = CreateBattle("battle_bandits");
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = "battle_bandits",
        };
        var map = CreateMap(
            "world",
            MapKind.Small,
            CreateLocation(
                "gate",
                events:
                [
                    new MapEventDefinition
                    {
                        Type = InteractionFlowTypes.Battle,
                        TargetId = "encounter_gate",
                        Probability = 100,
                        Description = "Bandits appear.",
                    },
                ]));
        var repository = TestContentFactory.CreateRepository(
            maps: [map],
            battles: [battle],
            battleEncounters: [encounter]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(
            new InteractMapLocationAction("world", "gate"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.BattleRequested, result.Outcome);
        Assert.Equal("battle_bandits", result.TargetId);
        Assert.Equal("battle_bandits", result.BattleId);
        Assert.Equal("encounter_gate", result.BattleEncounterId);
        Assert.NotNull(result.MapInteractionResult);
        Assert.NotNull(result.FlowRequest);
        Assert.Equal(InteractionFlowKind.Battle, result.FlowRequest!.Kind);
        Assert.Equal("encounter_gate", result.FlowRequest.TargetId);
    }

    [Fact]
    public void Dispatch_EnterWorldLocationAction_RoutesMapLocationThroughCatalog()
    {
        var map = CreateMap(
            "world",
            MapKind.Large,
            CreateLocation("village", position: new MapPosition(10, 20)));
        var repository = TestContentFactory.CreateRepository(maps: [map]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(
            new EnterWorldLocationAction("map-location:world/village"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.MapChanged, result.Outcome);
        Assert.Equal("world", result.TargetId);
        Assert.Equal("world", session.State.Location.CurrentMapId);
    }

    [Fact]
    public void Dispatch_InteractWorldLocationAction_RoutesMapEventThroughCatalog()
    {
        var map = CreateMap(
            "world",
            MapKind.Small,
            CreateLocation(
                "gate",
                events:
                [
                    new MapEventDefinition
                    {
                        Type = InteractionFlowTypes.Story,
                        TargetId = "story_gate",
                        Probability = 100,
                        Description = "Gate story.",
                    },
                ]));
        var repository = TestContentFactory.CreateRepository(maps: [map]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(
            new InteractWorldLocationAction("map-event:world/gate/0"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.StoryRequested, result.Outcome);
        Assert.Equal("story_gate", result.TargetId);
        Assert.NotNull(result.MapInteractionResult);
        Assert.Equal(MapService.MapInteractionOutcome.StoryRequested, result.MapInteractionResult!.Outcome);
    }

    [Fact]
    public void Dispatch_InteractWorldLocationAction_RoutesMudInteractableThroughCatalog()
    {
        var storyScript = new Game.Core.Story.StoryScript(
            1,
            [new Game.Core.Story.Segment("story_guard", [])]);
        var room = new MudRoomDefinition
        {
            Id = "crossroad",
            Name = "Crossroad",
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
                        Message = "The guard stops you.",
                    },
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            mudRooms: [room],
            storyScripts: [storyScript]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(
            new InteractWorldLocationAction("mud-interactable:crossroad/guard"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.StoryRequested, result.Outcome);
        Assert.Equal("story_guard", result.TargetId);
        Assert.Equal("crossroad", session.State.MudSession.CurrentRoomId);
    }

    [Fact]
    public void Dispatch_EnterWorldLocationAction_RoutesWorldZoneThroughCatalog()
    {
        var repository = TestContentFactory.CreateRepository(
            worldZones:
            [
                new WorldZoneDefinition
                {
                    Id = "fanchen_town",
                    Name = "Fanchen Town",
                    Type = ZoneType.City,
                },
            ]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(
            new EnterWorldLocationAction("world-zone:fanchen_town"));

        Assert.True(result.Success);
        Assert.Equal(GameActionOutcome.Completed, result.Outcome);
        Assert.Equal("fanchen_town", result.TargetId);
        Assert.Equal("fanchen_town", session.State.MudSession.CurrentRoomId);
    }

    [Fact]
    public void Dispatch_InteractMapLocationAction_ReturnsBlockedForUnavailableLocation()
    {
        var map = CreateMap(
            "inn",
            MapKind.Small,
            CreateLocation("keeper"));
        var repository = TestContentFactory.CreateRepository(maps: [map]);
        var session = new GameSession(new GameState(), repository);

        var result = session.GameActionDispatcher.Dispatch(new InteractMapLocationAction("inn", "keeper"));

        Assert.False(result.Success);
        Assert.Equal(GameActionOutcome.Blocked, result.Outcome);
        Assert.Equal("Map location 'keeper' is not available.", result.Message);
        Assert.Null(result.TargetId);
        Assert.Null(result.MapEnterResult);
        Assert.NotNull(result.MapInteractionResult);
        Assert.Equal(MapService.MapInteractionOutcome.Blocked, result.MapInteractionResult!.Outcome);
    }

    private static MapDefinition CreateMap(string id, MapKind kind, params MapLocationDefinition[] locations) =>
        new()
        {
            Id = id,
            Name = id,
            Kind = kind,
            Locations = locations,
        };

    private static MapLocationDefinition CreateLocation(
        string id,
        MapPosition? position = null,
        IReadOnlyList<MapEventDefinition>? events = null) =>
        new()
        {
            Id = id,
            Name = id,
            Position = position,
            Events = events ?? [],
        };

    private static BattleDefinition CreateBattle(string id) =>
        new()
        {
            Id = id,
            Name = id,
            MapId = "test_map",
            Participants = [],
            RandomParticipants = [],
        };
}
