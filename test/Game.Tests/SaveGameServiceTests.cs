using Game.Application;
using Game.Core.Artifact;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Persistence;
using Game.Core.Mount;
using Game.Core.Roster;
using Game.Core.Serialization;
using Game.Core.Story;
using Game.Core.WorldBoss;
using System.Text.Json;

using Game.Foundation.Serialization;

namespace Game.Tests;

public sealed class SaveGameServiceTests
{
    [Fact]
    public void SaveGameService_RoundTripsPartyAndCharacters()
    {
        var basicAttack = TestContentFactory.CreateExternalSkill("basic_attack");
        var definition = TestContentFactory.CreateCharacterDefinition(
            "hero_knight",
            externalSkills: [new InitialExternalSkillEntryDefinition(basicAttack)]);

        var repository = TestContentFactory.CreateRepository(
            characters: [definition],
            externalSkills: [basicAttack]);

        var first = TestContentFactory.CreateCharacterInstance("char_001", definition);
        first.Name = "Knight Alpha";
        var second = TestContentFactory.CreateCharacterInstance("char_002", definition);
        second.Name = "Knight Beta";
        var follower = TestContentFactory.CreateCharacterInstance("char_003", definition);
        follower.Name = "Knight Gamma";
        var reserve = TestContentFactory.CreateCharacterInstance("char_004", definition);
        reserve.Name = "Knight Delta";

        var party = new Party();
        party.AddMember(first);
        party.AddMember(second);
        party.AddFollower(follower);
        party.AddReserve(reserve);

        var state = new GameState();
        state.SetParty(party);
        state.Currency.AddSilver(140);
        state.Currency.AddGold(6);
        state.Clock.AdvanceTimeSlots(9);
        state.Clock.AdvanceDays(31);
        state.Location.ChangeMap("sample_map");
        state.Location.SetLargeMapPosition("world", new MapPosition(512, 410));
        state.MapEventProgress.MarkCompleted("world|village|0");
        state.WorldInteractions.RecordActionExecuted("map:world|village|0", state.Clock, 2);
        state.Story.SetVariable("tutorial_finished", ExprValue.FromBoolean(true));
        state.Story.MarkCompleted("tutorial_start");
        state.Story.SetLastStory("tutorial_start");
        state.Journal.Append(ClockState.Restore(new ClockRecord(1, 2, 3, TimeSlot.Chou)), "visited Nanxian");
        var session = new GameSession(state, repository);
        var service = session.SaveGameService;

        var saveGame = service.CreateSave();
        service.LoadSave(saveGame);

        Assert.Equal(["char_001", "char_002"], session.State.Party.Members.Select(member => member.Id).ToArray());
        Assert.Equal(["char_003"], session.State.Party.Followers.Select(member => member.Id).ToArray());
        Assert.Equal(["char_004"], session.State.Party.Reserves.Select(member => member.Id).ToArray());
        Assert.Equal(140, session.State.Currency.Silver);
        Assert.Equal(6, session.State.Currency.Gold);
        Assert.Equal(1, session.State.Clock.Year);
        Assert.Equal(2, session.State.Clock.Month);
        Assert.Equal(3, session.State.Clock.Day);
        Assert.Equal(32, session.State.Clock.TotalDays);
        Assert.Equal(TimeSlot.Chou, session.State.Clock.TimeSlot);
        Assert.Equal("sample_map", session.State.Location.CurrentMapId);
        Assert.Equal(new MapPosition(512, 410), session.State.Location.GetLargeMapPosition("world"));
        Assert.True(session.State.MapEventProgress.IsCompleted("world|village|0"));
        Assert.True(session.State.WorldInteractions.ActionStates.TryGetValue("map:world|village|0", out var interactionState));
        Assert.Equal(1, interactionState!.ExecutionCount);
        Assert.NotNull(interactionState.NextAvailableAt);
        Assert.True(session.State.Story.IsStoryCompleted("tutorial_start"));
        Assert.Equal("tutorial_start", session.State.Story.LastStoryId);
        Assert.True(session.State.Story.TryGetVariable("tutorial_finished", out var tutorialFinished));
        Assert.True(tutorialFinished.Boolean);
        var journalEntry = Assert.Single(session.State.Journal.Entries);
        Assert.Equal("visited Nanxian", journalEntry.Text);
    }

    [Fact]
    public void SaveGameService_RestoresWorldMapStateIntoExistingService()
    {
        var state = new GameState();
        state.WorldMap.SetCurrentZone("kaifeng");
        state.WorldMap.UnlockZone("huashan");
        var session = new GameSession(state, TestContentFactory.CreateRepository(
            worldZones:
            [
                new WorldZoneDefinition
                {
                    Id = "changan",
                    Name = "Changan",
                    Type = ZoneType.City,
                    Tier = 1,
                    Connects = ["kaifeng"],
                },
                new WorldZoneDefinition
                {
                    Id = "kaifeng",
                    Name = "Kaifeng",
                    Type = ZoneType.City,
                    Tier = 2,
                    Connects = ["changan", "huashan"],
                },
                new WorldZoneDefinition
                {
                    Id = "huashan",
                    Name = "Huashan",
                    Type = ZoneType.Sect,
                    Tier = 3,
                    Connects = ["kaifeng"],
                },
            ]));

        var saveGame = session.SaveGameService.CreateSave();
        session.State.WorldMap.SetCurrentZone("changan");

        session.SaveGameService.LoadSave(saveGame);

        Assert.Equal("kaifeng", session.State.WorldMap.CurrentZoneId);
        Assert.Equal("kaifeng", session.WorldMapService.CurrentZoneId);
        Assert.Contains("huashan", session.WorldMapService.UnlockedZoneIds);
        Assert.True(session.WorldMapService.TravelTo("huashan"));
        Assert.Equal("huashan", session.State.WorldMap.CurrentZoneId);
    }

    [Fact]
    public void SaveGameService_RoundTripsRunFeatureStatesByStableDefinitionId()
    {
        var artifactDefinition = new ArtifactDefinition(
            "artifact_1", "Artifact", "", ArtifactTier.Rare, ArtifactCategory.Support, 1,
            new Dictionary<string, int>(), ["artifact_skill"], 0.2);
        var mountDefinition = new MountDefinition(
            "mount_1", "Mount", "", MountKind.Horse, MountQuality.Epic, 0.3, 120);
        var companionTemplate = new CompanionTemplate(
            "companion_1", "Companion", "", CompanionType.Ally, CompanionQuality.Hero,
            new Dictionary<string, int>(), 2, ["companion_skill"]);
        var bossDefinition = new WorldBossDefinition(
            "boss_1", "Boss", "", BossDifficulty.World, 1000, 100, 50, 1, 1,
            [new BossPhaseEffect(PhaseTrigger.HpBelow50, "Rage")]);
        var repository = TestContentFactory.CreateRepository(
            artifacts: [artifactDefinition],
            mounts: [mountDefinition],
            companions: [companionTemplate],
            worldBosses: [bossDefinition]);
        var state = new GameState();
        state.Alchemist.AlchemyLevel = 4;
        state.Alchemist.UnlockedAlchemyRecipes.Add("recipe_1");
        state.Home.UpgradeBuilding(Game.Core.Home.BuildingType.AlchemyRoom);
        state.Bonds.AddFavorability("npc_1", 345);
        state.Venues.RecordVisit("venue_1");
        state.Formations.Learn("formation_1");
        state.Dungeons.DailyCompletions["dungeon_1"] = 2;
        state.Activities.DailyActivityPoints = 30;
        state.Activities.LastDailyReset = DateTime.UtcNow.Date;
        state.Activities.LastWeeklyReset = DateTime.UtcNow.Date;
        state.Skills.LearnSkill("skill_1");
        state.Warehouse.Personal.AddItem("item_1", 3);
        state.QuickSlots.SetSlot(0, "item_1");
        state.Economy.Wallet.SpiritStone = 88;
        state.Factions.AddReputation("faction_1", 40);

        var artifact = new ArtifactInstance("artifact_instance_1", artifactDefinition);
        artifact.BindTo("hero");
        state.Artifacts.AddArtifact(artifact);
        state.Artifacts.EquipTo(artifact.Id, "hero");
        var mount = new MountInstance("mount_instance_1", mountDefinition);
        mount.BindTo("hero");
        mount.AddExperience(150);
        state.Mounts.AddMount(mount);
        state.Mounts.MountCharacter(mount.InstanceId, "hero");
        var companion = new CompanionInstance("companion_instance_1", companionTemplate);
        companion.AddExperience(150);
        state.Roster.AddCompanion(companion);
        state.Roster.ActiveFormation.Add(companion.InstanceId);
        state.WorldBoss.SpawnBoss(bossDefinition, "boss_instance_1");
        state.WorldBoss.ActiveBosses[0].TakeDamage(250);
        state.WorldBoss.RecordDamage("hero", 250);

        var session = new GameSession(state, repository);
        var save = session.SaveGameService.CreateSave();
        var json = JsonSerializer.Serialize(save, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.DoesNotContain("\"Definition\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Template\"", json, StringComparison.Ordinal);
        session.SaveGameService.LoadSave(roundTripped!);

        Assert.Equal(4, session.State.Alchemist.AlchemyLevel);
        Assert.Contains("recipe_1", session.State.Alchemist.UnlockedAlchemyRecipes);
        Assert.Equal(1, session.State.Home.GetBuildingLevel(Game.Core.Home.BuildingType.AlchemyRoom));
        Assert.Equal(345, session.State.Bonds.Bonds["npc_1"].Favorability);
        Assert.Equal(1, session.State.Venues.GetVisitCount("venue_1"));
        Assert.Contains("formation_1", session.State.Formations.KnownFormations);
        Assert.Equal(2, session.State.Dungeons.DailyCompletions["dungeon_1"]);
        Assert.Equal(30, session.State.Activities.DailyActivityPoints);
        Assert.Contains("skill_1", session.State.Skills.LearnedSkillIds);
        Assert.Equal(3, session.State.Warehouse.Personal.Slots.Single().Quantity);
        Assert.Equal("item_1", session.State.QuickSlots.GetSlot(0));
        Assert.Equal(88, session.State.Economy.Wallet.SpiritStone);
        Assert.Equal(40, session.State.Factions.GetReputation("faction_1"));
        Assert.Same(artifactDefinition, session.State.Artifacts.Artifacts["artifact_instance_1"].Definition);
        Assert.Equal("artifact_instance_1", session.State.Artifacts.EquippedArtifactIds["hero"]);
        Assert.Same(mountDefinition, session.State.Mounts.Mounts["mount_instance_1"].Definition);
        Assert.Equal(2, session.State.Mounts.Mounts["mount_instance_1"].Level);
        Assert.Same(companionTemplate, session.State.Roster.Companions["companion_instance_1"].Template);
        Assert.Equal(2, session.State.Roster.Companions["companion_instance_1"].Level);
        Assert.Same(bossDefinition, session.State.WorldBoss.ActiveBosses.Single().Definition);
        Assert.Equal(750, session.State.WorldBoss.ActiveBosses.Single().CurrentHp);
        Assert.Equal(250, session.State.WorldBoss.PlayerDamageRankings["hero"]);
    }
}
