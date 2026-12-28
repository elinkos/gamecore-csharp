using Game.Foundation.Abstractions;
using Game.Core.Activity;
using Game.Core.Artifact;
using Game.Core.Bond;
using Game.Core.Crafting;
using Game.Core.Duel;
using Game.Core.Dungeon;
using Game.Core.Economy;
using Game.Core.Faction;
using Game.Core.Formation;
using Game.Core.Home;
using Game.Core.Mount;
using Game.Core.Roster;
using Game.Core.Skill;
using Game.Core.Storage;
using Game.Core.Venue;
using Game.Core.WorldBoss;

namespace Game.Core.Persistence;

// 存档 record 定义（save schema，字段与顺序冻结；JSON 兼容以既有存档为准）。
// 各 feature 的 Save/Restore 映射唯一来源是 Persistence/Owners/ 下的对应 owner
// （roadmap §8.2：feature state 由功能 owner 定义、创建、恢复和迁移）；
// 本文件只保留 record 形状与 owner 委托，不再内联任何字段映射。

public sealed record AlchemistStateRecord(
    int AlchemyLevel,
    int AlchemyExp,
    IReadOnlyList<string> UnlockedAlchemyRecipes,
    int SmithingLevel,
    int SmithingExp,
    IReadOnlyList<string> UnlockedSmithingRecipes,
    string? EquippedFurnaceId,
    string? EquippedSmithingAnvilId);

public sealed record HomeStateRecord(
    int Level,
    IReadOnlyDictionary<BuildingType, int> BuildingLevels,
    int SpiritEnergy,
    int MaxSpiritEnergy);

public sealed record BondStateRecord(IReadOnlyDictionary<string, BondRecord> Bonds);

public sealed record VenueServiceStateRecord(
    IReadOnlyDictionary<string, int> VisitCounts,
    IReadOnlyList<string> UnlockedVenues);

public sealed record FormationStateRecord(
    IReadOnlyList<string> KnownFormations,
    int SkillLevel,
    int SkillExp);

public sealed record DungeonStateRecord(
    IReadOnlyDictionary<string, int> DailyCompletions,
    IReadOnlyDictionary<string, int> DailyClaims,
    DateTime LastDailyReset);

public sealed record ActivityProgressRecord(string ActivityId, int CompletionCount, bool HasClaimed);

public sealed record ActivityStateRecord(
    IReadOnlyDictionary<string, ActivityProgressRecord> Records,
    int DailyActivityPoints,
    int WeeklyActivityPoints,
    int TotalDailyPointsEarned,
    int TotalWeeklyPointsEarned,
    DateTime LastDailyReset,
    DateTime LastWeeklyReset,
    int ConsecutiveSignInDays,
    int TotalSignInDays,
    DateTime LastSignInDate);

public sealed record SkillStateRecord(
    IReadOnlyList<string> LearnedSkillIds,
    IReadOnlyDictionary<string, int> SkillProficiency,
    IReadOnlyList<string> UnlockedNodeIds,
    int SkillTreeLevel,
    int MaxEnergy);

public sealed record SkillMasteryStateRecord(
    IReadOnlyDictionary<string, int> MaxLevelBonuses);

public sealed record StorageSlotRecord(string? ItemId, int Quantity, string? ExtensionId);

public sealed record StorageSectionRecord(
    string Label,
    int MaxSlots,
    IReadOnlyList<StorageSlotRecord> Slots);

public sealed record ItemExtensionRecord(
    string InstanceId,
    ItemQuality Quality,
    BindType BindType,
    int DurabilityCurrent,
    int DurabilityMax,
    bool IsLocked);

public sealed record WarehouseStateRecord(
    StorageSectionRecord Personal,
    StorageSectionRecord Guild,
    StorageSectionRecord MaterialBag,
    IReadOnlyDictionary<string, ItemExtensionRecord> Extensions);

public sealed record QuickSlotBarRecord(IReadOnlyList<string?> SlotItems);

public sealed record EconomyStateRecord(
    long Copper,
    long Silver,
    long Gold,
    long SpiritStone,
    IReadOnlyDictionary<string, int> MarketStock,
    DateTime LastRestockDate,
    double PriceMultiplier);

public sealed record FactionStateRecord(
    IReadOnlyDictionary<string, int> Reputation,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, FactionRelation>> Relations,
    IReadOnlyList<FactionWar> ActiveWars,
    IReadOnlyList<FactionWar> CompletedWars);

public sealed record ArtifactInstanceRecord(
    string Id,
    string DefinitionId,
    int Level,
    int Experience,
    double Synergy,
    IReadOnlyList<string> UnlockedSkillIds,
    string? OwnerId);

public sealed record ArtifactInventoryRecord(
    IReadOnlyList<ArtifactInstanceRecord> Artifacts,
    IReadOnlyDictionary<string, string> EquippedArtifactIds);

public sealed record MountInstanceRecord(
    string InstanceId,
    string DefinitionId,
    int Level,
    int Experience,
    int Loyalty,
    int StaminaCurrent,
    string? OwnerId,
    bool IsActive);

public sealed record MountStableRecord(
    IReadOnlyList<MountInstanceRecord> Mounts,
    IReadOnlyDictionary<string, string> ActiveMountIds,
    int StableLevel);

public sealed record CompanionInstanceRecord(
    string InstanceId,
    string TemplateId,
    CompanionQuality Quality,
    int Level,
    int Experience,
    IReadOnlyList<string> LearnedSkillIds);

public sealed record RosterStateRecord(
    IReadOnlyList<CompanionInstanceRecord> Companions,
    IReadOnlyList<IReadOnlyList<string>> FormationPresets,
    int ActivePresetIndex,
    IReadOnlyList<string> BestiaryUnlockedIds);

public sealed record WorldBossInstanceRecord(
    string DefinitionId,
    string? InstanceId,
    long CurrentHp,
    int CurrentPhaseIndex,
    long TotalDamageDealt);

public sealed record WorldBossStateRecord(
    IReadOnlyList<WorldBossInstanceRecord> ActiveBosses,
    IReadOnlyDictionary<string, long> PlayerDamageRankings,
    DateTime LastDefeatedTime,
    int DefeatCount);

public sealed record RunFeatureStatesRecord(
    AlchemistStateRecord Alchemist,
    HomeStateRecord Home,
    BondStateRecord Bonds,
    VenueServiceStateRecord Venues,
    FormationStateRecord Formations,
    DungeonStateRecord Dungeons,
    ActivityStateRecord Activities,
    SkillStateRecord Skills,
    SkillMasteryStateRecord SkillMastery,
    WarehouseStateRecord Warehouse,
    QuickSlotBarRecord QuickSlots,
    EconomyStateRecord Economy,
    FactionStateRecord Factions,
    ArtifactInventoryRecord Artifacts,
    MountStableRecord Mounts,
    RosterStateRecord Roster,
    WorldBossStateRecord WorldBoss,
    CardDuelStateRecord? CardDuel = null)
{
    public static RunFeatureStatesRecord Empty() => Create(
        new AlchemistState(),
        new HomeState(),
        new BondState(),
        new VenueServiceState(),
        new FormationState(),
        new DungeonState(),
        new ActivityState(),
        new SkillState(),
        new SkillMasteryState(),
        new WarehouseState(),
        new QuickSlotBar(),
        new EconomyState(),
        new FactionState(),
        new ArtifactInventory(),
        new MountStable(),
        new RosterState(),
        new WorldBossState());

    /// <summary>
    /// 由各 feature owner 产出 record（映射唯一来源在 Owners/，中央不再内联字段映射）。
    /// </summary>
    public static RunFeatureStatesRecord Create(
        AlchemistState alchemist,
        HomeState home,
        BondState bonds,
        VenueServiceState venues,
        FormationState formations,
        DungeonState dungeons,
        ActivityState activities,
        SkillState skills,
        SkillMasteryState skillMastery,
        WarehouseState warehouse,
        QuickSlotBar quickSlots,
        EconomyState economy,
        FactionState factions,
        ArtifactInventory artifacts,
        MountStable mounts,
        RosterState roster,
        WorldBossState worldBoss,
        CardDuelState? cardDuel = null) =>
        new(
            new AlchemistStateOwner().Save(alchemist),
            new HomeStateOwner().Save(home),
            new BondStateOwner().Save(bonds),
            new VenueStateOwner().Save(venues),
            new FormationStateOwner().Save(formations),
            new DungeonStateOwner().Save(dungeons),
            new ActivityStateOwner().Save(activities),
            new SkillStateOwner().Save(skills),
            new SkillMasteryStateOwner().Save(skillMastery),
            new WarehouseStateOwner().Save(warehouse),
            new QuickSlotStateOwner().Save(quickSlots),
            new EconomyStateOwner().Save(economy),
            new FactionStateOwner().Save(factions),
            new ArtifactStateOwner().Save(artifacts),
            new MountStateOwner().Save(mounts),
            new RosterStateOwner().Save(roster),
            new WorldBossStateOwner().Save(worldBoss),
            // 第二玩法切片（roadmap Step 8）：进行中卡局的快照（缺失=无活动）。
            new CardDuelStateOwner().Save(cardDuel));

    /// <summary>
    /// 由各 feature owner 恢复状态；内容引用型 owner（神器/坐骑/伙伴/世界首领）
    /// 经 <see cref="IContentRepository"/> 还原实例。
    /// </summary>
    public RunFeatureStates Restore(IContentRepository contentRepository) => new(
        new AlchemistStateOwner().Restore(Alchemist),
        new HomeStateOwner().Restore(Home),
        new BondStateOwner().Restore(Bonds),
        new VenueStateOwner().Restore(Venues),
        new FormationStateOwner().Restore(Formations),
        new DungeonStateOwner().Restore(Dungeons),
        new ActivityStateOwner().Restore(Activities),
        new SkillStateOwner().Restore(Skills),
        new SkillMasteryStateOwner().Restore(SkillMastery),
        new WarehouseStateOwner().Restore(Warehouse),
        new QuickSlotStateOwner().Restore(QuickSlots),
        new EconomyStateOwner().Restore(Economy),
        new FactionStateOwner().Restore(Factions),
        new ArtifactStateOwner().Restore(Artifacts, contentRepository),
        new MountStateOwner().Restore(Mounts, contentRepository),
        new RosterStateOwner().Restore(Roster, contentRepository),
        new WorldBossStateOwner().Restore(WorldBoss, contentRepository),
        new CardDuelStateOwner().Restore(CardDuel));
}

public sealed record RunFeatureStates(
    AlchemistState Alchemist,
    HomeState Home,
    BondState Bonds,
    VenueServiceState Venues,
    FormationState Formations,
    DungeonState Dungeons,
    ActivityState Activities,
    SkillState Skills,
    SkillMasteryState SkillMastery,
    WarehouseState Warehouse,
    QuickSlotBar QuickSlots,
    EconomyState Economy,
    FactionState Factions,
    ArtifactInventory Artifacts,
    MountStable Mounts,
    RosterState Roster,
    WorldBossState WorldBoss,
    CardDuelState? CardDuel);
