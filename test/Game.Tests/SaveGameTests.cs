using System.Text.Json;
using System.Text.Json.Nodes;
using Game.Application;
using Game.Core.Affix;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Event;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Quest;
using Game.Core.Serialization;
using Game.Content.Loading;
using Game.Core.Model.Character;
using Game.Core.Story;

using Game.Foundation.Persistence;
using Game.Foundation.Serialization;

namespace Game.Tests;

public sealed class SaveGameTests
{
    [Fact]
    public void SaveGame_RoundTripsCharactersAndParties()
    {
        var slashForm = new FormSkillDefinition(
            "slash_form",
            "slash_form",
            "",
            "",
            1,
            0,
            new SkillCostDefinition(),
            new SkillTargetingDefinition(CastSize: 0, ImpactSize: 0),
            0d,
            "",
            "",
            []);
        var basicAttack = TestContentFactory.CreateExternalSkill("basic_attack", formSkills: [slashForm]);
        var guardShout = TestContentFactory.CreateExternalSkill("guard_shout");
        var basicInternal = TestContentFactory.CreateInternalSkill("basic_internal");
        var bloodRush = new SpecialSkillDefinition(
            "blood_rush",
            "blood_rush",
            "",
            "",
            0,
            new SkillCostDefinition(),
            new SkillTargetingDefinition(),
            "",
            "",
            null,
            []);
        var ironBlade = TestContentFactory.CreateEquipment("iron_blade", EquipmentSlotType.Weapon);
        var wardCharm = TestContentFactory.CreateEquipment("ward_charm", EquipmentSlotType.Accessory);
        var healingPotion = new NormalItemDefinition
        {
            Id = "healing_potion",
            Name = "Healing Potion",
            Type = ItemType.Consumable,
        };
        var definition = TestContentFactory.CreateCharacterDefinition(
            "hero_knight",
            externalSkills: [new InitialExternalSkillEntryDefinition(basicAttack)],
            internalSkills: [new InitialInternalSkillEntryDefinition(basicInternal, Equipped: true)],
            specialSkills: [bloodRush],
            equipment: [ironBlade]);

        var repository = TestContentFactory.CreateRepository(
            characters: [definition],
            externalSkills: [basicAttack, guardShout],
            internalSkills: [basicInternal],
            specialSkills: [bloodRush],
            talents:
            [
                new TalentDefinition
                {
                    Id = "battle_focus",
                    Name = "battle_focus",
                },
            ],
            equipment: [ironBlade, wardCharm],
            items: [healingPotion]);

        var inventory = new Inventory();
        var equipmentInstanceFactory = new EquipmentInstanceFactory();
        var first = TestContentFactory.CreateCharacterInstance("char_001", definition, equipmentInstanceFactory);
        first.Name = "Knight Alpha";
        first.Portrait = "portrait.knight_alpha";
        first.Model = "model.knight_alpha";
        first.GrantExperience(120);
        first.GrantStatPoints(2);
        first.AllocateStat(StatType.Bili, 2);
        first.SetCurrentResources(first.MaxHp - 1, first.MaxMp);
        first.SetExternalSkillState(guardShout, 4, 20, false);
        first.AddEquipmentInstance(new EquipmentInstance("equip_bonus_001", repository.GetEquipment("ward_charm")));

        var second = TestContentFactory.CreateCharacterInstance("char_002", definition, equipmentInstanceFactory);
        second.Name = "Knight Beta";
        second.UnlockedTalents.Add(repository.GetTalent("battle_focus"));

        var party = new Party();
        party.AddMember(first);
        party.AddMember(second);

        inventory.AddItem(repository.GetItem("iron_blade"), 2);
        inventory.AddItem(healingPotion, 3);

        var saveGame = SaveGame.Create(new AdventureState(), party, inventory, new ChestState(), equipmentInstanceFactory, new CurrencyState(), new ClockState(), new LocationState(), new MapEventProgressState(), new WorldTriggerState());
        var restoredCharacters = saveGame.RestoreCharacters(repository);
        var restoredParty = saveGame.RestoreParty(restoredCharacters);
        var restoredInventory = saveGame.RestoreInventory(repository);

        Assert.Equal(SaveGame.CurrentVersion, saveGame.Version);
        Assert.Equal(["char_001", "char_002"], restoredCharacters.Keys.OrderBy(key => key).ToArray());

        var restoredFirst = restoredCharacters["char_001"];
        Assert.Equal("Knight Alpha", restoredFirst.Name);
        Assert.Equal("portrait.knight_alpha", restoredFirst.Portrait);
        Assert.Equal("model.knight_alpha", restoredFirst.Model);
        Assert.Equal(first.GrowTemplateId, restoredFirst.GrowTemplateId);
        Assert.Equal(120, restoredFirst.Experience);
        Assert.Equal(0, restoredFirst.UnspentStatPoints);
        Assert.Equal(first.MaxHp - 1, restoredFirst.CurrentHp);
        Assert.Equal(first.MaxMp, restoredFirst.CurrentMp);
        Assert.Equal(2, restoredFirst.BaseStats[StatType.Bili]);
        Assert.Contains(restoredFirst.ExternalSkills, skill => skill.Definition.Id == "guard_shout" && skill.Level == 4 && skill.Exp == 20 && !skill.IsActive);
        Assert.Contains(restoredFirst.InternalSkills, skill => skill.Definition.Id == "basic_internal" && skill.IsEquipped);
        Assert.Contains(restoredFirst.SpecialSkills, skill => skill.Definition.Id == "blood_rush" && skill.IsActive);
        Assert.Equal("equip_bonus_001", restoredFirst.EquippedItems[EquipmentSlotType.Accessory].Id);

        Assert.Equal(["char_001", "char_002"], restoredParty.Members.Select(member => member.Id).ToArray());
        Assert.Equal([1L, 2L], restoredInventory.Entries.Select(entry => entry.EntryNumber).ToArray());
    }

    [Fact]
    public void SaveGame_RoundTripsAdventureWorldview()
    {
        var adventure = new AdventureState();
        adventure.SetRound(3);
        adventure.SetWorldviewId("jinyong");

        var saveGame = SaveGame.Create(
            adventure,
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState());
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"WorldviewId\":\"jinyong\"", json, StringComparison.Ordinal);
        var restoredAdventure = roundTripped!.RestoreAdventureState();
        Assert.Equal(3, restoredAdventure.Round);
        Assert.Equal("jinyong", restoredAdventure.WorldviewId);
    }

    [Fact]
    public void SaveGame_RoundTripsQuestState()
    {
        var quests = new QuestState
        {
            LastDailyReset = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
        };
        quests.AcceptQuest("quest_active", "npc_1", new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        quests.Advance("quest_active", "objective_1", 2);
        quests.AcceptQuest("quest_completed", null, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        quests.CompleteQuest("quest_completed");
        quests.DailyCompletionCounts["daily_quest"] = 3;

        var saveGame = SaveGame.Create(
            new AdventureState(),
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            quests: quests);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"Quests\"", json, StringComparison.Ordinal);
        var restored = roundTripped!.RestoreQuests();
        Assert.True(restored.ActiveQuests.TryGetValue("quest_active", out var active));
        Assert.Equal("npc_1", active.AcceptedFromNpcId);
        Assert.Equal(2, active.GetProgress("objective_1"));
        Assert.Contains("quest_completed", restored.CompletedQuestIds);
        Assert.Equal(quests.LastDailyReset, restored.LastDailyReset);
        Assert.Equal(3, restored.DailyCompletionCounts["daily_quest"]);
    }

    [Fact]
    public void SaveGameService_LoadSave_RestoresQuestStateIntoGameState()
    {
        var repository = TestContentFactory.CreateRepository();
        var sourceState = new GameState();
        sourceState.Quests.AcceptQuest("quest_active", "npc_1", new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        sourceState.Quests.Advance("quest_active", "objective_1", 2);
        var sourceSession = new GameSession(sourceState, repository);
        var saveGame = sourceSession.SaveGameService.CreateSave();

        var targetState = new GameState();
        targetState.Quests.AcceptQuest("old_quest", null, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        var targetSession = new GameSession(targetState, repository);

        targetSession.SaveGameService.LoadSave(saveGame);

        Assert.True(targetSession.State.Quests.ActiveQuests.ContainsKey("quest_active"));
        Assert.Equal(2, targetSession.State.Quests.ActiveQuests["quest_active"].GetProgress("objective_1"));
        Assert.False(targetSession.State.Quests.ActiveQuests.ContainsKey("old_quest"));
    }

    [Fact]
    public void SaveGame_RejectsLegacySaveVersions()
    {
        var adventure = new AdventureState();
        adventure.SetRound(2);
        var saveGame = SaveGame.Create(
            adventure,
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState());
        var legacyJson = JsonNode.Parse(JsonSerializer.Serialize(saveGame, GameJson.Default))!.AsObject();
        legacyJson["Version"] = 39;
        var legacySaveGame = JsonSerializer.Deserialize<SaveGame>(legacyJson.ToJsonString(GameJson.Default), GameJson.Default);

        Assert.NotNull(legacySaveGame);
        var error = Assert.Throws<SaveMigrationException>(legacySaveGame!.UpgradeToCurrent);
        Assert.Equal(SaveDiagnosticCodes.VersionUnsupported, error.Code);
        Assert.Equal(39, error.FromVersion);
        Assert.Equal(SaveGame.CurrentVersion, error.ToVersion);
    }

    [Fact]
    public void SaveGame_V46_RoundTripsBattleSettlementLedger()
    {
        var state = new GameState();
        var entry = state.BattleSettlementLedger.GetOrCreate(
            "battle_run_v46",
            "battle_v46",
            BattleResultProjectionOutcomes.Win,
            BattleHistorySources.Arena);
        entry.SetRewards(new BattleSettlementLedgerRewards(
            ExperiencePerMember: 17,
            Silver: 88,
            Gold: 1,
            Drops:
            [
                new BattleSettlementLedgerRewardDrop(
                    BattleHistoryRewardDropKinds.Equipment,
                    "equipment_v46",
                    Quantity: 1,
                    Rolls:
                    [
                        new BattleSettlementLedgerRewardRoll(
                            "roll_1",
                            EquipmentRandomAffixKind.AttackCombo,
                            [new StatModifierAffix(StatType.Attack, ModifierValue.Add(2))]),
                    ]),
            ]));
        entry.MarkResourcesSynced();
        entry.EnsureSettlementContext(
            ["hero"],
            [new BattleSettlementLedgerPlayerResource("hero", Hp: 91, Mp: 23)],
            ["hero"]);
        entry.MarkExperienceApplied("hero");
        entry.MarkExperienceComplete();
        entry.MarkCurrencyApplied();
        entry.MarkRewardsApplied();
        entry.MarkHistoryRecorded(3);
        entry.MarkOutboxEnqueued();
        entry.MarkCompleted();

        var saveGame = SaveGame.Create(state);
        Assert.Equal(46, SaveGame.CurrentVersion);
        Assert.Equal(SaveGame.BattleSettlementLedgerSaveSlotVersion, saveGame.Version);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        Assert.Contains("\"BattleSettlementLedger\"", json, StringComparison.Ordinal);

        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        var restored = Assert.Single(roundTripped!.RestoreBattleSettlementLedger().Entries);
        Assert.Equal("battle_run_v46", restored.RunId);
        Assert.Equal("battle_v46", restored.BattleId);
        Assert.Equal(BattleResultProjectionOutcomes.Win, restored.Outcome);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, restored.Status);
        Assert.True(restored.RewardsFinalized);
        Assert.Equal(BattleHistorySources.Arena, restored.Source);
        Assert.NotNull(restored.Rewards);
        Assert.Equal(17, restored.Rewards!.ExperiencePerMember);
        Assert.Equal(88, restored.Rewards.Silver);
        Assert.Equal(1, restored.Rewards.Gold);
        var drop = Assert.Single(restored.Rewards.Drops);
        Assert.Equal(BattleHistoryRewardDropKinds.Equipment, drop.Kind);
        Assert.Equal("equipment_v46", drop.ContentId);
        var roll = Assert.Single(drop.Rolls);
        Assert.Equal("roll_1", roll.Key);
        Assert.Equal(EquipmentRandomAffixKind.AttackCombo, roll.Kind);
        var affix = Assert.IsType<StatModifierAffix>(Assert.Single(roll.Affixes));
        Assert.Equal(StatType.Attack, affix.Stat);
        Assert.Equal(ModifierValue.Add(2), affix.Value);
        Assert.True(restored.ResourcesSynced);
        Assert.True(restored.HasSettlementContext);
        Assert.Equal(["hero"], restored.RewardCharacterIds);
        Assert.Equal(["hero"], restored.SelectedCharacterIds);
        var resource = Assert.Single(restored.PlayerResources);
        Assert.Equal("hero", resource.CharacterId);
        Assert.Equal(91, resource.Hp);
        Assert.Equal(23, resource.Mp);
        Assert.True(restored.ExperienceApplied);
        Assert.True(restored.CurrencyApplied);
        Assert.True(restored.RewardsApplied);
        Assert.True(restored.HistoryRecorded);
        Assert.Equal(3, restored.HistoryEntryNumber);
        Assert.True(restored.OutboxEnqueued);
    }

    [Fact]
    public void SaveGame_CurrentVersionRetainsRunFeatureStates()
    {
        var sourceSession = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        sourceSession.State.SkillMastery.AddMaxLevelBonus("skill_a", 3);
        var saveGame = sourceSession.SaveGameService.CreateSave();
        var upgraded = saveGame.UpgradeToCurrent();
        var restored = upgraded.RestoreRunFeatureStates(TestContentFactory.CreateRepository());

        Assert.Equal(SaveGame.CurrentVersion, upgraded.Version);
        Assert.Equal(3, restored.SkillMastery.GetMaxLevelBonus("skill_a"));
    }

	[Fact]
	public void SaveGame_RoundTripsZhaoyeCampaignState()
	{
		var campaign = new ZhaoyeCampaignState();
		campaign.SetChapterOneResult(3, 1, "proof", false, true, "placed");
		campaign.CompleteScene("zyty.c01.stop_cloud_placement");
		campaign.SetChapterTwoResult("shared", "ally", 5, true, true, "reform");
		campaign.CompleteScene("zyty.c02.archive_vault");
		campaign.SetChapterThreeResult("independent", "public", 4, "secure", "full", "cofounder", "shared", 4);
		campaign.CompleteScene("zyty.c03.stop_cloud_defense");
		campaign.MarkSecondLampLost("allied", true, 20, 0, 15, true, "hostile");
		campaign.CompleteScene("zyty.c04.south_sea");
		campaign.CommitChapterFourRecovery("sea_league_duel", 0, 1, "trusted", "hostile");
		campaign.CompleteScene("zyty.c04.tide_recovery");
		campaign.SetCurrentChapter(5);

		var saveGame = SaveGame.Create(
			new AdventureState(),
			new Party(),
			new Inventory(),
			new ChestState(),
			new EquipmentInstanceFactory(),
			new CurrencyState(),
			new ClockState(),
			new LocationState(),
			new MapEventProgressState(),
			new WorldTriggerState(),
			zhaoyeCampaignState: campaign);
		var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
		var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

		Assert.NotNull(roundTripped);
		Assert.Equal(SaveGame.CurrentVersion, roundTripped!.Version);
		var restored = roundTripped.RestoreZhaoyeCampaignState();
		Assert.Equal(5, restored.CurrentChapter);
		Assert.Equal("proof", restored.HeyiDebtResolution);
		Assert.Equal("shared", restored.ArchiveControl);
		Assert.Equal("public", restored.BlackSandAccount);
		Assert.True(restored.HasCompletedScene("zyty.c03.stop_cloud_defense"));
		Assert.Equal("placed", restored.SecondLampState);
		Assert.Equal("yeque", restored.SecondLampOwner);
		Assert.Equal("trusted", restored.LiuJingtaoRelation);
		Assert.True(restored.LiuJingtaoJoined);
		Assert.Equal(20, restored.OldFleetLossPercent);
		Assert.Equal(0, restored.CargoLossPercent);
		Assert.True(restored.LiuMainShipLost);
		Assert.Equal(15, restored.SouthSeaSupplyReductionPercent);
		Assert.True(restored.CentralizedRuleBias);
		Assert.Equal(1, restored.LampLossCount);
		Assert.Equal("sea_league_duel", restored.RecoveryRoute);
		Assert.Equal(0, restored.RecoveryCostPercent);
		Assert.Equal(1, restored.RecoveryInjuries);
		Assert.Equal("hostile", restored.PirateHostility);
		Assert.True(restored.HasCompletedScene("zyty.c04.tide_recovery"));
	}

    [Fact]
    public void SaveGameService_LoadSave_RejectsLegacyVersion()
    {
        var repository = TestContentFactory.CreateRepository();
        var sourceSession = new GameSession(new GameState(), repository);
        var saveGame = sourceSession.SaveGameService.CreateSave();
        var legacySaveGame = saveGame with { Version = 39 };

        var targetState = new GameState();
        targetState.Quests.AcceptQuest("old_quest", null, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        var targetSession = new GameSession(targetState, repository);

        var error = Assert.Throws<SaveMigrationException>(() => targetSession.SaveGameService.LoadSave(legacySaveGame));
        Assert.Equal(SaveDiagnosticCodes.VersionUnsupported, error.Code);
    }

    [Fact]
    public void SaveGame_RoundTripsLifeOriginState()
    {
        var lifeOrigin = new LifeOriginState();
        lifeOrigin.SetEntry("origin", "出身_农家");
        lifeOrigin.SetEntry("personality", "性格_仁厚");
        lifeOrigin.SetEntry("ambition", "志向_行侠");
        lifeOrigin.SetEntry("crisis", "危机_勇义");
        lifeOrigin.SetEntry("encounter", "奇遇_秘籍");
        lifeOrigin.SetEntry("trait", "天生武骨");
        lifeOrigin.SetEntry("history", "经历_灵鱼相救");
        lifeOrigin.SetEntry("history", "经历_灵鱼相救");

        var saveGame = SaveGame.Create(
            new AdventureState(),
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            lifeOriginState: lifeOrigin);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"LifeOriginState\"", json, StringComparison.Ordinal);
        Assert.Contains("\"OriginId\":\"出身_农家\"", json, StringComparison.Ordinal);
        var restored = roundTripped!.RestoreLifeOriginState();
        Assert.Equal("出身_农家", restored.OriginId);
        Assert.Equal("性格_仁厚", restored.PersonalityId);
        Assert.Equal("志向_行侠", restored.AmbitionId);
        Assert.Equal("危机_勇义", restored.CrisisId);
        Assert.Equal("奇遇_秘籍", restored.EncounterId);
        Assert.Equal(["天生武骨"], restored.TraitIds);
        Assert.Equal(["经历_灵鱼相救"], restored.HistoryEventIds);
    }

    [Fact]
    public void SaveGame_RoundTripsLifeOriginSelectedTalents()
    {
        var lifeOrigin = new LifeOriginState();
        lifeOrigin.SetSelectedTalent("hero", "sample_spirit_seed");

        var saveGame = SaveGame.Create(
            new AdventureState(),
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            lifeOriginState: lifeOrigin);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"SelectedTalentIdsByCharacter\"", json, StringComparison.Ordinal);
        var restored = roundTripped!.RestoreLifeOriginState();
        Assert.Equal("sample_spirit_seed", restored.GetSelectedTalent("hero"));
    }

    [Fact]
    public void SaveGame_RoundTripsMudSessionState()
    {
        var mudSession = new MudSessionState();
        mudSession.SetCurrentRoom("crossroad");
        mudSession.MarkVisited("gate");
        mudSession.AppendOutput("Room: Crossroad");
        mudSession.AppendOutput("A stone road splits here.");

        var saveGame = SaveGame.Create(
            new AdventureState(),
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            mudSessionState: mudSession);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"MudSessionState\"", json, StringComparison.Ordinal);
        Assert.Contains("\"CurrentRoomId\":\"crossroad\"", json, StringComparison.Ordinal);
        var restored = roundTripped!.RestoreMudSessionState();
        Assert.Equal("crossroad", restored.CurrentRoomId);
        Assert.Equal(["crossroad", "gate"], restored.VisitedRoomIds.OrderBy(static id => id).ToArray());
        Assert.Equal(["Room: Crossroad", "A stone road splits here."], restored.OutputBuffer);
    }

    [Fact]
    public void SaveGame_RoundTripsWorldInteractionState()
    {
        var worldInteractions = new WorldInteractionState();
        var clock = ClockState.Restore(new ClockRecord(1, 1, 1, TimeSlot.Chen));
        worldInteractions.RecordActionExecuted("mud:crossroad|reward", clock, 3);

        var saveGame = SaveGame.Create(
            new AdventureState(),
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            clock,
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            worldInteractionState: worldInteractions);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"WorldInteractionState\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Key\":\"mud:crossroad|reward\"", json, StringComparison.Ordinal);
        var restored = roundTripped!.RestoreWorldInteractionState();
        var actionState = Assert.Single(restored.ActionStates.Values);
        Assert.Equal("mud:crossroad|reward", actionState.Key);
        Assert.Equal(1, actionState.ExecutionCount);
        Assert.NotNull(actionState.NextAvailableAt);
        Assert.Equal(TimeSlot.Wei, actionState.NextAvailableAt!.TimeSlot);
    }

    [Fact]
    public void SaveGame_RoundTripsWorldMapState()
    {
        var worldMap = new WorldMapState();
        worldMap.SetCurrentZone("kaifeng");
        worldMap.UnlockZone("huashan");

        var saveGame = SaveGame.Create(
            new AdventureState(),
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            worldMapState: worldMap);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"WorldMapState\"", json, StringComparison.Ordinal);
        Assert.Contains("\"CurrentZoneId\":\"kaifeng\"", json, StringComparison.Ordinal);
        var restored = roundTripped!.RestoreWorldMapState();
        Assert.Equal("kaifeng", restored.CurrentZoneId);
        Assert.Equal(["fanchen_town", "huashan", "kaifeng"], restored.UnlockedZoneIds.OrderBy(static id => id).ToArray());
    }

    [Fact]
    public void SaveGame_RoundTripsEventState()
    {
        var events = new EventState();
        events.RecordEvent("life_10003");
        events.RecordEvent("life_10003");
        events.RecordEvent("world_market");

        var lifeOrigin = new LifeOriginState();
        lifeOrigin.ChangeAttribute("STR", 2);
        lifeOrigin.ChangeAttribute("SPR", -1);

        var saveGame = SaveGame.Create(
            new AdventureState(),
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            lifeOriginState: lifeOrigin,
            eventState: events);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"EventState\"", json, StringComparison.Ordinal);
        var restoredEvents = roundTripped!.RestoreEventState();
        Assert.True(restoredEvents.HasSeen("life_10003"));
        Assert.True(restoredEvents.HasSeen("world_market"));
        Assert.Equal(2, restoredEvents.GetTriggerCount("life_10003"));
        Assert.Equal(1, restoredEvents.GetTriggerCount("world_market"));
        Assert.Equal(3, restoredEvents.TotalEventsTriggered);

        var restoredLifeOrigin = roundTripped.RestoreLifeOriginState();
        Assert.Equal(2, restoredLifeOrigin.GetAttribute("STR"));
        Assert.Equal(-1, restoredLifeOrigin.GetAttribute("SPR"));
    }

    [Fact]
    public void AdventureStateRecord_DeserializesLegacyRecordWithoutWorldview()
    {
        const string json = """
            {
              "Round": 2,
              "Difficulty": "hard",
              "SectId": null,
              "Morality": 48,
              "FavorabilityByTarget": null,
              "Rank": 1.5
            }
            """;

        var record = JsonSerializer.Deserialize<AdventureStateRecord>(json, GameJson.Default);

        Assert.NotNull(record);
        var adventure = AdventureState.Restore(record!);
        Assert.Equal(2, adventure.Round);
        Assert.Equal(GameDifficulty.Hard, adventure.Difficulty);
        Assert.Equal(48, adventure.Morality);
        Assert.Equal(1.5d, adventure.Rank);
        Assert.Equal(string.Empty, adventure.WorldviewId);
    }

    [Fact]
    public void RestoreCharacters_IgnoresDefinitionSkillMaxLevels()
    {
        var externalSkill = TestContentFactory.CreateExternalSkill("blade");
        var internalSkill = TestContentFactory.CreateInternalSkill("inner");
        var definition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            externalSkills: [new InitialExternalSkillEntryDefinition(externalSkill, MaxLevel: 8)],
            internalSkills: [new InitialInternalSkillEntryDefinition(internalSkill, MaxLevel: 9)]);
        var repository = TestContentFactory.CreateRepository(
            characters: [definition],
            externalSkills: [externalSkill],
            internalSkills: [internalSkill]);
        var character = TestContentFactory.CreateCharacterInstance("hero", definition, new EquipmentInstanceFactory());

        var saveGame = SaveGame.Create(
            new AdventureState(),
            CreateReserveParty(character),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState());

        var restored = saveGame.RestoreCharacters(repository)["hero"];

        Assert.Equal(20, restored.GetExternalSkills().Single().MaxLevel);
        Assert.Equal(20, restored.GetInternalSkills().Single().MaxLevel);
    }

    [Fact]
    public void SaveGame_RoundTripsSpecialBattleState()
    {
        var specialBattle = new SpecialBattleState();
        specialBattle.SetZhenlongqijuLevel(3);
        specialBattle.MarkTrialCompleted("阿青");
        specialBattle.AddTowerRewardClaim("华山论剑", "华山第一战", "镇岳剑");
        specialBattle.AddTowerRewardClaim("华山论剑", "华山第一战", "镇岳剑");

        var saveGame = SaveGame.Create(
            new AdventureState(),
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            specialBattleState: specialBattle);

        var restored = saveGame.RestoreSpecialBattleState();

        Assert.Equal(3, restored.ZhenlongqijuLevel);
        Assert.True(restored.IsTrialCompleted("阿青"));
        Assert.Equal(2, restored.GetTowerRewardClaimCount("华山论剑", "华山第一战", "镇岳剑"));
    }

    [Fact]
    public void SaveGame_SerializesBaseStatKeysUsingStableEnumNames()
    {
        var definition = TestContentFactory.CreateCharacterDefinition("hero_knight");

        var character = TestContentFactory.CreateCharacterInstance("char_001", definition);
        character.GrantStatPoints(2);
        character.AllocateStat(StatType.Bili, 2);

        var saveGame = SaveGame.Create(new AdventureState(), CreateReserveParty(character), new Inventory(), new ChestState(), new EquipmentInstanceFactory(), new CurrencyState(), new ClockState(), new LocationState(), new MapEventProgressState(), new WorldTriggerState());
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);

        Assert.Contains("\"bili\":2", json, StringComparison.Ordinal);

        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);
        Assert.NotNull(roundTripped);
        Assert.Equal(2, roundTripped!.Characters[0].BaseStats[StatType.Bili]);
    }

    [Fact]
    public void CurrencyState_AddsSpendsAndRejectsInvalidAmounts()
    {
        var currency = new CurrencyState();

        currency.AddSilver(120);
        currency.AddGold(7);
        currency.SpendSilver(45);
        currency.SpendGold(2);

        Assert.Equal(75, currency.Silver);
        Assert.Equal(5, currency.Gold);
        Assert.True(currency.CanSpendSilver(75));
        Assert.True(currency.CanSpendGold(5));
        Assert.False(currency.CanSpendSilver(76));
        Assert.False(currency.CanSpendGold(6));
        Assert.Throws<InvalidOperationException>(() => currency.SpendSilver(76));
        Assert.Throws<InvalidOperationException>(() => currency.SpendGold(6));
        Assert.Throws<ArgumentOutOfRangeException>(() => currency.AddSilver(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => currency.AddGold(-1));
    }

    [Fact]
    public void CurrencyState_ChangesCurrencyBySignedDelta()
    {
        var currency = new CurrencyState();

        currency.ChangeSilver(100);
        currency.ChangeGold(8);
        currency.ChangeSilver(-35);
        currency.ChangeGold(-3);
        currency.ChangeSilver(0);
        currency.ChangeGold(0);

        Assert.Equal(65, currency.Silver);
        Assert.Equal(5, currency.Gold);
        Assert.Throws<InvalidOperationException>(() => currency.ChangeSilver(-66));
        Assert.Throws<InvalidOperationException>(() => currency.ChangeGold(-6));
        Assert.Throws<ArgumentOutOfRangeException>(() => currency.ChangeSilver(int.MinValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => currency.ChangeGold(int.MinValue));
    }

    [Fact]
    public void SaveGame_RoundTripsCurrency()
    {
        var definition = TestContentFactory.CreateCharacterDefinition("hero_knight");
        var character = TestContentFactory.CreateCharacterInstance("char_001", definition);
        var repository = TestContentFactory.CreateRepository(characters: [definition]);
        var currency = new CurrencyState();
        currency.AddSilver(320);
        currency.AddGold(12);

        var saveGame = SaveGame.Create(new AdventureState(), CreateReserveParty(character), new Inventory(), new ChestState(), new EquipmentInstanceFactory(), currency, new ClockState(), new LocationState(), new MapEventProgressState(), new WorldTriggerState());
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"Silver\":320", json, StringComparison.Ordinal);
        Assert.Contains("\"Gold\":12", json, StringComparison.Ordinal);
        Assert.Empty(roundTripped!.RestoreCharacters(repository).Values.Single().EquippedItems);
        var restoredCurrency = roundTripped.RestoreCurrency();
        Assert.Equal(320, restoredCurrency.Silver);
        Assert.Equal(12, restoredCurrency.Gold);
    }

    [Fact]
    public void SaveGame_RoundTripsClock()
    {
        var definition = TestContentFactory.CreateCharacterDefinition("hero_knight");
        var character = TestContentFactory.CreateCharacterInstance("char_001", definition);
        var clock = new ClockState();
        clock.AdvanceTimeSlots(10);
        clock.AdvanceDays(397);

        var saveGame = SaveGame.Create(new AdventureState(), CreateReserveParty(character), new Inventory(), new ChestState(), new EquipmentInstanceFactory(), new CurrencyState(), clock, new LocationState(), new MapEventProgressState(), new WorldTriggerState());
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"Year\":2", json, StringComparison.Ordinal);
        Assert.Contains("\"Month\":2", json, StringComparison.Ordinal);
        Assert.Contains("\"Day\":9", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"TotalDays\"", json, StringComparison.Ordinal);
        Assert.Contains("\"TimeSlot\":\"Yin\"", json, StringComparison.Ordinal);
        var restoredClock = roundTripped!.RestoreClock();
        Assert.Equal(2, restoredClock.Year);
        Assert.Equal(2, restoredClock.Month);
        Assert.Equal(9, restoredClock.Day);
        Assert.Equal(398, restoredClock.TotalDays);
        Assert.Equal(TimeSlot.Yin, restoredClock.TimeSlot);
    }

    [Fact]
    public void SaveGame_RoundTripsLocation()
    {
        var definition = TestContentFactory.CreateCharacterDefinition("hero_knight");
        var character = TestContentFactory.CreateCharacterInstance("char_001", definition);
        var location = new LocationState();
        location.ChangeMap("nanxian_house");
        location.SetLargeMapPosition("world", new MapPosition(512, 410));
        location.SetLargeMapPosition("jiangnan", new MapPosition(24, 36));

        var saveGame = SaveGame.Create(new AdventureState(), CreateReserveParty(character), new Inventory(), new ChestState(), new EquipmentInstanceFactory(), new CurrencyState(), new ClockState(), location, new MapEventProgressState(), new WorldTriggerState());
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"CurrentMapId\":\"nanxian_house\"", json, StringComparison.Ordinal);
        Assert.Contains("\"LargeMapPositions\"", json, StringComparison.Ordinal);
        Assert.Contains("\"world\"", json, StringComparison.Ordinal);
        Assert.Contains("\"jiangnan\"", json, StringComparison.Ordinal);
        Assert.Contains("\"X\":512", json, StringComparison.Ordinal);
        Assert.Contains("\"Y\":410", json, StringComparison.Ordinal);
        var restoredLocation = roundTripped!.RestoreLocation();
        Assert.Equal("nanxian_house", restoredLocation.CurrentMapId);
        Assert.Equal(new MapPosition(512, 410), restoredLocation.GetLargeMapPosition("world"));
        Assert.Equal(new MapPosition(24, 36), restoredLocation.GetLargeMapPosition("jiangnan"));
        Assert.Equal(MapPosition.Zero, restoredLocation.GetLargeMapPosition("unknown"));
    }

    [Fact]
    public void SaveGame_RoundTripsMapEventProgress()
    {
        var definition = TestContentFactory.CreateCharacterDefinition("hero_knight");
        var character = TestContentFactory.CreateCharacterInstance("char_001", definition);
        var mapEventProgress = new MapEventProgressState();
        mapEventProgress.MarkCompleted("world|village|0");
        mapEventProgress.MarkCompleted("world|sect_gate|1");

        var saveGame = SaveGame.Create(
            new AdventureState(),
            CreateReserveParty(character),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            mapEventProgress,
            new WorldTriggerState());
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"MapEventProgress\"", json, StringComparison.Ordinal);
        Assert.Contains("world|village|0", json, StringComparison.Ordinal);
        var restoredProgress = roundTripped!.RestoreMapEventProgress();
        Assert.True(restoredProgress.IsCompleted("world|village|0"));
        Assert.True(restoredProgress.IsCompleted("world|sect_gate|1"));
        Assert.False(restoredProgress.IsCompleted("world|unknown|0"));
    }

    [Fact]
    public void SaveGame_RoundTripsStoryState()
    {
        var definition = TestContentFactory.CreateCharacterDefinition("hero_knight");
        var character = TestContentFactory.CreateCharacterInstance("char_001", definition);
        var story = new StoryState();
        story.SetVariable("hero_name", ExprValue.FromString("张无忌"));
        story.SetVariable("met_nanxian", ExprValue.FromBoolean(true));
        story.SetVariable("boss_level", ExprValue.FromNumber(12));
        story.MarkCompleted("新手村_南贤开场");
        story.MarkCompleted("新手村_南贤");
        story.SetLastStory("新手村_南贤");
        var clock = new ClockState();
        story.SetTimeKey("襄阳急报", clock, 5, "襄阳_超时");

        var saveGame = SaveGame.Create(
            new AdventureState(),
            CreateReserveParty(character),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            clock,
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            storyState: story);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"StoryState\"", json, StringComparison.Ordinal);
        Assert.Contains("\"LastStoryId\"", json, StringComparison.Ordinal);
        var restoredStory = roundTripped!.RestoreStoryState();
        Assert.True(restoredStory.IsStoryCompleted("新手村_南贤开场"));
        Assert.True(restoredStory.IsStoryCompleted("新手村_南贤"));
        Assert.Equal("新手村_南贤", restoredStory.LastStoryId);
        Assert.True(restoredStory.TryGetVariable("hero_name", out var heroName));
        Assert.Equal(ExprValueKind.String, heroName.Kind);
        Assert.Equal("张无忌", heroName.Text);
        Assert.True(restoredStory.TryGetVariable("met_nanxian", out var metNanxian));
        Assert.True(metNanxian.Boolean);
        Assert.True(restoredStory.TryGetVariable("boss_level", out var bossLevel));
        Assert.Equal(12d, bossLevel.Number);
        var timeKey = Assert.Single(restoredStory.TimeKeys.Values);
        Assert.Equal("襄阳急报", timeKey.Key);
        Assert.Equal(5, timeKey.LimitDays);
        Assert.Equal("襄阳_超时", timeKey.TargetStoryId);
        Assert.Equal(6, timeKey.DeadlineAt.Day);
    }

    [Fact]
    public void SaveGame_RoundTripsJournal()
    {
        var definition = TestContentFactory.CreateCharacterDefinition("hero_knight");
        var character = TestContentFactory.CreateCharacterInstance("char_001", definition);
        var journal = new JournalState();
        var clock = ClockState.Restore(new ClockRecord(2, 3, 4, TimeSlot.You));
        journal.Append(clock, "初入襄阳");
        clock.AdvanceDays(1);
        journal.Append(clock, "夜探敌营");

        var saveGame = SaveGame.Create(
            new AdventureState(),
            CreateReserveParty(character),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            storyState: new StoryState(),
            journal: journal);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Contains("\"Journal\"", json, StringComparison.Ordinal);
        Assert.Contains("初入襄阳", json, StringComparison.Ordinal);
        var restoredJournal = roundTripped!.RestoreJournal();
        Assert.Equal(2, restoredJournal.Entries.Count);
        Assert.Equal("初入襄阳", restoredJournal.Entries[0].Text);
        Assert.Equal(2, restoredJournal.Entries[0].Timestamp.Year);
        Assert.Equal(3, restoredJournal.Entries[0].Timestamp.Month);
        Assert.Equal(4, restoredJournal.Entries[0].Timestamp.Day);
        Assert.Equal(TimeSlot.You, restoredJournal.Entries[0].Timestamp.TimeSlot);
        Assert.Equal("夜探敌营", restoredJournal.Entries[1].Text);
    }

    [Fact]
    public void SaveGame_RoundTripsCharacterGrowTemplateOverride()
    {
        var defaultGrowth = TestContentFactory.CreateGrowTemplate("default", new Dictionary<StatType, int>());
        var wandererGrowth = TestContentFactory.CreateGrowTemplate("wanderer", new Dictionary<StatType, int>());
        var definition = TestContentFactory.CreateCharacterDefinition("hero_knight", growTemplate: "default");
        var repository = TestContentFactory.CreateRepository(
            characters: [definition],
            growTemplates: [defaultGrowth, wandererGrowth]);
        var character = TestContentFactory.CreateCharacterInstance("char_001", definition);
        character.GrowTemplateId = "wanderer";

        var saveGame = SaveGame.Create(
            new AdventureState(),
            CreateReserveParty(character),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            new ClockState(),
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState());

        var restored = saveGame.RestoreCharacters(repository)["char_001"];

        Assert.Equal("wanderer", restored.GrowTemplateId);
        Assert.Equal("default", restored.Definition.GrowTemplate);
    }

    private static Party CreateReserveParty(params CharacterInstance[] characters)
    {
        var party = new Party();
        foreach (var character in characters)
        {
            party.AddReserve(character);
        }

        return party;
    }
}
