using System.Text.Json.Serialization;
using Game.Foundation.Abstractions;
using Game.Core.Event;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Quest;
using Game.Core.Romance;
using Game.Core.Online;

using Game.Foundation.Model;
using Game.Foundation.Persistence;

namespace Game.Core.Persistence;

public sealed record SaveGame(
    int Version,
    AdventureStateRecord Adventure,
    IReadOnlyList<CharacterRecord> Characters,
    PartyRecord Party,
    InventoryRecord Inventory,
    ChestStateRecord? Chest,
    EquipmentInstanceFactoryRecord EquipmentInstanceFactory,
    CurrencyRecord Currency,
    ClockRecord Clock,
    LocationRecord Location,
    MapEventProgressRecord MapEventProgress,
    WorldTriggerStateRecord? WorldTriggerState = null,
    StoryStateRecord? StoryState = null,
    JournalRecord? Journal = null,
    ShopStateRecord? ShopState = null,
    QuestState? Quests = null,
    SpecialBattleStateRecord? SpecialBattleState = null,
    BattleHistoryRecord? BattleHistory = null,
    BattleSettlementLedgerRecord? BattleSettlementLedger = null,
    LifeOriginStateRecord? LifeOriginState = null,
    EventStateRecord? EventState = null,
    MudSessionStateRecord? MudSessionState = null,
    WorldMapStateRecord? WorldMapState = null,
    WorldInteractionStateRecord? WorldInteractionState = null,
    OnlineBattleReportQueueRecord? OnlineBattleReports = null,
    OnlineRewardStateRecord? OnlineRewards = null,
    RomanceStateRecord? RomanceState = null,
    RunFeatureStatesRecord? RunFeatureStates = null,
	ZhaoyeCampaignStateRecord? ZhaoyeCampaignState = null,
    OnlineQuestStateRecord? OnlineQuestState = null,
    string? GameId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GameExtensionStateRecord? ExtensionStates = null)
{
    public const int QuestSaveSlotVersion = 36;
    public const int ZhenlongqijuSaveSlotVersion = 37;
    public const int RomanceSaveSlotVersion = 38;
    public const int RunFeatureStatesSaveSlotVersion = 40;
    public const int RunModeSaveSlotVersion = 41;
    public const int MinimumMigratableVersion = CurrentVersion;
    public const int ZhaoyeCampaignSaveSlotVersion = 43;
    public const int SaveGameIdentitySaveSlotVersion = 44;
    // v46：结算日志新增 RewardsFinalized 与 Source，并拒绝无法安全恢复上下文/奖励的 v45 日志。
    public const int BattleSettlementLedgerSaveSlotVersion = 46;
    public const int CurrentVersion = BattleSettlementLedgerSaveSlotVersion;

    public static SaveGame Create(GameState state) =>
        Create(state, ContentPackageIdentity.Current.GameId);

    /// <summary>按会话所属游戏包创建存档（第二游戏包不能写死第一游戏的 GameId）。</summary>
    public static SaveGame Create(GameState state, string gameId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);

        return Create(
            state.Adventure,
            state.Party,
            state.Inventory,
            state.Chest,
            state.EquipmentInstanceFactory,
            state.Currency,
            state.Clock,
            state.Location,
            state.MapEventProgress,
            state.WorldTriggers,
            storyState: state.Story,
            journal: state.Journal,
            shopState: state.Shop,
            quests: state.Quests,
            specialBattleState: state.SpecialBattle,
            battleHistory: state.BattleHistory,
            battleSettlementLedger: state.BattleSettlementLedger,
            lifeOriginState: state.LifeOrigin,
            eventState: state.Events,
            mudSessionState: state.MudSession,
            worldMapState: state.WorldMap,
            worldInteractionState: state.WorldInteractions,
            onlineBattleReports: state.OnlineBattleReports,
            onlineRewards: state.OnlineRewards,
            romanceState: state.Romance,
            zhaoyeCampaignState: state.ZhaoyeCampaign,
            runFeatureStates: RunFeatureStatesRecord.Create(
                state.Alchemist,
                state.Home,
                state.Bonds,
                state.Venues,
                state.Formations,
                state.Dungeons,
                state.Activities,
                state.Skills,
                state.SkillMastery,
                state.Warehouse,
                state.QuickSlots,
                state.Economy,
                state.Factions,
                state.Artifacts,
                state.Mounts,
                state.Roster,
                state.WorldBoss,
                cardDuel: state.CardDuel),
            onlineQuestState: state.OnlineQuests,
            gameId: gameId,
            extensionState: state.Extensions);
    }

    public GameState RestoreState(
        IContentRepository contentRepository,
        GameConfig? config = null,
        IRandomService? randomService = null,
        string? expectedGameId = null)
    {
        ArgumentNullException.ThrowIfNull(contentRepository);
        EnsureGameId(expectedGameId ?? ContentPackageIdentity.Current.GameId);

        var characters = RestoreCharacters(contentRepository, config);
        var runFeatureStates = RestoreRunFeatureStates(contentRepository);
        var state = new GameState();
        state.SetAdventure(RestoreAdventureState());
        state.SetCardDuel(runFeatureStates.CardDuel);
        state.SetLifeOrigin(RestoreLifeOriginState());
        state.SetEvents(RestoreEventState(randomService));
        state.SetMudSession(RestoreMudSessionState());
        state.SetWorldMap(RestoreWorldMapState());
        state.SetWorldInteractions(RestoreWorldInteractionState());
        state.SetRomance(RestoreRomanceState());
        state.SetZhaoyeCampaign(RestoreZhaoyeCampaignState());
        state.SetParty(RestoreParty(characters));
        state.SetInventory(RestoreInventory(contentRepository));
        state.SetChest(RestoreChestState(contentRepository));
        state.SetEquipmentInstanceFactory(RestoreEquipmentInstanceFactory());
        state.SetCurrency(RestoreCurrency());
        state.SetClock(RestoreClock());
        state.SetLocation(RestoreLocation());
        state.SetMapEventProgress(RestoreMapEventProgress());
        state.SetWorldTriggers(RestoreWorldTriggerState());
        state.SetShop(RestoreShopState());
        state.SetStory(RestoreStoryState());
        state.SetJournal(RestoreJournal());
        state.SetQuests(RestoreQuests());
        state.SetSpecialBattle(RestoreSpecialBattleState());
        state.SetBattleHistory(RestoreBattleHistory());
        state.SetBattleSettlementLedger(RestoreBattleSettlementLedger());
        state.SetOnlineBattleReports(RestoreOnlineBattleReports());
        state.SetOnlineRewards(RestoreOnlineRewards());
        state.SetAlchemist(runFeatureStates.Alchemist);
        state.SetHome(runFeatureStates.Home);
        state.SetBonds(runFeatureStates.Bonds);
        state.SetVenues(runFeatureStates.Venues);
        state.SetFormations(runFeatureStates.Formations);
        state.SetDungeons(runFeatureStates.Dungeons);
        state.SetActivities(runFeatureStates.Activities);
        state.SetSkills(runFeatureStates.Skills);
        state.SetSkillMastery(runFeatureStates.SkillMastery);
        state.SetWarehouse(runFeatureStates.Warehouse);
        state.SetQuickSlots(runFeatureStates.QuickSlots);
        state.SetEconomy(runFeatureStates.Economy);
        state.SetFactions(runFeatureStates.Factions);
        state.SetArtifacts(runFeatureStates.Artifacts);
        state.SetMounts(runFeatureStates.Mounts);
        state.SetRoster(runFeatureStates.Roster);
        state.SetWorldBoss(runFeatureStates.WorldBoss);
        state.SetOnlineQuests(RestoreOnlineQuests());
        state.SetExtensions(RestoreExtensionStates());
        return state;
    }

    public static SaveGame Create(
        AdventureState adventure,
        Party party,
        Inventory inventory,
        ChestState chest,
        EquipmentInstanceFactory equipmentInstanceFactory,
        CurrencyState currency,
        ClockState clock,
        LocationState location,
        MapEventProgressState mapEventProgress,
        WorldTriggerState worldTriggerState,
        StoryState? storyState = null,
        JournalState? journal = null,
        ShopState? shopState = null,
        QuestState? quests = null,
        SpecialBattleState? specialBattleState = null,
        BattleHistoryState? battleHistory = null,
        BattleSettlementLedgerState? battleSettlementLedger = null,
        LifeOriginState? lifeOriginState = null,
        EventState? eventState = null,
        MudSessionState? mudSessionState = null,
        WorldMapState? worldMapState = null,
        WorldInteractionState? worldInteractionState = null,
        OnlineBattleReportQueueState? onlineBattleReports = null,
        OnlineRewardState? onlineRewards = null,
        RomanceState? romanceState = null,
        RunFeatureStatesRecord? runFeatureStates = null,
 	ZhaoyeCampaignState? zhaoyeCampaignState = null,
        OnlineQuestState? onlineQuestState = null,
        string? gameId = null,
        GameExtensionState? extensionState = null)
    {
        ArgumentNullException.ThrowIfNull(adventure);
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(chest);
        ArgumentNullException.ThrowIfNull(equipmentInstanceFactory);
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(mapEventProgress);
        ArgumentNullException.ThrowIfNull(worldTriggerState);

        return new SaveGame(
            CurrentVersion,
            adventure.ToRecord(),
            party.GetAllCharacters().Select(CharacterMapper.ToRecord).ToList(),
            party.ToRecord(),
            InventoryMapper.ToRecord(inventory),
            chest.ToRecord(),
            equipmentInstanceFactory.ToRecord(),
            currency.ToRecord(),
            clock.ToRecord(),
            location.ToRecord(),
            mapEventProgress.ToRecord(),
            worldTriggerState.ToRecord(),
            (storyState ?? new StoryState()).ToRecord(),
            (journal ?? new JournalState()).ToRecord(),
            (shopState ?? new ShopState()).ToRecord(),
            quests ?? new QuestState(),
            (specialBattleState ?? new SpecialBattleState()).ToRecord(),
            (battleHistory ?? new BattleHistoryState()).ToRecord(),
            (battleSettlementLedger ?? new BattleSettlementLedgerState()).ToRecord(),
            (lifeOriginState ?? new LifeOriginState()).ToRecord(),
            (eventState ?? new EventState()).ToRecord(),
            (mudSessionState ?? new MudSessionState()).ToRecord(),
            (worldMapState ?? new WorldMapState()).ToRecord(),
            (worldInteractionState ?? new WorldInteractionState()).ToRecord(),
            (onlineBattleReports ?? new OnlineBattleReportQueueState()).ToRecord(),
            (onlineRewards ?? new OnlineRewardState()).ToRecord(),
            (romanceState ?? new RomanceState()).ToRecord(),
            runFeatureStates ?? global::Game.Core.Persistence.RunFeatureStatesRecord.Empty(),
		(zhaoyeCampaignState ?? new ZhaoyeCampaignState()).ToRecord(),
            onlineQuestState?.ToRecord(),
            gameId ?? ContentPackageIdentity.Current.GameId,
            extensionState?.ToRecord());
    }

    public AdventureState RestoreAdventureState() =>
        Game.Core.Model.AdventureState.Restore(Adventure);

    public LifeOriginState RestoreLifeOriginState() =>
        Game.Core.Model.LifeOriginState.Restore(LifeOriginState);

    public EventState RestoreEventState(IRandomService? randomService = null) =>
        Game.Core.Event.EventState.Restore(
            EventState,
            fallbackRandomSeed: randomService is null ? null : randomService.Next(1, int.MaxValue));

    public MudSessionState RestoreMudSessionState() =>
        Game.Core.Model.MudSessionState.Restore(MudSessionState);

    public WorldMapState RestoreWorldMapState() =>
        Game.Core.Model.WorldMapState.Restore(WorldMapState);

    public WorldInteractionState RestoreWorldInteractionState() =>
        Game.Core.Model.WorldInteractionState.Restore(WorldInteractionState);

    public RomanceState RestoreRomanceState() =>
        Game.Core.Romance.RomanceState.Restore(RomanceState);

    public RunFeatureStates RestoreRunFeatureStates(IContentRepository contentRepository) =>
        (RunFeatureStates ?? global::Game.Core.Persistence.RunFeatureStatesRecord.Empty()).Restore(contentRepository);

	public ZhaoyeCampaignState RestoreZhaoyeCampaignState() =>
		Game.Core.Model.ZhaoyeCampaignState.Restore(ZhaoyeCampaignState);

    public IReadOnlyDictionary<string, CharacterInstance> RestoreCharacters(
        IContentRepository contentRepository,
        GameConfig? config = null)
    {
        return Characters
            .Select(record => CharacterMapper.FromRecord(record, contentRepository, config))
            .ToDictionary(character => character.Id, StringComparer.Ordinal);
    }

    public Party RestoreParty(IReadOnlyDictionary<string, CharacterInstance> characters) =>
        Game.Core.Model.Party.FromRecord(Party, characters);

    public Inventory RestoreInventory(IContentRepository contentRepository) =>
        InventoryMapper.FromRecord(Inventory, contentRepository);

    public ChestState RestoreChestState(IContentRepository contentRepository) =>
        ChestState.Restore(Chest, contentRepository);

    public EquipmentInstanceFactory RestoreEquipmentInstanceFactory() =>
        Game.Core.Model.EquipmentInstanceFactory.Restore(EquipmentInstanceFactory.NextNumber);

    public CurrencyState RestoreCurrency() =>
        CurrencyState.Restore(Currency);

    public ClockState RestoreClock() =>
        ClockState.Restore(Clock);

    public LocationState RestoreLocation() =>
        LocationState.Restore(Location);

    public MapEventProgressState RestoreMapEventProgress() =>
        MapEventProgressState.Restore(MapEventProgress);

    public WorldTriggerState RestoreWorldTriggerState() =>
        Game.Core.Model.WorldTriggerState.Restore(WorldTriggerState);

    public ShopState RestoreShopState() =>
        Game.Core.Model.ShopState.Restore(ShopState);

    public QuestState RestoreQuests() =>
        Quests ?? new QuestState();

    /// <summary>显式迁移链升级到当前版本。开发期默认链为空：除当前版本外全部拒绝。</summary>
    public SaveGame UpgradeToCurrent() => UpgradeToCurrent(null);

    /// <summary>使用自定义显式迁移链升级存档到当前版本；传入 null 时回退到开发期默认链。</summary>
    public SaveGame UpgradeToCurrent(SaveMigrationChain? migrationChain) =>
        (migrationChain ?? SaveMigrationChain.DevelopmentDefault).Upgrade(this);

    /// <summary>
    /// GameId 互载防护（roadmap §8.1：不同游戏不能意外互相加载）。
    /// 声明缺失（旧序列化档）或与当前游戏不符的档在恢复前被结构化拒绝。
    /// </summary>
    public void EnsureGameId() => EnsureGameId(ContentPackageIdentity.Current.GameId);

    /// <summary>
    /// 按指定游戏校验（roadmap Step 11：第二游戏包用自己的 GameId 校验其存档命名空间）。
    /// </summary>
    public void EnsureGameId(string expectedGameId)
    {
        if (!string.Equals(GameId, expectedGameId, StringComparison.Ordinal))
        {
            throw new SaveMigrationException(
                SaveDiagnosticCodes.GameIdMismatch,
                $"Save game belongs to game '{GameId ?? "<missing>"}' and cannot be loaded into " +
                $"game '{expectedGameId}'.",
                Version,
                CurrentVersion);
        }
    }

    public StoryState RestoreStoryState() =>
        Game.Core.Model.StoryState.Restore(StoryState);

    public JournalState RestoreJournal() =>
        JournalState.Restore(Journal);

    public SpecialBattleState RestoreSpecialBattleState() =>
        Game.Core.Model.SpecialBattleState.Restore(SpecialBattleState);

    public BattleHistoryState RestoreBattleHistory() =>
        BattleHistoryState.Restore(BattleHistory);

    public BattleSettlementLedgerState RestoreBattleSettlementLedger() =>
        BattleSettlementLedgerState.Restore(BattleSettlementLedger);

    public OnlineBattleReportQueueState RestoreOnlineBattleReports() =>
        OnlineBattleReportQueueState.Restore(OnlineBattleReports);

    public OnlineRewardState RestoreOnlineRewards() =>
        OnlineRewardState.Restore(OnlineRewards);

    public Game.Core.Online.OnlineQuestState RestoreOnlineQuests() =>
        Game.Core.Online.OnlineQuestState.Restore(OnlineQuestState);

    public GameExtensionState RestoreExtensionStates() =>
        GameExtensionState.Restore(ExtensionStates);
}
