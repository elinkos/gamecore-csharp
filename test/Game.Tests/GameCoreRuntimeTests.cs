using System.Text.Json;
using Game.Application;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Core.Story;

using Game.Foundation.Persistence;
using Game.Foundation.Serialization;

namespace Game.Tests;

public sealed class GameCoreRuntimeTests
{
    [Fact]
    public async Task ExecuteJsonAsync_CapturesAndRestoresMidStoryCursorAcrossSaveAndLoad()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(Party.HeroCharacterId);
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            storyScripts:
            [
                new StoryScript(1,
                [
                    new Segment("intro",
                    [
                        new DialogueStep("Narrator", "Hello $MALE$"),
                        new ChoiceStep(
                            new ChoicePrompt("Narrator", "Take reward?"),
                            [
                                new ChoiceOption("Skip", []),
                                new ChoiceOption("Accept", [new CommandStep("get_money", [new LiteralExprNode(ExprValue.FromNumber(250))])]),
                            ]),
                        new DialogueStep("Narrator", "Farewell"),
                    ]),
                ]),
            ]);

        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(Party.HeroCharacterId, heroDefinition, state.EquipmentInstanceFactory);
        hero.Name = "阿飞";
        state.Party.AddMember(hero);

        var session = new GameSession(state, repository);
        using var runtime = new GameCoreRuntime(session);

        var startJson = JsonSerializer.Serialize(
            new EngineHostCommand(EngineCommandKinds.StartStory, TargetId: "intro"),
            GameApplicationJsonContext.PortableDefault.EngineHostCommand);
        var startResponse = JsonSerializer.Deserialize(
            await runtime.ExecuteJsonAsync(startJson),
            GameApplicationJsonContext.PortableDefault.EngineHostResponse);

        Assert.NotNull(startResponse);
        Assert.True(startResponse!.Success);
        Assert.NotNull(startResponse.Snapshot.ActiveStory);
        Assert.Equal(StoryDsl.StoryCursorStatus.AwaitingDialogue, startResponse.Snapshot.ActiveStory!.Status);
        Assert.Equal("Hello 阿飞", startResponse.Snapshot.ActiveStory.Dialogue!.Text);

        var choicePromptResponse = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.ContinueStoryDialogue));
        Assert.Equal(StoryDsl.StoryCursorStatus.AwaitingChoice, choicePromptResponse.Snapshot.ActiveStory!.Status);
        Assert.Equal("Take reward?", choicePromptResponse.Snapshot.ActiveStory.Choice!.Text);

        var captureResponse = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.CaptureStoryCursor));
        Assert.True(captureResponse.Success);
        Assert.Contains(GameCoreRuntime.DefaultStoryCursorExtensionKey, captureResponse.Snapshot.ExtensionModuleIds);

        var save = session.SaveGameService.CreateSave();
        Assert.NotNull(save.ExtensionStates);
        Assert.True(SaveGameValidation.TryValidate(save, out var validationErrors), string.Join("; ", validationErrors));

        // Reset session currency & reload save; SaveLoadedEvent clears active cursor until explicit restore.
        session.State.Currency.ChangeSilver(100);
        session.SaveGameService.LoadSave(save);
        Assert.Null(runtime.GetSnapshot().ActiveStory);
        Assert.Equal(0, session.State.Currency.Silver);

        var restored = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.RestoreStoryCursor));
        Assert.True(restored.Success);
        Assert.Equal(StoryDsl.StoryCursorStatus.AwaitingChoice, restored.Snapshot.ActiveStory!.Status);

        var afterChoice = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.SubmitStoryChoice, IndexValue: 1));
        Assert.Equal(250, afterChoice.Snapshot.Silver);
        Assert.Equal(StoryDsl.StoryCursorStatus.AwaitingDialogue, afterChoice.Snapshot.ActiveStory!.Status);
        Assert.Equal("Farewell", afterChoice.Snapshot.ActiveStory.Dialogue!.Text);

        var finished = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.ContinueStoryDialogue));
        Assert.True(finished.Success);
        Assert.Null(finished.Snapshot.ActiveStory);
        Assert.Equal("intro", finished.Snapshot.LastStoryId);
        Assert.NotEmpty(finished.Events);
    }

    [Fact]
    public void BattleService_RandomSoldierUsesDataDrivenGameConfigTemplatesAndInternalSkill()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(Party.HeroCharacterId);
        var customTemplate = TestContentFactory.CreateCharacterDefinition("mech_drone");
        var customInternalSkill = TestContentFactory.CreateInternalSkill("reactor_core");
        var customExternalSkill = TestContentFactory.CreateExternalSkill("pulse_shot", hard: 1);
        var battle = new BattleDefinition
        {
            Id = "scifi_skirmish",
            Name = "Sci-Fi Skirmish",
            MapId = "station",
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
                    UnitId = "enemy_drone",
                    Position = new GridPosition(2, 0),
                    Team = 2,
                    Tier = 0,
                },
            ],
        };

        var config = new GameConfig
        {
            RandomSoldierBasicInternalSkillId = "reactor_core",
            RandomSoldierBaseTemplateIds = ["mech_drone"],
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, customTemplate],
            battles: [battle],
            externalSkills: [customExternalSkill],
            internalSkills: [customInternalSkill]);
        var state = new GameState();
        state.Party.AddMember(TestContentFactory.CreateCharacterInstance(
            "hero",
            heroDefinition,
            state.EquipmentInstanceFactory));
        var session = new GameSession(state, repository, config: config);

        var battleState = session.BattleService.BuildBattleState(
            new OrdinaryBattleRequest("scifi_skirmish", ["hero"]),
            randomSeed: 77);

        var enemy = Assert.Single(battleState.Units, static u => u.Team == 2);
        Assert.Equal("mech_drone", enemy.Character.Definition.Id);
        Assert.Equal("reactor_core", enemy.Character.EquippedInternalSkillId);
    }

    [Fact]
    public async Task GameCoreRuntime_ExtensionBagAndUnknownCommand_WorkCleanly()
    {
        var repository = TestContentFactory.CreateRepository();
        var session = new GameSession(new GameState(), repository);
        using var runtime = new GameCoreRuntime(session);

        var setResult = await runtime.ExecuteAsync(
            new EngineHostCommand(EngineCommandKinds.SetExtensionState, TargetId: "mod.flags", PayloadJson: "{\"step\":42}"));
        Assert.True(setResult.Success);

        var getResult = await runtime.ExecuteAsync(
            new EngineHostCommand(EngineCommandKinds.GetExtensionState, TargetId: "mod.flags"));
        Assert.True(getResult.Success);
        Assert.Equal("{\"step\":42}", getResult.PayloadJson);

        var badResult = await runtime.ExecuteAsync(new EngineHostCommand("nonexistent.cmd"));
        Assert.False(badResult.Success);
    }

    [Fact]
    public void SaveGameValidation_RejectsBlankExtensionKey()
    {
        var invalidSave = SaveGame.Create(new GameState()) with
        {
            ExtensionStates = new GameExtensionStateRecord(new Dictionary<string, string> { ["   "] = "{}" }),
        };

        Assert.False(SaveGameValidation.TryValidate(invalidSave, out var errors));
        Assert.Contains(errors, static error => error.Contains("empty module id", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void GameJson_CreateAotOptions_RoundTripsConfigViaPortableResolver()
    {
        var options = GameJson.CreateAotOptions(GameCoreJsonContext.PortableDefault);
        var original = new GameConfig
        {
            RandomSoldierBasicInternalSkillId = "custom_qi",
            RandomSoldierBaseTemplateIds = ["unit_alpha"],
        };

        var json = JsonSerializer.Serialize(original, options);
        var restored = JsonSerializer.Deserialize<GameConfig>(json, options);

        Assert.NotNull(restored);
        Assert.Equal("custom_qi", restored!.RandomSoldierBasicInternalSkillId);
        Assert.Equal(["unit_alpha"], restored.RandomSoldierBaseTemplateIds);
    }

    [Fact]
    public async Task ExecuteJsonAsync_ExportAndImportSaveJson_RoundTripsStateAndAutoRestoresStoryCursor()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(Party.HeroCharacterId);
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            storyScripts:
            [
                new StoryScript(1,
                [
                    new Segment("intro",
                    [
                        new ChoiceStep(
                            new ChoicePrompt("Narrator", "Take purse?"),
                            [
                                new ChoiceOption("Decline", []),
                                new ChoiceOption("Claim", [new CommandStep("get_money", [new LiteralExprNode(ExprValue.FromNumber(150))])]),
                            ]),
                        new DialogueStep("Narrator", "Done"),
                    ]),
                ]),
            ]);

        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(Party.HeroCharacterId, heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);

        var session = new GameSession(state, repository);
        using var runtime = new GameCoreRuntime(session);

        var started = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.StartStory, TargetId: "intro"));
        Assert.True(started.Success);
        Assert.Equal(StoryDsl.StoryCursorStatus.AwaitingChoice, started.Snapshot.ActiveStory!.Status);

        var exportResponse = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.ExportSaveJson));
        Assert.True(exportResponse.Success);
        Assert.False(string.IsNullOrWhiteSpace(exportResponse.PayloadJson));

        // Mutate currency & start a fresh game, then import full save JSON in one shot.
        session.State.Currency.ChangeSilver(999);
        await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.StartNewGame));
        Assert.Null(runtime.GetSnapshot().ActiveStory);

        var importJson = JsonSerializer.Serialize(
            new EngineHostCommand(EngineCommandKinds.ImportSaveJson, PayloadJson: exportResponse.PayloadJson),
            GameApplicationJsonContext.PortableDefault.EngineHostCommand);
        var importResponse = JsonSerializer.Deserialize(
            await runtime.ExecuteJsonAsync(importJson),
            GameApplicationJsonContext.PortableDefault.EngineHostResponse);

        Assert.NotNull(importResponse);
        Assert.True(importResponse!.Success);
        Assert.Equal(0, importResponse.Snapshot.Silver);
        Assert.NotNull(importResponse.Snapshot.ActiveStory);
        Assert.Equal(StoryDsl.StoryCursorStatus.AwaitingChoice, importResponse.Snapshot.ActiveStory!.Status);
        Assert.Equal("Take purse?", importResponse.Snapshot.ActiveStory.Choice!.Text);

        var afterChoice = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.SubmitStoryChoice, IndexValue: 1));
        Assert.True(afterChoice.Success);
        Assert.Equal(150, afterChoice.Snapshot.Silver);
        Assert.Equal(StoryDsl.StoryCursorStatus.AwaitingDialogue, afterChoice.Snapshot.ActiveStory!.Status);

        var finished = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.ContinueStoryDialogue));
        Assert.True(finished.Success);
        Assert.Null(finished.Snapshot.ActiveStory);
        Assert.DoesNotContain(GameCoreRuntime.DefaultStoryCursorExtensionKey, finished.Snapshot.ExtensionModuleIds);
    }

    [Fact]
    public async Task ExecuteJsonAsync_ExportAndImportProfileJson_RoundTripsAchievementsAndStats()
    {
        var repository = TestContentFactory.CreateRepository();
        var profile = new GameProfile();
        profile.UnlockAchievement("first_blood");
        profile.AddKills(12);
        profile.AddDeaths(1);

        var session = new GameSession(new GameState(), repository, initialProfile: profile);
        using var runtime = new GameCoreRuntime(session);

        var exportResponse = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.ExportProfileJson));
        Assert.True(exportResponse.Success);
        Assert.False(string.IsNullOrWhiteSpace(exportResponse.PayloadJson));

        var freshSession = new GameSession(new GameState(), repository);
        using var freshRuntime = new GameCoreRuntime(freshSession);
        var importResponse = await freshRuntime.ExecuteAsync(
            new EngineHostCommand(EngineCommandKinds.ImportProfileJson, PayloadJson: exportResponse.PayloadJson));

        Assert.True(importResponse.Success);
        Assert.True(freshSession.Profile.IsAchievementUnlocked("first_blood"));
        Assert.Equal(12, freshSession.Profile.KillCount);
        Assert.Equal(1, freshSession.Profile.DeathCount);
    }

    [Fact]
    public async Task ExecuteJsonAsync_PartyInventoryShopUseItemAndCardDuel_OperateViaJsonFacade()
    {
        var potion = new NormalItemDefinition
        {
            Id = "healing_pill",
            Name = "回春丹",
            Type = ItemType.Consumable,
            Price = 40,
            CanDrop = true,
            UseEffects = [new AddHpItemUseEffectDefinition(25)],
        };
        var shop = new ShopDefinition
        {
            Id = "herb_shop",
            Name = "百草堂",
            Products = [new ShopProductDefinition { ContentId = potion.Id, Price = 40, PurchaseLimit = 5 }],
        };
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            Party.HeroCharacterId,
            stats: new Dictionary<StatType, int> { [StatType.MaxHp] = 100 });

        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            items: [potion],
            shops: [shop]);

        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(Party.HeroCharacterId, heroDefinition, state.EquipmentInstanceFactory);
        hero.SetCurrentHp(50);
        state.Party.AddMember(hero);
        state.Currency.ChangeSilver(200);

        var session = new GameSession(state, repository);
        using var runtime = new GameCoreRuntime(session);

        var partyResponse = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.QueryParty));
        Assert.True(partyResponse.Success);
        var partySnapshot = JsonSerializer.Deserialize(
            partyResponse.PayloadJson!,
            GameApplicationJsonContext.PortableDefault.EnginePartySnapshot)!;
        var member = Assert.Single(partySnapshot.Members);
        Assert.Equal(50, member.CurrentHp);

        var shopResponse = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.OpenShop, TargetId: shop.Id));
        Assert.True(shopResponse.Success);
        var shopSnapshot = JsonSerializer.Deserialize(
            shopResponse.PayloadJson!,
            GameApplicationJsonContext.PortableDefault.EngineShopSnapshot)!;
        Assert.Equal("百草堂", shopSnapshot.Name);
        Assert.Single(shopSnapshot.Products);

        var buyResponse = await runtime.ExecuteAsync(
            new EngineHostCommand(EngineCommandKinds.BuyShopItem, TargetId: shop.Id, Argument: "2", IndexValue: 0));
        Assert.True(buyResponse.Success);
        Assert.Equal(120, buyResponse.Snapshot.Silver);

        var inventoryResponse = await runtime.ExecuteAsync(new EngineHostCommand(EngineCommandKinds.QueryInventory));
        Assert.True(inventoryResponse.Success);
        var inventorySnapshot = JsonSerializer.Deserialize(
            inventoryResponse.PayloadJson!,
            GameApplicationJsonContext.PortableDefault.EngineInventorySnapshot)!;
        var itemEntry = Assert.Single(inventorySnapshot.Entries);
        Assert.Equal(potion.Id, itemEntry.ItemId);
        Assert.Equal(2, itemEntry.Quantity);

        var useResponse = await runtime.ExecuteAsync(
            new EngineHostCommand(EngineCommandKinds.UseItem, TargetId: potion.Id, Argument: Party.HeroCharacterId));
        Assert.True(useResponse.Success);
        Assert.Equal(75, hero.CurrentHp);

        var sellResponse = await runtime.ExecuteAsync(
            new EngineHostCommand(EngineCommandKinds.SellInventoryItem, TargetId: potion.Id, IndexValue: 1));
        Assert.True(sellResponse.Success);
        Assert.True(sellResponse.Snapshot.Silver > 120);

        var duelStart = await runtime.ExecuteAsync(
            new EngineHostCommand(EngineCommandKinds.DispatchCardDuel, TargetId: "start", Argument: "facade_duel"));
        Assert.True(duelStart.Success);
        var duelStand = await runtime.ExecuteAsync(
            new EngineHostCommand(EngineCommandKinds.DispatchCardDuel, TargetId: "stand"));
        Assert.True(duelStand.Success);
        var duelSnapshot = JsonSerializer.Deserialize(
            duelStand.PayloadJson!,
            GameApplicationJsonContext.PortableDefault.EngineCardDuelSnapshot)!;
        Assert.Equal("Completed", duelSnapshot.ActivityPhase);
    }
}
