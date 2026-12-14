using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class WorldInteractionContentDiagnosticServiceTests
{
    [Fact]
    public void Scan_ReturnsCleanReportForConnectedWorldMapAndMudContent()
    {
        var item = CreateNormalItem("herb");
        var shop = CreateShop("shop_apothecary", item.Id);
        var battle = CreateBattle("battle_gate", "battle_map");
        var session = CreateSession(
            maps:
            [
                CreateMap(
                    "world_map",
                    new MapLocationDefinition
                    {
                        Id = "gate",
                        Events =
                        [
                            new MapEventDefinition
                            {
                                Type = InteractionFlowTypes.Story,
                                TargetId = "story_gate",
                                Probability = 100,
                                Conditions =
                                [
                                    new MapEventConditionDefinition
                                    {
                                        Type = "have_item",
                                        Value = item.Id,
                                    },
                                ],
                            },
                        ],
                    }),
                CreateMap("battle_map"),
            ],
            mudRooms:
            [
                new MudRoomDefinition
                {
                    Id = "room_start",
                    Name = "Start",
                    Exits =
                    [
                        new MudExitDefinition
                        {
                            Direction = "east",
                            TargetRoomId = "zone_city",
                        },
                    ],
                    Interactables =
                    [
                        new MudInteractableDefinition
                        {
                            Id = "shopkeeper",
                            Name = "Shopkeeper",
                            Flow = new InteractionFlowDefinition
                            {
                                Type = InteractionFlowTypes.Shop,
                                TargetId = shop.Id,
                            },
                            Effects =
                            [
                                new MudActionEffectDefinition
                                {
                                    Type = MudActionEffectTypes.AddItem,
                                    TargetId = item.Id,
                                    Quantity = 1,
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
                    Connects = ["zone_wild"],
                },
                new WorldZoneDefinition
                {
                    Id = "zone_wild",
                    Name = "Wild",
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
            worldNpcEncounterRules:
            [
                new WorldNpcEncounterRuleDefinition
                {
                    Id = "rule_guard",
                    MapId = "battle_map",
                    Enemies =
                    [
                        new WorldNpcEncounterEnemyDefinition
                        {
                            Position = new GridPosition(2, 1),
                            Tier = 1,
                        },
                    ],
                },
            ],
            items: [item],
            shops: [shop],
            battles: [battle],
            storyScripts: [new StoryScript(1, [new Segment("story_gate", [])])]);

        var report = session.WorldInteractionContentDiagnosticService.Scan();

        Assert.True(report.IsClean);
        Assert.Equal(2, report.MapCount);
        Assert.Equal(1, report.MapEventCount);
        Assert.Equal(1, report.MudRoomCount);
        Assert.Equal(1, report.MudExitCount);
        Assert.Equal(1, report.MudInteractableCount);
        Assert.Equal(2, report.WorldZoneCount);
        Assert.Equal(1, report.WorldNpcCount);
        Assert.Empty(report.Issues);
    }

    [Fact]
    public void Scan_ReportsBrokenWorldMapAndMudReferencesWithStableCodes()
    {
        var battle = CreateBattle("battle_known", "battle_map");
        var session = CreateSession(
            maps:
            [
                CreateMap(
                    "world_map",
                    new MapLocationDefinition
                    {
                        Id = "broken_location",
                        Events =
                        [
                            new MapEventDefinition
                            {
                                Type = InteractionFlowTypes.Story,
                                TargetId = "missing_story",
                                Probability = 101,
                                Conditions =
                                [
                                    new MapEventConditionDefinition
                                    {
                                        Type = "have_item",
                                        Value = "missing_item#0",
                                    },
                                ],
                            },
                            new MapEventDefinition
                            {
                                Type = "legacy_popup",
                                TargetId = "legacy_target",
                            },
                        ],
                    }),
                CreateMap("battle_map"),
            ],
            mudRooms:
            [
                new MudRoomDefinition
                {
                    Id = "room_broken",
                    Name = "Broken",
                    Exits =
                    [
                        new MudExitDefinition
                        {
                            Direction = "north",
                            TargetRoomId = "missing_room",
                        },
                    ],
                    Interactables =
                    [
                        new MudInteractableDefinition
                        {
                            Id = "empty",
                            Name = "Empty",
                        },
                        new MudInteractableDefinition
                        {
                            Id = "bad_flow",
                            Name = "Bad Flow",
                            Flow = new InteractionFlowDefinition
                            {
                                Type = InteractionFlowTypes.Battle,
                                TargetId = "missing_encounter",
                            },
                            Conditions =
                            [
                                new MudActionConditionDefinition
                                {
                                    Type = MudActionConditionTypes.HasItem,
                                    TargetId = "missing_item",
                                    Quantity = 0,
                                },
                            ],
                            Effects =
                            [
                                new MudActionEffectDefinition
                                {
                                    Type = MudActionEffectTypes.AdvanceTime,
                                },
                                new MudActionEffectDefinition
                                {
                                    Type = MudActionEffectTypes.Journal,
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
                    Connects = ["missing_zone"],
                },
            ],
            worldNpcs:
            [
                new WorldNpcDefinition
                {
                    Id = "npc_lost",
                    Name = "Lost",
                    ZoneId = "missing_zone",
                    Level = 5,
                },
            ],
            worldNpcBattles:
            [
                new WorldNpcBattleDefinition
                {
                    NpcId = "missing_npc",
                    BattleId = "missing_battle",
                },
            ],
            worldNpcEncounterRules:
            [
                new WorldNpcEncounterRuleDefinition
                {
                    Id = "rule_empty",
                    MapId = "",
                },
            ],
            battles: [battle]);

        var report = session.WorldInteractionContentDiagnosticService.Scan();

        Assert.False(report.IsClean);
        Assert.True(report.ErrorCount > 0);
        Assert.True(report.WarningCount > 0);
        AssertContainsCode(report, "interaction_flow_missing_story");
        AssertContainsCode(report, "map_event_probability_out_of_range");
        AssertContainsCode(report, "map_condition_item_missing");
        AssertContainsCode(report, "map_condition_item_invalid_quantity");
        AssertContainsCode(report, "interaction_flow_placeholder");
        AssertContainsCode(report, "mud_exit_missing_room");
        AssertContainsCode(report, "mud_interactable_empty");
        AssertContainsCode(report, "interaction_flow_missing_battle");
        AssertContainsCode(report, "mud_condition_item_missing");
        AssertContainsCode(report, "mud_condition_item_invalid_quantity");
        AssertContainsCode(report, "mud_effect_advance_time_invalid");
        AssertContainsCode(report, "mud_effect_journal_missing_text");
        AssertContainsCode(report, "world_zone_missing_connection");
        AssertContainsCode(report, "world_npc_missing_zone");
        AssertContainsCode(report, "world_npc_battle_missing_npc");
        AssertContainsCode(report, "world_npc_battle_missing_battle");
        AssertContainsCode(report, "world_npc_rule_missing_map");
        AssertContainsCode(report, "world_npc_rule_empty_enemies");
    }

    [Fact]
    public void Scan_DoesNotMutateGameState()
    {
        var item = CreateNormalItem("herb");
        var session = CreateSession(
            maps: [CreateMap("world_map")],
            mudRooms:
            [
                new MudRoomDefinition
                {
                    Id = "room_start",
                    Name = "Start",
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
        var silverBefore = session.State.Currency.Silver;
        var goldBefore = session.State.Currency.Gold;
        var journalBefore = session.State.Journal.Entries.Count;
        var battleHistoryBefore = session.State.BattleHistory.Entries.Count;
        var inventoryBefore = session.State.Inventory.Entries.Count;

        var report = session.WorldInteractionContentDiagnosticService.Scan();

        Assert.Equal(silverBefore, session.State.Currency.Silver);
        Assert.Equal(goldBefore, session.State.Currency.Gold);
        Assert.Equal(journalBefore, session.State.Journal.Entries.Count);
        Assert.Equal(battleHistoryBefore, session.State.BattleHistory.Entries.Count);
        Assert.Equal(inventoryBefore, session.State.Inventory.Entries.Count);
        Assert.DoesNotContain(report.Issues, issue => issue.Code == "mud_effect_item_missing");
    }

    private static GameSession CreateSession(
        IEnumerable<MapDefinition>? maps = null,
        IEnumerable<MudRoomDefinition>? mudRooms = null,
        IEnumerable<WorldZoneDefinition>? worldZones = null,
        IEnumerable<WorldNpcDefinition>? worldNpcs = null,
        IEnumerable<WorldNpcBattleDefinition>? worldNpcBattles = null,
        IEnumerable<WorldNpcEncounterRuleDefinition>? worldNpcEncounterRules = null,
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
                worldNpcEncounterRules: worldNpcEncounterRules,
                items: items,
                shops: shops,
                battles: battles,
                storyScripts: storyScripts));

    private static MapDefinition CreateMap(
        string id,
        params MapLocationDefinition[] locations) =>
        new()
        {
            Id = id,
            Name = id,
            Locations = locations,
        };

    private static BattleDefinition CreateBattle(string id, string mapId) =>
        new()
        {
            Id = id,
            Name = id,
            MapId = mapId,
            Participants = [],
            RandomParticipants = [],
        };

    private static ShopDefinition CreateShop(string id, string itemId) =>
        new()
        {
            Id = id,
            Name = id,
            Products =
            [
                new ShopProductDefinition
                {
                    ContentId = itemId,
                    Price = 1,
                },
            ],
        };

    private static NormalItemDefinition CreateNormalItem(string id) =>
        new()
        {
            Id = id,
            Name = id,
            Type = ItemType.Consumable,
        };

    private static void AssertContainsCode(
        WorldInteractionContentDiagnosticReport report,
        string code) =>
        Assert.Contains(report.Issues, issue => issue.Code == code);
}
