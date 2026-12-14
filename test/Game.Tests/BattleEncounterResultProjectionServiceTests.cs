using Game.Application;
using Game.Content.Loading;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class BattleEncounterResultProjectionServiceTests
{
    [Fact]
    public void Apply_WinProjection_AppendsJournalAndDispatchesFlow()
    {
        var battle = CreateBattle("battle_bandits");
        var storyScript = new StoryScript(1, [new Segment("story_after_win", [])]);
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    JournalLog = "Defeated the gate bandits.",
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Story,
                        TargetId = "story_after_win",
                    },
                },
            ],
        };
        var session = CreateSession(battle, encounter, storyScripts: [storyScript]);
        var request = session.BattleEncounterService.Resolve("encounter_gate");
        var publishedEvents = new List<ISessionEvent>();
        using var subscription = session.Events.SubscribeAll(publishedEvents.Add);

        var result = session.BattleEncounterResultProjectionService.Apply(request, isWin: true);

        Assert.True(result.HasProjection);
        Assert.Equal("encounter_gate", result.EncounterId);
        Assert.Equal("battle_bandits", result.BattleId);
        Assert.Equal(BattleResultProjectionOutcomes.Win, result.Outcome);
        var entry = Assert.Single(session.State.Journal.Entries);
        Assert.Equal("Defeated the gate bandits.", entry.Text);
        Assert.Contains(publishedEvents, static sessionEvent => sessionEvent is JournalChangedEvent);
        Assert.NotNull(result.ActionResult);
        Assert.Equal(GameActionOutcome.StoryRequested, result.ActionResult!.Outcome);
        Assert.Equal("story_after_win", result.ActionResult.TargetId);
        Assert.NotNull(result.ActionResult.FlowRequest);
        Assert.Equal(InteractionFlowKind.Story, result.ActionResult.FlowRequest!.Kind);
    }

    [Fact]
    public void Apply_LoseProjection_DispatchesConfiguredOutcome()
    {
        var battle = CreateBattle("battle_bandits");
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Lose,
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Chest,
                    },
                },
            ],
        };
        var session = CreateSession(battle, encounter);
        var request = session.BattleEncounterService.Resolve("encounter_gate");

        var result = session.BattleEncounterResultProjectionService.Apply(request, isWin: false);

        Assert.True(result.HasProjection);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, result.Outcome);
        Assert.Empty(session.State.Journal.Entries);
        Assert.NotNull(result.ActionResult);
        Assert.Equal(GameActionOutcome.ChestRequested, result.ActionResult!.Outcome);
        Assert.NotNull(result.ActionResult.FlowRequest);
        Assert.Equal(InteractionFlowKind.Chest, result.ActionResult.FlowRequest!.Kind);
    }


    [Fact]
    public void Apply_NoMatchingProjection_ReturnsNoProjectionWithoutSideEffects()
    {
        var battle = CreateBattle("battle_bandits");
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
        };
        var session = CreateSession(battle, encounter);
        var request = session.BattleEncounterService.Resolve("encounter_gate");

        var result = session.BattleEncounterResultProjectionService.Apply(request, isWin: true);

        Assert.False(result.HasProjection);
        Assert.Null(result.Projection);
        Assert.Null(result.ActionResult);
        Assert.Empty(result.AppliedEffects);
        Assert.NotNull(result.HistoryEntry);
        Assert.Empty(session.State.Journal.Entries);
        var entry = Assert.Single(session.State.BattleHistory.Entries);
        Assert.Same(entry, result.HistoryEntry);
        Assert.Equal(BattleResultProjectionOutcomes.Win, entry.Outcome);
        Assert.Equal(BattleHistoryEntryKinds.EncounterProjection, entry.Kind);
        Assert.False(entry.Projection!.HasProjection);
    }

    [Fact]
    public void Apply_ProjectionEffects_UpdatesCurrencyInventoryAndStoryState()
    {
        var battle = CreateBattle("battle_bandits");
        var potion = CreateNormalItem("healing_potion");
        var sword = TestContentFactory.CreateEquipment("iron_sword");
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Silver,
                            Amount = 120,
                        },
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Gold,
                            Amount = 2,
                        },
                        new BattleResultItemEffectDefinition
                        {
                            ItemId = potion.Id,
                            Quantity = 3,
                        },
                        new BattleResultItemEffectDefinition
                        {
                            ItemId = sword.Id,
                            Quantity = 1,
                        },
                        new BattleResultSetStoryFlagEffectDefinition
                        {
                            Flag = "encounter_gate_cleared",
                        },
                    ],
                },
            ],
        };
        var session = CreateSession(
            battle,
            encounter,
            items: [potion],
            equipment: [sword]);
        var request = session.BattleEncounterService.Resolve("encounter_gate");
        var publishedEvents = new List<ISessionEvent>();
        using var subscription = session.Events.SubscribeAll(publishedEvents.Add);

        var result = session.BattleEncounterResultProjectionService.Apply(request, isWin: true);

        Assert.True(result.HasProjection);
        Assert.Equal(5, result.AppliedEffects.Count);
        Assert.Contains(result.AppliedEffects, effect =>
            effect.Kind == "currency" &&
            effect.TargetId == BattleResultProjectionCurrencies.Silver &&
            effect.Amount == 120);
        Assert.Contains(result.AppliedEffects, effect =>
            effect.Kind == "item" &&
            effect.TargetId == potion.Id &&
            effect.Amount == 3);
        Assert.Contains(result.AppliedEffects, effect =>
            effect.Kind == "set_flag" &&
            effect.TargetId == "encounter_gate_cleared");
        Assert.NotNull(result.HistoryEntry);
        Assert.Equal(120, session.State.Currency.Silver);
        Assert.Equal(2, session.State.Currency.Gold);
        var potionStack = Assert.IsType<StackInventoryEntry>(session.State.Inventory.Entries[0]);
        Assert.Equal(potion.Id, potionStack.Definition.Id);
        Assert.Equal(3, potionStack.Quantity);
        var swordStack = Assert.IsType<StackInventoryEntry>(session.State.Inventory.Entries[1]);
        Assert.Equal(sword.Id, swordStack.Definition.Id);
        Assert.Equal(1, swordStack.Quantity);
        Assert.True(session.State.Story.TryGetVariable("encounter_gate_cleared", out var flag));
        Assert.True(flag.AsBoolean("encounter flag"));
        Assert.Contains(publishedEvents, static sessionEvent => sessionEvent is CurrencyChangedEvent);
        Assert.Contains(publishedEvents, static sessionEvent => sessionEvent is InventoryChangedEvent);
        Assert.Contains(publishedEvents, static sessionEvent => sessionEvent is ItemAcquiredEvent);
        Assert.Contains(publishedEvents, static sessionEvent => sessionEvent is StoryStateChangedEvent);
    }

    [Fact]
    public void Apply_ProjectionEffects_CanClampCurrencySpendAndClearStoryFlag()
    {
        var battle = CreateBattle("battle_bandits");
        var state = new GameState();
        state.Currency.AddSilver(5);
        state.Currency.AddGold(1);
        state.Story.SetVariable("encounter_gate_pending", ExprValue.FromBoolean(true));
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Lose,
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Silver,
                            Amount = -50,
                            ClampSpendToAvailable = true,
                        },
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Gold,
                            Amount = -10,
                            ClampSpendToAvailable = true,
                        },
                        new BattleResultClearStoryFlagEffectDefinition
                        {
                            Flag = "encounter_gate_pending",
                        },
                    ],
                },
            ],
        };
        var session = CreateSession(battle, encounter, initialState: state);
        var request = session.BattleEncounterService.Resolve("encounter_gate");
        var publishedEvents = new List<ISessionEvent>();
        using var subscription = session.Events.SubscribeAll(publishedEvents.Add);

        var result = session.BattleEncounterResultProjectionService.Apply(request, isWin: false);

        Assert.True(result.HasProjection);
        Assert.Equal(3, result.AppliedEffects.Count);
        Assert.Contains(result.AppliedEffects, effect =>
            effect.Kind == "currency" &&
            effect.TargetId == BattleResultProjectionCurrencies.Silver &&
            effect.Amount == -5);
        Assert.Contains(result.AppliedEffects, effect =>
            effect.Kind == "currency" &&
            effect.TargetId == BattleResultProjectionCurrencies.Gold &&
            effect.Amount == -1);
        Assert.Contains(result.AppliedEffects, effect =>
            effect.Kind == "clear_flag" &&
            effect.TargetId == "encounter_gate_pending");
        Assert.Equal(0, session.State.Currency.Silver);
        Assert.Equal(0, session.State.Currency.Gold);
        Assert.False(session.State.Story.TryGetVariable("encounter_gate_pending", out _));
        Assert.Equal(2, publishedEvents.Count(static sessionEvent => sessionEvent is CurrencyChangedEvent));
        Assert.Contains(publishedEvents, static sessionEvent => sessionEvent is StoryStateChangedEvent);
    }

    [Fact]
    public void ApplyWriteback_NoMatchingTimeoutProjection_ReturnsDurableWritebackResult()
    {
        var battle = CreateBattle("battle_bandits");
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
        };
        var session = CreateSession(battle, encounter);
        var request = session.BattleEncounterService.Resolve("encounter_gate");

        var result = session.BattleEncounterResultProjectionService.ApplyWriteback(
            request,
            BattleResultProjectionOutcomes.Timeout,
            selectedCharacterIds: ["hero"],
            source: BattleHistorySources.Story,
            runId: "battle_run_custom");

        Assert.False(result.HasProjection);
        Assert.False(result.IsWin);
        Assert.Equal(BattleResultProjectionOutcomes.Timeout, result.Outcome);
        Assert.Empty(result.AppliedEffects);
        Assert.Null(result.ActionResult);
        var entry = Assert.Single(session.State.BattleHistory.Entries);
        Assert.Same(entry, result.HistoryEntry);
        Assert.Equal("battle_run_custom", entry.RunId);
        Assert.Equal(BattleHistorySources.Story, entry.Source);
        Assert.Equal(BattleResultProjectionOutcomes.Timeout, entry.Outcome);
        Assert.Equal(["hero"], entry.SelectedCharacterIds);
        Assert.NotNull(entry.Projection);
        Assert.False(entry.Projection!.HasProjection);
    }

    private static GameSession CreateSession(
        BattleDefinition battle,
        BattleEncounterDefinition encounter,
        IEnumerable<ItemDefinition>? items = null,
        IEnumerable<StoryScript>? storyScripts = null,
        GameState? initialState = null,
        IEnumerable<EquipmentDefinition>? equipment = null) =>
        new GameSession(
            initialState ?? new GameState(),
            TestContentFactory.CreateRepository(
                battles: [battle],
                battleEncounters: [encounter],
                items: items,
                storyScripts: storyScripts,
                equipment: equipment));

    private static NormalItemDefinition CreateNormalItem(string id, string? name = null) =>
        new()
        {
            Id = id,
            Name = name ?? id,
            Type = ItemType.Consumable,
        };

    private static BattleDefinition CreateBattle(string id) =>
        new()
        {
            Id = id,
            Name = "Gate Battle",
            MapId = "test_map",
            Participants = [],
            RandomParticipants = [],
        };

}
