using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class WorldLocationProjectionServiceTests
{
    [Fact]
    public void BuildProjection_UnifiesMapsMudRoomsWorldZonesAndInteractions()
    {
        var battle = CreateBattle("battle_guard", "battle_map");
        var session = CreateSession(
            maps:
            [
                new MapDefinition
                {
                    Id = "world_map",
                    Name = "World Map",
                    Description = "Surface route.",
                    Locations =
                    [
                        new MapLocationDefinition
                        {
                            Id = "gate",
                            Name = "Gate",
                            Description = "A city gate.",
                            Events =
                            [
                                new MapEventDefinition
                                {
                                    Type = InteractionFlowTypes.Story,
                                    TargetId = "story_gate",
                                    Description = "Meet the gate guard.",
                                },
                            ],
                        },
                    ],
                },
                new MapDefinition
                {
                    Id = "battle_map",
                    Name = "Battle Map",
                },
            ],
            mudRooms:
            [
                new MudRoomDefinition
                {
                    Id = "room_start",
                    Name = "Start Room",
                    Description = "A quiet road.",
                    Exits =
                    [
                        new MudExitDefinition
                        {
                            Direction = "east",
                            TargetRoomId = "zone_city",
                            Label = "City",
                        },
                    ],
                    Interactables =
                    [
                        new MudInteractableDefinition
                        {
                            Id = "well",
                            Name = "Old Well",
                            Command = "draw",
                            Description = "A usable well.",
                            Effects =
                            [
                                new MudActionEffectDefinition
                                {
                                    Type = MudActionEffectTypes.AdvanceTime,
                                    TimeSlots = 2,
                                },
                            ],
                        },
                    ],
                },
            ],
            worldZones:
            [
                new WorldZoneDefinition
                {
                    Id = "zone_city",
                    Name = "City",
                    Type = ZoneType.City,
                    Tier = 1,
                    Connects = ["zone_wild"],
                },
                new WorldZoneDefinition
                {
                    Id = "zone_wild",
                    Name = "Wild",
                    Type = ZoneType.Wild,
                    Tier = 2,
                    Connects = ["zone_city"],
                },
            ],
            worldNpcs:
            [
                new WorldNpcDefinition
                {
                    Id = "npc_guard",
                    Name = "Guard",
                    ZoneId = "zone_city",
                    Description = "Watches the road.",
                    Level = 5,
                },
            ],
            worldNpcBattles:
            [
                new WorldNpcBattleDefinition
                {
                    NpcId = "npc_guard",
                    BattleId = battle.Id,
                },
            ],
            battles: [battle],
            storyScripts: [new StoryScript(1, [new Segment("story_gate", [])])]);

        var report = session.WorldLocationProjectionService.BuildProjection();

        Assert.Equal(6, report.LocationCount);
        Assert.Equal(4, report.InteractionCount);
        Assert.Equal(4, report.ConnectionCount);
        Assert.Equal(2, report.MapCount);
        Assert.Equal(1, report.MapLocationCount);
        Assert.Equal(1, report.MudRoomCount);
        Assert.Equal(2, report.WorldZoneCount);

        var map = Assert.Single(report.Locations, location => location.Id == "map:world_map");
        Assert.Equal(WorldLocationSourceKinds.Map, map.SourceKind);
        Assert.Contains(map.Connections, connection =>
            connection.Kind == WorldLocationConnectionKinds.MapContainsLocation &&
            connection.TargetLocationId == "map-location:world_map/gate");

        var mapPoint = Assert.Single(report.Locations, location => location.Id == "map-location:world_map/gate");
        Assert.Equal("map:world_map", mapPoint.ParentLocationId);
        var mapEvent = Assert.Single(mapPoint.Interactions);
        Assert.Equal(WorldInteractionSourceKinds.MapEvent, mapEvent.SourceKind);
        Assert.Equal(WorldInteractionProjectionKinds.MapEvent, mapEvent.Kind);
        Assert.Equal(InteractionFlowTypes.Story, mapEvent.FlowType);
        Assert.Equal("story_gate", mapEvent.FlowTargetId);

        var mudRoom = Assert.Single(report.Locations, location => location.Id == "mud:room_start");
        Assert.Contains(mudRoom.Connections, connection =>
            connection.Kind == WorldLocationConnectionKinds.MudExit &&
            connection.TargetLocationId == "world-zone:zone_city");
        var mudInteraction = Assert.Single(mudRoom.Interactions);
        Assert.Equal(WorldInteractionSourceKinds.MudInteractable, mudInteraction.SourceKind);
        Assert.Equal(WorldInteractionProjectionKinds.Effect, mudInteraction.Kind);
        Assert.Equal("draw", mudInteraction.Command);
        Assert.Equal(2, mudInteraction.ConsumedTimeSlots);

        var city = Assert.Single(report.Locations, location => location.Id == "world-zone:zone_city");
        Assert.Contains(city.Connections, connection =>
            connection.Kind == WorldLocationConnectionKinds.WorldZoneConnection &&
            connection.TargetLocationId == "world-zone:zone_wild");
        Assert.Contains(city.Interactions, interaction =>
            interaction.Id == "world-npc-talk:zone_city/npc_guard" &&
            interaction.Kind == WorldInteractionProjectionKinds.Npc &&
            interaction.Command == "talk");
        Assert.Contains(city.Interactions, interaction =>
            interaction.Id == "world-npc-battle:zone_city/npc_guard" &&
            interaction.Kind == WorldInteractionProjectionKinds.Battle &&
            interaction.Command == "fight" &&
            interaction.FlowType == InteractionFlowTypes.Battle &&
            interaction.FlowTargetId == "battle_guard");
    }

    [Fact]
    public void BuildCatalog_UsesStableCoreLocationDefinitions()
    {
        var session = CreateSession(
            maps:
            [
                new MapDefinition
                {
                    Id = "world_map",
                    Name = "World Map",
                    Locations =
                    [
                        new MapLocationDefinition
                        {
                            Id = "gate",
                            Name = "Gate",
                            Events =
                            [
                                new MapEventDefinition
                                {
                                    Type = InteractionFlowTypes.Map,
                                    TargetId = "world_map",
                                    Description = "Return to map.",
                                },
                            ],
                        },
                    ],
                },
            ],
            mudRooms:
            [
                new MudRoomDefinition
                {
                    Id = "room_start",
                    Name = "Start Room",
                    Exits =
                    [
                        new MudExitDefinition
                        {
                            Direction = "north",
                            TargetRoomId = "room_start",
                        },
                    ],
                },
            ],
            worldZones:
            [
                new WorldZoneDefinition
                {
                    Id = "zone_city",
                    Name = "City",
                },
            ]);

        var catalog = session.WorldLocationProjectionService.BuildCatalog();

        Assert.Equal(WorldLocationCatalogDefinition.CurrentVersion, catalog.Version);
        Assert.Equal(4, catalog.Locations.Count);

        var map = Assert.Single(catalog.Locations, location => location.Id == "map:world_map");
        Assert.Equal(WorldLocationCatalogSourceKinds.Map, map.SourceKind);
        Assert.Contains(map.Connections, connection =>
            connection.Kind == WorldLocationCatalogConnectionKinds.MapContainsLocation &&
            connection.TargetLocationId == "map-location:world_map/gate");

        var mapPoint = Assert.Single(catalog.Locations, location => location.Id == "map-location:world_map/gate");
        var mapEvent = Assert.Single(mapPoint.Interactions);
        Assert.Equal(WorldLocationCatalogInteractionSourceKinds.MapEvent, mapEvent.SourceKind);
        Assert.Equal("map:world_map", mapEvent.FlowTargetLocationId);

        var mudRoom = Assert.Single(catalog.Locations, location => location.Id == "mud:room_start");
        Assert.Equal(WorldLocationCatalogSourceKinds.MudRoom, mudRoom.SourceKind);
        Assert.Contains(mudRoom.Connections, connection =>
            connection.Kind == WorldLocationCatalogConnectionKinds.MudExit &&
            connection.TargetLocationId == "mud:room_start");

        var zone = Assert.Single(catalog.Locations, location => location.Id == "world-zone:zone_city");
        Assert.Equal(WorldLocationCatalogSourceKinds.WorldZone, zone.SourceKind);
    }

    [Fact]
    public void CatalogService_QueriesLocationsInteractionsAndFlowTargets()
    {
        var session = CreateSession(
            maps:
            [
                new MapDefinition
                {
                    Id = "world_map",
                    Name = "World Map",
                    Locations =
                    [
                        new MapLocationDefinition
                        {
                            Id = "gate",
                            Name = "Gate",
                            Events =
                            [
                                new MapEventDefinition
                                {
                                    Type = InteractionFlowTypes.Map,
                                    TargetId = "world_map",
                                    Description = "Travel.",
                                },
                            ],
                        },
                    ],
                },
            ],
            worldZones:
            [
                new WorldZoneDefinition
                {
                    Id = "zone_city",
                    Name = "City",
                },
            ]);

        var foundLocation = session.WorldLocationCatalogService.TryGetLocation(
            "map-location:world_map/gate",
            out var location);
        var foundInteraction = session.WorldLocationCatalogService.TryGetInteraction(
            "map-event:world_map/gate/0",
            out var interaction);
        var mapLocations = session.WorldLocationCatalogService.GetLocationsBySourceKind(
            WorldLocationCatalogSourceKinds.MapLocation);

        Assert.True(foundLocation);
        Assert.Equal("Gate", location!.Name);
        Assert.True(foundInteraction);
        Assert.Equal("map:world_map", interaction!.FlowTargetLocationId);
        Assert.Single(mapLocations);
        Assert.Equal(
            "map:world_map",
            session.WorldLocationCatalogService.ResolveFlowTargetLocationId(
                InteractionFlowTypes.Map,
                "world_map"));
    }

    [Fact]
    public void CatalogService_BuildsStableWorldLocationIds()
    {
        Assert.Equal("map:world", WorldLocationCatalogService.GetMapLocationId(" world "));
        Assert.Equal("map-location:world/gate", WorldLocationCatalogService.GetMapPointLocationId(" world ", " gate "));
        Assert.Equal("map-event:world/gate/2", WorldLocationCatalogService.GetMapEventInteractionId("world", "gate", 2));
        Assert.Equal("mud:room", WorldLocationCatalogService.GetMudRoomLocationId(" room "));
        Assert.Equal("mud-interactable:room/chest", WorldLocationCatalogService.GetMudInteractableInteractionId("room", "chest"));
        Assert.Equal("world-zone:changan", WorldLocationCatalogService.GetWorldZoneLocationId(" changan "));
        Assert.Equal("world-npc-battle:changan/guard", WorldLocationCatalogService.GetWorldNpcBattleInteractionId("changan", "guard"));
    }

    [Fact]
    public void BuildProjection_DoesNotMutateGameState()
    {
        var item = new NormalItemDefinition
        {
            Id = "herb",
            Name = "Herb",
            Type = ItemType.Consumable,
        };
        var session = CreateSession(
            mudRooms:
            [
                new MudRoomDefinition
                {
                    Id = "room_start",
                    Name = "Start Room",
                    Interactables =
                    [
                        new MudInteractableDefinition
                        {
                            Id = "reward",
                            Name = "Reward",
                            Effects =
                            [
                                new MudActionEffectDefinition
                                {
                                    Type = MudActionEffectTypes.AddItem,
                                    TargetId = item.Id,
                                    Quantity = 1,
                                },
                                new MudActionEffectDefinition
                                {
                                    Type = MudActionEffectTypes.AddSilver,
                                    Amount = 10,
                                },
                                new MudActionEffectDefinition
                                {
                                    Type = MudActionEffectTypes.Journal,
                                    Text = "Reward checked.",
                                },
                            ],
                        },
                    ],
                },
            ],
            items: [item]);
        session.State.Currency.AddSilver(5);
        session.State.Currency.AddGold(1);
        var silverBefore = session.State.Currency.Silver;
        var goldBefore = session.State.Currency.Gold;
        var inventoryBefore = session.State.Inventory.Entries.Count;
        var journalBefore = session.State.Journal.Entries.Count;
        var battleHistoryBefore = session.State.BattleHistory.Entries.Count;
        var mudOutputBefore = session.State.MudSession.OutputBuffer.Count;

        var report = session.WorldLocationProjectionService.BuildProjection();

        Assert.Equal(1, report.LocationCount);
        Assert.Equal(silverBefore, session.State.Currency.Silver);
        Assert.Equal(goldBefore, session.State.Currency.Gold);
        Assert.Equal(inventoryBefore, session.State.Inventory.Entries.Count);
        Assert.Equal(journalBefore, session.State.Journal.Entries.Count);
        Assert.Equal(battleHistoryBefore, session.State.BattleHistory.Entries.Count);
        Assert.Equal(mudOutputBefore, session.State.MudSession.OutputBuffer.Count);
    }

    [Fact]
    public void TryGetLocation_ReturnsProjectedLocationByStableId()
    {
        var session = CreateSession(
            worldZones:
            [
                new WorldZoneDefinition
                {
                    Id = "zone_city",
                    Name = "City",
                },
            ]);

        var found = session.WorldLocationProjectionService.TryGetLocation(
            "world-zone:zone_city",
            out var location);

        Assert.True(found);
        Assert.NotNull(location);
        Assert.Equal(WorldLocationSourceKinds.WorldZone, location!.SourceKind);
        Assert.Equal("zone_city", location.SourceId);
    }

    private static GameSession CreateSession(
        IEnumerable<MapDefinition>? maps = null,
        IEnumerable<MudRoomDefinition>? mudRooms = null,
        IEnumerable<WorldZoneDefinition>? worldZones = null,
        IEnumerable<WorldNpcDefinition>? worldNpcs = null,
        IEnumerable<WorldNpcBattleDefinition>? worldNpcBattles = null,
        IEnumerable<ItemDefinition>? items = null,
        IEnumerable<ShopDefinition>? shops = null,
        IEnumerable<BattleDefinition>? battles = null,
        IEnumerable<StoryScript>? storyScripts = null) =>
        new(
            new GameState(),
            TestContentFactory.CreateRepository(
                maps: maps,
                mudRooms: mudRooms,
                worldZones: worldZones,
                worldNpcs: worldNpcs,
                worldNpcBattles: worldNpcBattles,
                items: items,
                shops: shops,
                battles: battles,
                storyScripts: storyScripts));

    private static BattleDefinition CreateBattle(string id, string mapId) =>
        new()
        {
            Id = id,
            Name = id,
            MapId = mapId,
            Participants = [],
            RandomParticipants = [],
        };
}
