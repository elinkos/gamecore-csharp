using Game.Core.Activity;
using Game.Core.Artifact;
using Game.Core.Bond;
using Game.Core.Crafting;
using Game.Core.Duel;
using Game.Core.Dungeon;
using Game.Core.Economy;
using Game.Core.Event;
using Game.Core.Faction;
using Game.Core.Formation;
using Game.Core.Home;
using Game.Core.Mount;
using Game.Core.Quest;
using Game.Core.Romance;
using Game.Core.Roster;
using Game.Core.Skill;
using Game.Core.Storage;
using Game.Core.Venue;
using Game.Core.WorldBoss;
using Game.Core.Online;

using Game.Foundation.Model;

namespace Game.Core.Model;

public sealed class GameState
{
    public WorldRuntimeState World { get; } = new();
    public AdventureState Adventure { get; private set; } = new();

    public RomanceState Romance { get; private set; } = new();

	public ZhaoyeCampaignState ZhaoyeCampaign { get; private set; } = new();

    public LifeOriginState LifeOrigin { get; private set; } = new();

    public EventState Events { get; private set; } = new();

    public MudSessionState MudSession => World.MudSession;

    public WorldMapState WorldMap => World.WorldMap;

    public WorldInteractionState WorldInteractions => World.Interactions;

    public Party Party { get; private set; } = new();

    public Inventory Inventory { get; private set; } = new();

    public ChestState Chest { get; private set; } = new();

    public EquipmentInstanceFactory EquipmentInstanceFactory { get; private set; } = new();

    public CurrencyState Currency { get; private set; } = new();

    public ClockState Clock { get; private set; } = new();

    public LocationState Location => World.Location;

    public MapEventProgressState MapEventProgress => World.MapEventProgress;

    public WorldTriggerState WorldTriggers => World.Triggers;

    public ShopState Shop { get; private set; } = new();

    public StoryState Story { get; private set; } = new();

    public JournalState Journal { get; private set; } = new();

    public QuestState Quests { get; private set; } = new();

    public SpecialBattleState SpecialBattle { get; private set; } = new();

    public BattleHistoryState BattleHistory { get; private set; } = new();

    /// <summary>RunId 级本地结算日志：战斗结算的单一幂等事实源（v45 存档）。</summary>
    public BattleSettlementLedgerState BattleSettlementLedger { get; private set; } = new();

    public OnlineBattleReportQueueState OnlineBattleReports { get; private set; } = new();

    public OnlineRewardState OnlineRewards { get; private set; } = new();

    public AlchemistState Alchemist { get; private set; } = new();

    public HomeState Home { get; private set; } = new();

    public BondState Bonds { get; private set; } = new();

    public VenueServiceState Venues { get; private set; } = new();

    public FormationState Formations { get; private set; } = new();

    public DungeonState Dungeons { get; private set; } = new();

    public ActivityState Activities { get; private set; } = new();

    public SkillState Skills { get; private set; } = new();

    public SkillMasteryState SkillMastery { get; private set; } = new();

    public WarehouseState Warehouse { get; private set; } = new();

    public QuickSlotBar QuickSlots { get; private set; } = new();

    public EconomyState Economy { get; private set; } = new();

    public FactionState Factions { get; private set; } = new();

    public ArtifactInventory Artifacts { get; private set; } = new();

    public MountStable Mounts { get; private set; } = new();

    public RosterState Roster { get; private set; } = new();

    public WorldBossState WorldBoss { get; private set; } = new();

    public OnlineQuestState OnlineQuests { get; private set; } = new();

    /// <summary>进行中的卡牌对决活动快照（roadmap Step 8 第二玩法；null=无活动）。</summary>
    public CardDuelState? CardDuel { get; private set; }

    /// <summary>通用扩展状态包：供跨游戏/宿主模块存取自定义 JSON 状态。</summary>
    public GameExtensionState Extensions { get; private set; } = new();

    public void SetAdventure(AdventureState adventure) => Adventure = adventure;

    public void SetRomance(RomanceState romance) => Romance = romance;

	public void SetZhaoyeCampaign(ZhaoyeCampaignState zhaoyeCampaign) => ZhaoyeCampaign = zhaoyeCampaign;

    public void SetLifeOrigin(LifeOriginState lifeOrigin) => LifeOrigin = lifeOrigin;

    public void SetEvents(EventState events) => Events = events;

    public void SetMudSession(MudSessionState mudSession) => World.SetMudSession(mudSession);

    public void SetWorldMap(WorldMapState worldMap) => World.SetWorldMap(worldMap);

    public void SetWorldInteractions(WorldInteractionState worldInteractions) =>
        World.SetInteractions(worldInteractions);

    public void SetParty(Party party) => Party = party;

    public void SetInventory(Inventory inventory) => Inventory = inventory;

    public void SetChest(ChestState chest) => Chest = chest;

    public void SetEquipmentInstanceFactory(EquipmentInstanceFactory equipmentInstanceFactory) =>
        EquipmentInstanceFactory = equipmentInstanceFactory;

    public void SetCurrency(CurrencyState currency) => Currency = currency;

    public void SetClock(ClockState clock) => Clock = clock;

    public void SetLocation(LocationState location) => World.SetLocation(location);

    public void SetMapEventProgress(MapEventProgressState mapEventProgress) => World.SetMapEventProgress(mapEventProgress);

    public void SetWorldTriggers(WorldTriggerState worldTriggers) => World.SetTriggers(worldTriggers);

    public void SetShop(ShopState shop) => Shop = shop;

    public void SetStory(StoryState story) => Story = story;

    public void SetJournal(JournalState journal) => Journal = journal;

    public void SetQuests(QuestState quests) => Quests = quests;

    public void SetSpecialBattle(SpecialBattleState specialBattle) => SpecialBattle = specialBattle;

    public void SetBattleHistory(BattleHistoryState battleHistory) => BattleHistory = battleHistory;

    public void SetBattleSettlementLedger(BattleSettlementLedgerState battleSettlementLedger) =>
        BattleSettlementLedger = battleSettlementLedger;

    public void SetOnlineBattleReports(OnlineBattleReportQueueState onlineBattleReports) =>
        OnlineBattleReports = onlineBattleReports;

    public void SetOnlineRewards(OnlineRewardState onlineRewards) => OnlineRewards = onlineRewards;

    public void SetAlchemist(AlchemistState alchemist) => Alchemist = alchemist;

    public void SetHome(HomeState home) => Home = home;

    public void SetBonds(BondState bonds) => Bonds = bonds;

    public void SetVenues(VenueServiceState venues) => Venues = venues;

    public void SetFormations(FormationState formations) => Formations = formations;

    public void SetDungeons(DungeonState dungeons) => Dungeons = dungeons;

    public void SetActivities(ActivityState activities) => Activities = activities;

    public void SetSkills(SkillState skills) => Skills = skills;

    public void SetSkillMastery(SkillMasteryState skillMastery) => SkillMastery = skillMastery;

    public void SetWarehouse(WarehouseState warehouse) => Warehouse = warehouse;

    public void SetQuickSlots(QuickSlotBar quickSlots) => QuickSlots = quickSlots;

    public void SetEconomy(EconomyState economy) => Economy = economy;

    public void SetFactions(FactionState factions) => Factions = factions;

    public void SetArtifacts(ArtifactInventory artifacts) => Artifacts = artifacts;

    public void SetMounts(MountStable mounts) => Mounts = mounts;

    public void SetRoster(RosterState roster) => Roster = roster;

    public void SetWorldBoss(WorldBossState worldBoss) => WorldBoss = worldBoss;

    public void SetOnlineQuests(OnlineQuestState onlineQuests) => OnlineQuests = onlineQuests;

    public void SetCardDuel(CardDuelState? cardDuel) => CardDuel = cardDuel;

    public void SetExtensions(GameExtensionState extensions) =>
        Extensions = extensions ?? throw new ArgumentNullException(nameof(extensions));
}
