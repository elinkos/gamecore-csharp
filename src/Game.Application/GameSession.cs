using Game.Foundation.Abstractions;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Application.Composition;

namespace Game.Application;

public sealed class GameSession
{
    public GameSession(
        GameState initialState,
        IContentRepository contentRepository,
        IDiagnosticLogger? logger = null,
        GameProfile? initialProfile = null,
        GameConfig? config = null,
        IOnlineService? onlineService = null,
        OnlineIdentityState? onlineIdentity = null,
        IClock? clock = null,
        IRandomService? randomService = null,
        ContentPackageIdentity? contentPackageIdentity = null)
        : this(initialState, contentRepository, NullRpgStoryHost.Instance, logger, initialProfile, config, onlineService: onlineService, onlineIdentity: onlineIdentity, clock: clock, randomService: randomService, contentPackageIdentity: contentPackageIdentity)
    {
    }

    public GameSession(
        GameState initialState,
        IContentRepository contentRepository,
        Game.Core.Story.IRpgStoryHost storyRuntimeHost,
        IDiagnosticLogger? logger = null,
        GameProfile? initialProfile = null,
        GameConfig? config = null,
        GameSettings? settings = null,
        IOnlineService? onlineService = null,
        OnlineIdentityState? onlineIdentity = null,
        IClock? clock = null,
        IRandomService? randomService = null,
        ContentPackageIdentity? contentPackageIdentity = null)
    {
        ArgumentNullException.ThrowIfNull(initialState);
        ArgumentNullException.ThrowIfNull(contentRepository);
        ArgumentNullException.ThrowIfNull(storyRuntimeHost);
        Events = new SessionEvents(logger ?? NullDiagnosticLogger.Instance);
        GameId = (contentPackageIdentity ?? ContentPackageIdentity.Current).GameId;
        Clock = clock ?? SystemClock.Instance;
        RandomService = randomService ?? SystemRandomService.Instance;
        State = initialState;
        Profile = initialProfile ?? new GameProfile();
        Config = config ?? new GameConfig();
        Settings = settings ?? new GameSettings();
        OnlineIdentity = onlineIdentity ?? OnlineIdentityState.CreateNew(Clock.UtcNow);
        State.Events.EnsureRandomSeed(RandomService);
        ContentRepository = contentRepository;
        BattleContext = new BattleModuleContext(State, contentRepository, Config, Events);
        StoryContext = new StoryModuleContext(State, contentRepository, Events);
        WorldContext = new WorldModuleContext(State, contentRepository, Config, Events);
        var onlineModule = OnlineModuleAssembler.Create(this, onlineService);
        OnlinePlatformService = onlineModule.Platform;
        OnlineIdentityService = onlineModule.Identity;
        WorldviewService = new WorldviewService(this);
        OnlineBattleReportPayloadBuilder = onlineModule.BattleReportPayloadBuilder;
        OnlineBattleReportQueueService = onlineModule.BattleReportQueue;
        OnlineRewardService = onlineModule.Rewards;
        OnlineAccountService = onlineModule.Account;
        OnlineCloudSaveService = onlineModule.CloudSaves;
        OnlineLeaderboardService = onlineModule.Leaderboard;
        OnlineMailboxService = onlineModule.Mailbox;
        OnlineAnnouncementService = onlineModule.Announcements;
        OnlineQuestService = onlineModule.Quests;
        SaveGameService = new SaveGameService(this, logger);
        ProfileService = new ProfileService(this, logger);
        SessionFlowService = new SessionFlowService(this);
        RomanceService = new RomanceService(this);
        EndingResolverService = new EndingResolverService(this);
        RomanceDiagnosticService = new RomanceDiagnosticService(this);
        PartyService = new PartyService(this);
        InventoryService = new InventoryService(this);
        ChestService = new ChestService(this);
        var progressionModule = ProgressionModuleAssembler.Create(this);
        ProgressionContext = progressionModule.Context;
        CharacterService = progressionModule.Characters;
        SkillMasteryService = progressionModule.SkillMastery;
        LifeOriginService = progressionModule.LifeOrigin;
        ItemUseService = new ItemUseService(this);
        ShopService = new ShopService(this);
        EquipmentRefinementService = new EquipmentRefinementService(this);
        var battleModule = BattleModuleAssembler.Create(this, BattleContext, ContentRepository);
        BattleService = battleModule.Service;
        BattleEncounterService = battleModule.Encounters;
        BattleEncounterDeploymentService = battleModule.Deployment;
        BattleEncounterResultProjectionService = battleModule.ResultProjection;
        BattleEncounterResultPreviewService = battleModule.ResultPreview;
        BattleEncounterFlowService = battleModule.EncounterFlow;
        SpecialBattleService = battleModule.SpecialBattles;
        BattleHistoryService = battleModule.History;
        BattleReportService = battleModule.Reports;
        BattleReplayDiagnosticService = battleModule.ReplayDiagnostics;
        BattleReplayPlaybackService = battleModule.ReplayPlayback;
        BattleObjectivePreviewService = battleModule.ObjectivePreview;
        BattleAiTurnService = battleModule.AiTurns;
        BattleItemUseService = battleModule.ItemUse;
        var worldModule = WorldModuleAssembler.Create(
            this,
            WorldContext,
            contentRepository,
            BattleEncounterService,
            () => QuestService!,
            () => OnlineQuestService);
        WorldTriggerService = worldModule.Triggers;
        MapService = worldModule.Maps;
        MudCommandService = worldModule.Mud;
        WorldLocationCatalogService = worldModule.Locations;
        EventEngineService = worldModule.Events;
        GameActionContext = worldModule.ActionContext;
        GameActionDispatcher = worldModule.Actions;
        WorldLocationProjectionService = worldModule.Projection;
        WorldInteractionContentDiagnosticService = worldModule.Diagnostics;
        GameplayLoopService = worldModule.GameplayLoop;
        var storyModule = StoryModuleAssembler.Create(this, StoryContext, ContentRepository, storyRuntimeHost);
        StoryService = storyModule.Service;
        StoryInvocationAuditService = storyModule.InvocationAudit;
        StoryPresentationService = storyModule.Presentation;
        ProfileOwnershipAuditService = new GameProfileOwnershipAuditService(this);
        GameFrameworkReadinessService = new GameFrameworkReadinessService(this);
        StoryTimeKeyExpirationService = storyModule.TimeKeyExpiration;
        CultivationService = progressionModule.Cultivation;
        DeathPenaltyService = new DeathPenaltyService(this);
        AlchemyService = new AlchemyService(this, RandomService);
        HomeService = new HomeService(this);
        ExplorationService = new ExplorationService(this);
        BondService = new BondService(this);
        VenueService = new VenueService(this);
        QuestService = new QuestService(this, Clock);
        ArtifactService = new ArtifactService(this);
        FormationService = new FormationService(this);
        MountService = new MountService(this);
        DungeonService = new DungeonService(this, Clock);
        ActivityService = new ActivityService(this, Clock);
        AchievementService = new AchievementService(this);
        SkillService = progressionModule.Skills;
        RosterService = new RosterService(this);
        StorageService = new StorageService(this);
        EconomyService = new EconomyService(this);
        WorldBossService = new WorldBossService(this, Clock);
        FactionService = new FactionService(this);
        // 第二玩法切片（roadmap Step 8）：卡牌对决的统一宿主流程入口。
        CardDuelService = new CardDuelService(this, RandomService);
        WorldMapService = new WorldMapService(this);
        WorldNpcEncounterService = new WorldNpcEncounterService(WorldContext.Content);
        WorldviewService.ApplyToState();
    }

    public SessionEvents Events { get; }
    public GameState State { get; private set; }
    public GameProfile Profile { get; private set; }
    public OnlineIdentityState OnlineIdentity { get; private set; }
    public GameConfig Config { get; }
    public GameSettings Settings { get; }
    public IContentRepository ContentRepository { get; }

    /// <summary>会话所属游戏包身份；存档创建/校验使用它，而不是全局静态 Current。</summary>
    internal string GameId { get; }

    /// <summary>时钟能力端口。只供本程序集装配使用，不是服务定位入口。</summary>
    internal IClock Clock { get; }

    /// <summary>随机能力端口。只供本程序集装配使用，不是服务定位入口。</summary>
    internal IRandomService RandomService { get; }

    /// <summary>成长模块上下文。读档替换状态时与三个既有模块 context 一起同步。</summary>
    internal Composition.ProgressionModuleContext ProgressionContext { get; }

    public BattleModuleContext BattleContext { get; }
    public StoryModuleContext StoryContext { get; }
    public WorldModuleContext WorldContext { get; }
    public GameActionContext GameActionContext { get; }
    public OnlinePlatformService OnlinePlatformService { get; }
    public OnlineIdentityService OnlineIdentityService { get; }
    public OnlineBattleReportPayloadBuilder OnlineBattleReportPayloadBuilder { get; }
    public OnlineBattleReportQueueService OnlineBattleReportQueueService { get; }
    public OnlineRewardService OnlineRewardService { get; }
    public OnlineAccountService OnlineAccountService { get; }
    public OnlineCloudSaveService OnlineCloudSaveService { get; }
    public OnlineLeaderboardService OnlineLeaderboardService { get; }
    public OnlineMailboxService OnlineMailboxService { get; }
    public OnlineAnnouncementService OnlineAnnouncementService { get; }
    public OnlineQuestService OnlineQuestService { get; }
    public WorldviewService WorldviewService { get; }
    public SaveGameService SaveGameService { get; }
    public ProfileService ProfileService { get; }
    public SessionFlowService SessionFlowService { get; }
    public RomanceService RomanceService { get; }
    public EndingResolverService EndingResolverService { get; }
    public RomanceDiagnosticService RomanceDiagnosticService { get; }
    public PartyService PartyService { get; }
    public InventoryService InventoryService { get; }
    public ChestService ChestService { get; }
    public CharacterService CharacterService { get; }
    public SkillMasteryService SkillMasteryService { get; }
    public LifeOriginService LifeOriginService { get; }
    public ItemUseService ItemUseService { get; }
    public BattleItemUseService BattleItemUseService { get; }
    public ShopService ShopService { get; }
    public EquipmentRefinementService EquipmentRefinementService { get; }
    public BattleHistoryService BattleHistoryService { get; }
    public BattleReportService BattleReportService { get; }
    public BattleReplayDiagnosticService BattleReplayDiagnosticService { get; }
    public BattleReplayPlaybackService BattleReplayPlaybackService { get; }
    public BattleObjectivePreviewService BattleObjectivePreviewService { get; }
    public BattleAiTurnService BattleAiTurnService { get; }
    public BattleService BattleService { get; }
    public BattleEncounterService BattleEncounterService { get; }
    public BattleEncounterDeploymentService BattleEncounterDeploymentService { get; }
    public BattleEncounterResultProjectionService BattleEncounterResultProjectionService { get; }
    public BattleEncounterResultPreviewService BattleEncounterResultPreviewService { get; }
    public BattleEncounterFlowService BattleEncounterFlowService { get; }
    public SpecialBattleService SpecialBattleService { get; }
    public WorldTriggerService WorldTriggerService { get; }
    public MapService MapService { get; }
    public GameActionDispatcher GameActionDispatcher { get; }
    public MudCommandService MudCommandService { get; }
    public WorldLocationCatalogService WorldLocationCatalogService { get; }
    public WorldLocationProjectionService WorldLocationProjectionService { get; }
    public WorldInteractionContentDiagnosticService WorldInteractionContentDiagnosticService { get; }
    public GameplayLoopService GameplayLoopService { get; }
    public StoryPresentationService StoryPresentationService { get; }
    public StoryInvocationAuditService StoryInvocationAuditService { get; }
    public GameProfileOwnershipAuditService ProfileOwnershipAuditService { get; }
    public GameFrameworkReadinessService GameFrameworkReadinessService { get; }
    public StoryTimeKeyExpirationService StoryTimeKeyExpirationService { get; }
    public StoryService StoryService { get; }
    public CultivationService CultivationService { get; }
    public DeathPenaltyService DeathPenaltyService { get; }
    public AlchemyService AlchemyService { get; }
    public HomeService HomeService { get; }
    public ExplorationService ExplorationService { get; }
    public BondService BondService { get; }
    public VenueService VenueService { get; }
    public QuestService QuestService { get; }
    public ArtifactService ArtifactService { get; }
    public FormationService FormationService { get; }
    public MountService MountService { get; }
    public DungeonService DungeonService { get; }
    public ActivityService ActivityService { get; }
    public AchievementService AchievementService { get; }
    public SkillService SkillService { get; }
    public RosterService RosterService { get; }
    public StorageService StorageService { get; }
    public EconomyService EconomyService { get; }
    public WorldBossService WorldBossService { get; }
    public FactionService FactionService { get; }

    /// <summary>卡牌对决（roadmap Step 8 第二玩法切片）的统一宿主流程入口。</summary>
    public CardDuelService CardDuelService { get; }
    public WorldMapService WorldMapService { get; }
    public WorldNpcEncounterService WorldNpcEncounterService { get; }
    public EventEngineService EventEngineService { get; }

    public void ReplaceState(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        State = state;
        State.Events.EnsureRandomSeed(RandomService);
        BattleContext.ReplaceState(state);
        StoryContext.ReplaceState(state);
        WorldContext.ReplaceState(state);
        ProgressionContext.ReplaceState(state);
        WorldviewService.ApplyToState();
        EventEngineService.SyncWithWorldview();
        // 读档/换局后活动对象不能继续引用旧状态；卡牌对决必须显式 RestoreDuel 才能继续。
        CardDuelService.OnStateReplaced();
    }

    public void ReplaceProfile(GameProfile profile) => Profile = profile;

    public void ReplaceOnlineIdentity(OnlineIdentityState identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        OnlineIdentity = identity;
    }
}
