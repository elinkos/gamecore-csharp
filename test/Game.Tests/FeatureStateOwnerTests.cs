using System.Text.Json;
using Game.Core.Artifact;
using Game.Core.Bond;
using Game.Core.Crafting;
using Game.Core.Dungeon;
using Game.Core.Economy;
using Game.Core.Faction;
using Game.Core.Formation;
using Game.Core.Home;
using Game.Core.Mount;
using Game.Core.Persistence;
using Game.Core.Roster;
using Game.Core.Skill;
using Game.Core.Serialization;
using Game.Core.Storage;
using Game.Core.Venue;
using Game.Core.WorldBoss;
using Xunit;

using Game.Foundation.Serialization;

namespace Game.Tests;

/// <summary>
/// feature-owned 存档 owner 专项验收（roadmap §8.2 / 封口清单「通用/feature-owned
/// SaveGame state round-trip」）：每个 owner 是该 feature 存档映射的唯一来源，
/// Save→JSON→Restore 往返保持状态事实，record 缺失时返回结构化默认状态。
/// 全量 SaveGame→LoadSave 管线往返另见 SaveGameServiceTests.RoundTripsRunFeatureStates*。
/// </summary>
public sealed class FeatureStateOwnerTests
{
    [Fact]
    public void OwnerFeatureIds_AreUniqueAndStable()
    {
        var featureIds = new List<string>
        {
            new AlchemistStateOwner().FeatureId,
            new HomeStateOwner().FeatureId,
            new BondStateOwner().FeatureId,
            new VenueStateOwner().FeatureId,
            new FormationStateOwner().FeatureId,
            new DungeonStateOwner().FeatureId,
            new ActivityStateOwner().FeatureId,
            new SkillStateOwner().FeatureId,
            new SkillMasteryStateOwner().FeatureId,
            new WarehouseStateOwner().FeatureId,
            new QuickSlotStateOwner().FeatureId,
            new EconomyStateOwner().FeatureId,
            new FactionStateOwner().FeatureId,
            new ArtifactStateOwner().FeatureId,
            new MountStateOwner().FeatureId,
            new RosterStateOwner().FeatureId,
            new WorldBossStateOwner().FeatureId,
            CardDuelStateOwner.FeatureIdValue,
        };

        Assert.Equal(featureIds.Count, featureIds.Distinct(StringComparer.Ordinal).Count());
        Assert.All(featureIds, id => Assert.False(string.IsNullOrWhiteSpace(id)));
    }

    [Fact]
    public void AlchemistStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new AlchemistStateOwner();
        var state = new AlchemistState { AlchemyLevel = 4, SmithingLevel = 2, EquippedFurnaceId = "furnace_1" };
        state.UnlockedAlchemyRecipes.Add("recipe_b");
        state.UnlockedAlchemyRecipes.Add("recipe_a");

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(4, restored.AlchemyLevel);
        Assert.Equal(2, restored.SmithingLevel);
        Assert.Equal("furnace_1", restored.EquippedFurnaceId);
        // 入档按 Ordinal 排序：顺序是存档字节稳定的一部分。
        Assert.Equal(["recipe_a", "recipe_b"], restored.UnlockedAlchemyRecipes.OrderBy(static id => id, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void HomeStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new HomeStateOwner();
        var state = new HomeState { Level = 3, SpiritEnergy = 40, MaxSpiritEnergy = 100 };
        state.BuildingLevels[BuildingType.AlchemyRoom] = 2;

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(3, restored.Level);
        Assert.Equal(40, restored.SpiritEnergy);
        Assert.Equal(100, restored.MaxSpiritEnergy);
        Assert.Equal(2, restored.BuildingLevels[BuildingType.AlchemyRoom]);
    }

    [Fact]
    public void BondStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new BondStateOwner();
        var state = new BondState();
        state.AddFavorability("npc_1", 345);

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(345, restored.Bonds["npc_1"].Favorability);
    }

    [Fact]
    public void VenueStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new VenueStateOwner();
        var state = new VenueServiceState();
        state.RecordVisit("venue_1");
        state.RecordVisit("venue_1");
        state.UnlockedVenues.Add("venue_2");

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(2, restored.GetVisitCount("venue_1"));
        Assert.Contains("venue_2", restored.UnlockedVenues);
    }

    [Fact]
    public void FormationStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new FormationStateOwner();
        var state = new FormationState { SkillLevel = 2, SkillExp = 30 };
        state.Learn("formation_1");

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(2, restored.SkillLevel);
        Assert.Equal(30, restored.SkillExp);
        Assert.Contains("formation_1", restored.KnownFormations);
    }

    [Fact]
    public void DungeonStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new DungeonStateOwner();
        var state = new DungeonState { LastDailyReset = DateTime.UtcNow.Date };
        state.DailyCompletions["dungeon_1"] = 2;
        state.DailyClaims["dungeon_1"] = 1;

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(DateTime.UtcNow.Date, restored.LastDailyReset);
        Assert.Equal(2, restored.DailyCompletions["dungeon_1"]);
        Assert.Equal(1, restored.DailyClaims["dungeon_1"]);
    }

    [Fact]
    public void SkillStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new SkillStateOwner();
        var state = new SkillState { SkillTreeLevel = 2, MaxEnergy = 90 };
        state.LearnSkill("skill_1");
        state.SkillProficiency["skill_1"] = 7;
        state.UnlockedNodeIds.Add("node_1");

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(2, restored.SkillTreeLevel);
        Assert.Equal(90, restored.MaxEnergy);
        Assert.Contains("skill_1", restored.LearnedSkillIds);
        Assert.Equal(7, restored.SkillProficiency["skill_1"]);
        Assert.Contains("node_1", restored.UnlockedNodeIds);
    }

    [Fact]
    public void SkillMasteryStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new SkillMasteryStateOwner();
        var state = new SkillMasteryState();
        state.SetMaxLevelBonus("skill_1", 3);

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(3, restored.MaxLevelBonuses["skill_1"]);
    }

    [Fact]
    public void WarehouseStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new WarehouseStateOwner();
        var state = new WarehouseState();
        state.Personal.AddItem("item_1", 3);
        state.MaterialBag.AddItem("herb_1", 9);
        state.Extensions["ext_1"] = new ItemExtension("ext_1")
        {
            DurabilityCurrent = 10,
            DurabilityMax = 20,
            IsLocked = true,
        };

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(3, restored.Personal.Slots.Single(static slot => slot.ItemId == "item_1").Quantity);
        Assert.Equal(9, restored.MaterialBag.Slots.Single(static slot => slot.ItemId == "herb_1").Quantity);
        Assert.Equal(10, restored.Extensions["ext_1"].DurabilityCurrent);
        Assert.Equal(20, restored.Extensions["ext_1"].DurabilityMax);
        Assert.True(restored.Extensions["ext_1"].IsLocked);
    }

    [Fact]
    public void QuickSlotStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new QuickSlotStateOwner();
        var state = new QuickSlotBar();
        state.SetSlot(0, "item_1");

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal("item_1", restored.GetSlot(0));
    }

    [Fact]
    public void EconomyStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new EconomyStateOwner();
        var state = new EconomyState();
        state.Wallet.SpiritStone = 88;
        state.MarketStock["potion_1"] = 5;
        state.PriceMultiplier = 1.25;

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(88, restored.Wallet.SpiritStone);
        Assert.Equal(5, restored.MarketStock["potion_1"]);
        Assert.Equal(1.25, restored.PriceMultiplier);
    }

    [Fact]
    public void FactionStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new FactionStateOwner();
        var state = new FactionState();
        state.AddReputation("faction_1", 40);

        var restored = owner.Restore(RoundTrip(owner.Save(state)));

        Assert.Equal(40, restored.GetReputation("faction_1"));
    }

    [Fact]
    public void ArtifactStateOwner_RoundTripsThroughSaveJson()
    {
        var definition = new ArtifactDefinition(
            "artifact_1", "Artifact", "", ArtifactTier.Rare, ArtifactCategory.Support, 1,
            new Dictionary<string, int>(), ["artifact_skill"], 0.2);
        var repository = TestContentFactory.CreateRepository(artifacts: [definition]);
        var owner = new ArtifactStateOwner();
        var state = new ArtifactInventory();
        var artifact = new ArtifactInstance("artifact_instance_1", definition);
        artifact.BindTo("hero");
        state.AddArtifact(artifact);
        state.EquipTo(artifact.Id, "hero");

        var restored = owner.Restore(RoundTrip(owner.Save(state)), repository);

        Assert.Same(definition, restored.Artifacts["artifact_instance_1"].Definition);
        Assert.Equal("hero", restored.Artifacts["artifact_instance_1"].OwnerId);
        Assert.Equal("artifact_instance_1", restored.EquippedArtifactIds["hero"]);
    }

    [Fact]
    public void MountStateOwner_RoundTripsThroughSaveJson()
    {
        var definition = new MountDefinition(
            "mount_1", "Mount", "", MountKind.Horse, MountQuality.Epic, 0.3, 120);
        var repository = TestContentFactory.CreateRepository(mounts: [definition]);
        var owner = new MountStateOwner();
        var state = new MountStable();
        var mount = new MountInstance("mount_instance_1", definition);
        mount.BindTo("hero");
        mount.AddExperience(150);
        state.AddMount(mount);
        state.MountCharacter(mount.InstanceId, "hero");

        var restored = owner.Restore(RoundTrip(owner.Save(state)), repository);

        Assert.Same(definition, restored.Mounts["mount_instance_1"].Definition);
        Assert.Equal(2, restored.Mounts["mount_instance_1"].Level);
        Assert.Equal("mount_instance_1", restored.ActiveMountIds["hero"]);
    }

    [Fact]
    public void RosterStateOwner_RoundTripsThroughSaveJson()
    {
        var template = new CompanionTemplate(
            "companion_1", "Companion", "", CompanionType.Ally, CompanionQuality.Hero,
            new Dictionary<string, int>(), 2, ["companion_skill"]);
        var repository = TestContentFactory.CreateRepository(companions: [template]);
        var owner = new RosterStateOwner();
        var state = new RosterState();
        var companion = new CompanionInstance("companion_instance_1", template);
        companion.AddExperience(150);
        state.AddCompanion(companion);
        state.BestiaryUnlockedIds.Add("wolf_1");

        var restored = owner.Restore(RoundTrip(owner.Save(state)), repository);

        Assert.Same(template, restored.Companions["companion_instance_1"].Template);
        Assert.Equal(2, restored.Companions["companion_instance_1"].Level);
        Assert.Contains("wolf_1", restored.BestiaryUnlockedIds);
    }

    [Fact]
    public void WorldBossStateOwner_RoundTripsThroughSaveJson()
    {
        var definition = new WorldBossDefinition(
            "boss_1", "Boss", "", BossDifficulty.World, 1000, 100, 50, 1, 1,
            [new BossPhaseEffect(PhaseTrigger.HpBelow50, "Rage")]);
        var repository = TestContentFactory.CreateRepository(worldBosses: [definition]);
        var owner = new WorldBossStateOwner();
        var state = new WorldBossState();
        state.SpawnBoss(definition, "boss_instance_1");
        state.ActiveBosses[0].TakeDamage(250);
        state.RecordDamage("hero", 250);

        var restored = owner.Restore(RoundTrip(owner.Save(state)), repository);

        Assert.Same(definition, restored.ActiveBosses.Single().Definition);
        Assert.Equal(750, restored.ActiveBosses.Single().CurrentHp);
        Assert.Equal(250, restored.PlayerDamageRankings["hero"]);
    }

    [Fact]
    public void Owners_RestoreWithMissingRecord_ReturnStructuredDefaults()
    {
        var repository = TestContentFactory.CreateRepository();

        Assert.Empty(new AlchemistStateOwner().Restore(null).UnlockedAlchemyRecipes);
        Assert.Empty(new HomeStateOwner().Restore(null).BuildingLevels);
        Assert.Empty(new BondStateOwner().Restore(null).Bonds);
        Assert.Empty(new VenueStateOwner().Restore(null).VisitCounts);
        Assert.Empty(new FormationStateOwner().Restore(null).KnownFormations);
        Assert.Empty(new DungeonStateOwner().Restore(null).DailyCompletions);
        Assert.Empty(new SkillStateOwner().Restore(null).LearnedSkillIds);
        Assert.Empty(new SkillMasteryStateOwner().Restore(null).MaxLevelBonuses);
        Assert.Empty(new WarehouseStateOwner().Restore(null).Extensions);
        Assert.All(new QuickSlotStateOwner().Restore(null).SlotItems, static slot => Assert.Null(slot));
        Assert.Equal(0, new EconomyStateOwner().Restore(null).Wallet.SpiritStone);
        Assert.Empty(new FactionStateOwner().Restore(null).Reputation);
        Assert.Empty(new ArtifactStateOwner().Restore(null, repository).Artifacts);
        Assert.Empty(new MountStateOwner().Restore(null, repository).Mounts);
        Assert.Empty(new RosterStateOwner().Restore(null, repository).Companions);
        Assert.Empty(new WorldBossStateOwner().Restore(null, repository).ActiveBosses);
    }

    private static TRecord RoundTrip<TRecord>(TRecord record) =>
        JsonSerializer.Deserialize<TRecord>(
            JsonSerializer.Serialize(record, GameJson.Default), GameJson.Default)!;
}
