using Game.Application;
using Game.Content.Loading;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;
using Xunit;

namespace Game.Tests;

/// <summary>
/// 异步在线契约端到端验收（roadmap Step 9）：
/// 重复提交只产生一次服务器事实；网络失败不改变本地核心结果；
/// 重启后 outbox 可恢复；receipt 与本地战报/队列条目审计关联；
/// 离线降级（NullOnlineService → Unavailable）不阻塞本地玩法。
/// </summary>
public sealed class OnlineOutboxContractTests
{
    private const string GuestId = "guest_outbox00001";
    private static readonly DateTimeOffset FixedNow = new(2026, 7, 1, 9, 0, 0, TimeSpan.Zero);

    private static InMemoryContentRepository CreateContentRepository()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition("enemy", level: 3);
        var battle = new BattleDefinition
        {
            Id = "battle_outbox",
            Name = "Outbox Battle",
            MapId = "test_map",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    Team = 1,
                    PartyIndex = 0,
                    UnitId = "hero",
                    Position = new GridPosition(0, 0),
                },
                new BattleParticipantDefinition
                {
                    Team = 2,
                    CharacterId = "enemy",
                    UnitId = "enemy",
                    Position = new GridPosition(3, 0),
                },
            ],
        };
        return TestContentFactory.CreateRepository(
            characters: [heroDefinition, enemyDefinition],
            battles: [battle]);
    }

    private static GameSession CreateBattleSession(IOnlineService onlineService)
    {
        var repository = CreateContentRepository();
        var heroDefinition = repository.GetCharacter("hero");
        var state = new GameState();
        state.Adventure.SetWorldviewId("xianwu");
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        state.Adventure.SetRound(2);
        return new GameSession(
            state,
            repository,
            onlineService: onlineService,
            onlineIdentity: OnlineIdentityState.Restore(
                new OnlineIdentityRecord(
                    OnlineIdentityRecord.CurrentVersion,
                    GuestId,
                    FixedNow,
                    FixedNow),
                FixedNow),
            clock: new FixedClock(FixedNow),
            config: new GameConfig
            {
                BattleGoldDropChance = 0d,
                OrdinaryBattleDropChance = 0d,
            });
    }

    /// <summary>真实战斗结算（产生本地事实 + 自动入队 outbox）。</summary>
    private static BattleCompletionResult CompleteRealBattle(GameSession session)
    {
        var enemyInstance = TestContentFactory.CreateCharacterInstance(
            "enemy",
            TestContentFactory.CreateCharacterDefinition("enemy", level: 3));
        var battleState = new BattleState(
            new BattleGrid(4, 4),
            [
                new BattleUnit("hero", session.State.Party.GetMember("hero")!, 1, new GridPosition(0, 0), hp: 230, mp: 31),
                new BattleUnit("enemy", enemyInstance, 2, new GridPosition(3, 0), hp: 0),
            ]);
        battleState.GetUnit("hero").ActionGauge = 100;
        new BattleEngine().BeginAction(battleState, "hero");
        var request = new OrdinaryBattleRequest("battle_outbox", ["hero"]);
        return session.BattleService.CompleteBattle(battleState, request, isWin: true);
    }

    private static GameSession CreateTargetSession(IOnlineService onlineService)
    {
        var state = new GameState();
        state.Adventure.SetWorldviewId("xianwu");
        // 时钟前移 1 小时：Failed 条目的重试退避窗口（默认 60s）已过，立即可重试。
        return new GameSession(
            state,
            CreateContentRepository(),
            onlineService: onlineService,
            onlineIdentity: OnlineIdentityState.Restore(
                new OnlineIdentityRecord(
                    OnlineIdentityRecord.CurrentVersion,
                    GuestId,
                    FixedNow,
                    FixedNow),
                FixedNow),
            clock: new FixedClock(FixedNow.AddHours(1)));
    }

    private static FakeOnlineService SubmittableService() => new()
    {
        ResultFactory = static payload => OnlineBattleReportSubmissionResult.Submitted(new OnlineBattleReportReceipt
        {
            GuestId = GuestId,
            IdempotencyKey = payload.IdempotencyKey,
            RunId = payload.RunId,
            BattleId = payload.BattleId,
            WorldviewId = payload.WorldviewId,
            Outcome = payload.Outcome,
            AcceptedAt = FixedNow,
            Duplicate = false,
        }),
    };

    [Fact]
    public async Task DuplicateSubmission_ProducesSingleServerFact()
    {
        var online = SubmittableService();
        var session = CreateBattleSession(online);
        var completion = CompleteRealBattle(session);

        // 战斗结算自动入队（outbox）。
        var entry = Assert.Single(session.State.OnlineBattleReports.Entries);
        Assert.Equal(OnlineBattleReportQueueStatuses.Pending, entry.Status);
        Assert.Equal(completion.HistoryEntry!.RunId, entry.RunId);

        var queue = session.OnlineBattleReportQueueService;
        await queue.ProcessPendingAsync();
        Assert.Equal(OnlineBattleReportQueueStatuses.Submitted, entry.Status);
        Assert.Single(online.Payloads);

        // 再次处理：已 Submitted 的条目不在待处理集合，不会产生第二次服务器事实。
        await queue.ProcessPendingAsync();
        Assert.Single(online.Payloads);
        Assert.Single(session.State.OnlineBattleReports.Entries);

        // 服务器副本回放（重复投递 receipt Duplicate=true）同样只确认一次事实。
        var duplicateEntry = session.State.OnlineBattleReports.Entries[0];
        session.State.OnlineBattleReports.MarkSubmitted(duplicateEntry.EntryNumber, FixedNow, duplicate: true);
        Assert.Equal("duplicate", duplicateEntry.LastError);
        Assert.Equal(OnlineBattleReportQueueStatuses.Submitted, duplicateEntry.Status);
        Assert.Single(online.Payloads);
    }

    [Fact]
    public async Task NetworkFailure_DoesNotChangeLocalCoreResults()
    {
        var online = new FakeOnlineService
        {
            ResultFactory = static _ => OnlineBattleReportSubmissionResult.Unavailable("connection refused"),
        };
        var session = CreateBattleSession(online);
        var completion = CompleteRealBattle(session);
        var silverBefore = session.State.Currency.Silver;
        var historyBefore = session.State.BattleHistory.Entries.Count;
        var entry = Assert.Single(session.State.OnlineBattleReports.Entries);

        var result = await session.OnlineBattleReportQueueService.ProcessPendingAsync();

        Assert.Equal(1, result.FailedCount);
        Assert.Equal(OnlineBattleReportQueueStatuses.Failed, entry.Status);
        Assert.Contains("connection refused", entry.LastError, StringComparison.Ordinal);
        // 本地核心事实不受网络失败影响。
        Assert.Equal(historyBefore, session.State.BattleHistory.Entries.Count);
        Assert.Equal(silverBefore, session.State.Currency.Silver);
        Assert.Equal(completion.HistoryEntry!.RunId, entry.RunId);
        // 待重试（指数退避窗口内不立即重试）。
        var summary = session.OnlineBattleReportQueueService.GetSummary(FixedNow);
        Assert.Equal(1, summary.WaitingRetryCount);
    }

    [Fact]
    public async Task Outbox_SurvivesRestartAndResumesSubmission()
    {
        var offline = new FakeOnlineService
        {
            ResultFactory = static _ => OnlineBattleReportSubmissionResult.Unavailable("offline"),
        };
        var session = CreateBattleSession(offline);
        var completion = CompleteRealBattle(session);
        await session.OnlineBattleReportQueueService.ProcessPendingAsync();
        var entryBefore = Assert.Single(session.State.OnlineBattleReports.Entries);

        // 重启：存档 → 新会话读档 → outbox 恢复并继续提交。
        var saveGame = session.SaveGameService.CreateSave();
        Assert.NotNull(saveGame.BattleHistory); // save-side diagnostic
        var online = SubmittableService();
        var resumedSession = CreateTargetSession(online);
        resumedSession.SaveGameService.LoadSave(saveGame);

        var restoredEntry = Assert.Single(resumedSession.State.OnlineBattleReports.Entries);
        Assert.Equal(entryBefore.EntryNumber, restoredEntry.EntryNumber);
        Assert.Equal(entryBefore.IdempotencyKey, restoredEntry.IdempotencyKey);
        Assert.Equal(OnlineBattleReportQueueStatuses.Failed, restoredEntry.Status);

        var queue = resumedSession.OnlineBattleReportQueueService;
        Assert.NotEmpty(resumedSession.State.BattleHistory.Entries);
        Assert.Equal(OnlineBattleReportQueueStatuses.Failed, resumedSession.State.OnlineBattleReports.Entries[0].Status);
        var result = await queue.ProcessPendingAsync(maxCount: 1);

        Assert.Equal(1, result.SubmittedCount);
        Assert.Equal(OnlineBattleReportQueueStatuses.Submitted, restoredEntry.Status);
        Assert.Equal(completion.HistoryEntry!.RunId, restoredEntry.RunId);
        Assert.Equal([completion.HistoryEntry.RunId], online.Payloads.Select(static payload => payload.RunId).ToArray());
    }

    [Fact]
    public async Task OfflineDegradation_KeepsLocalGamePlayable()
    {
        var session = CreateBattleSession(NullOnlineService.Instance);
        var completion = CompleteRealBattle(session);
        Assert.NotEmpty(session.State.BattleHistory.Entries);

        var entry = Assert.Single(session.State.OnlineBattleReports.Entries);
        var result = await session.OnlineBattleReportQueueService.ProcessPendingAsync();

        Assert.Equal(1, result.FailedCount);
        Assert.Equal(OnlineBattleReportQueueStatuses.Failed, entry.Status);
        Assert.Contains("offline", entry.LastError, StringComparison.Ordinal);
        // 离线降级：本地玩法事实完整可玩（战斗结算、战报、队列待重试）。
        Assert.Equal(completion.HistoryEntry!.RunId, entry.RunId);
        Assert.NotNull(session.BattleReportService.GetReport(completion.HistoryEntry.RunId));
    }

    [Fact]
    public async Task RejectedEntry_IsTerminalAndNotRetried()
    {
        var online = new FakeOnlineService
        {
            ResultFactory = static _ => OnlineBattleReportSubmissionResult.Rejected(
                "invalid_battle_report",
                "command count mismatch"),
        };
        var session = CreateBattleSession(online);
        CompleteRealBattle(session);

        var first = await session.OnlineBattleReportQueueService.ProcessPendingAsync();
        Assert.Equal(1, first.RejectedCount);
        var entry = Assert.Single(session.State.OnlineBattleReports.Entries);
        Assert.Equal(OnlineBattleReportQueueStatuses.Rejected, entry.Status);
        Assert.Contains("invalid_battle_report", entry.LastError, StringComparison.Ordinal);
        // 冲突/拒绝是终态：不再进入待处理集合（客户端修正前不重试）。
        var second = await session.OnlineBattleReportQueueService.ProcessPendingAsync();
        Assert.Empty(second.Entries);
        Assert.Equal(0, second.SubmittedCount);
        Assert.Single(online.Payloads);
    }

    [Fact]
    public async Task Receipt_CorrelatesWithQueueEntryAndLocalHistory()
    {
        var online = SubmittableService();
        var session = CreateBattleSession(online);
        var completion = CompleteRealBattle(session);
        var entry = Assert.Single(session.State.OnlineBattleReports.Entries);

        await session.OnlineBattleReportQueueService.ProcessPendingAsync();

        // 审计关联：receipt 与队列条目、本地战报 history 共享同一 RunId/IdempotencyKey。
        var payload = Assert.Single(online.Payloads);
        Assert.Equal(entry.IdempotencyKey, payload.IdempotencyKey);
        Assert.Equal(entry.RunId, payload.RunId);
        Assert.Equal(completion.HistoryEntry!.RunId, entry.RunId);
        Assert.Equal(FixedNow, entry.SubmittedAtUtc);
        var report = session.BattleReportService.GetReport(entry.RunId);
        Assert.Equal(entry.RunId, report.RunId);
    }

    private sealed class FakeOnlineService : IOnlineService
    {
        public Func<OnlineBattleReportPayload, OnlineBattleReportSubmissionResult> ResultFactory { get; set; } =
            static _ => OnlineBattleReportSubmissionResult.Unavailable("Not configured.");

        public List<OnlineBattleReportPayload> Payloads { get; } = [];

        public ValueTask<OnlineStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineStatus.Online());

        public ValueTask<OnlineCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new OnlineCapabilities
            {
                WorldviewId = "xianwu",
                Features = [],
            });

        public ValueTask<OnlineContentManifest> GetManifestAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineContentManifest.Empty);

        public ValueTask<OnlineAccountSession> GetAccountSessionAsync(
            string guestId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineAccountSession.Offline(guestId));

        public ValueTask<OnlineBattleReportSubmissionResult> SubmitBattleReportAsync(
            string guestId,
            OnlineBattleReportPayload payload,
            CancellationToken cancellationToken = default)
        {
            Payloads.Add(payload);
            return ValueTask.FromResult(ResultFactory(payload));
        }

        public ValueTask<IReadOnlyList<OnlineRewardGrant>> GetRewardsAsync(
            string guestId,
            string status = OnlineRewardStatuses.Pending,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlyList<OnlineRewardGrant>>([]);

        public ValueTask<OnlineRewardClaimResult> ClaimRewardAsync(
            string guestId,
            string rewardId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineRewardClaimResult.Unavailable("Not configured."));

        public ValueTask<IReadOnlyList<OnlineCloudSaveMetadata>> GetCloudSavesAsync(
            string guestId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlyList<OnlineCloudSaveMetadata>>([]);

        public ValueTask<OnlineCloudSaveUploadResult> UploadCloudSaveAsync(
            string guestId,
            OnlineCloudSavePayload payload,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineCloudSaveUploadResult.Unavailable("Not configured."));

        public ValueTask<OnlineCloudSaveDownloadResult> DownloadCloudSaveAsync(
            string guestId,
            string slotId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineCloudSaveDownloadResult.Unavailable("Not configured."));

        public ValueTask<OnlineLeaderboardSubmitResult> SubmitLeaderboardScoreAsync(
            string guestId,
            OnlineLeaderboardScoreSubmission submission,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineLeaderboardSubmitResult.Unavailable("Not configured."));

        public ValueTask<OnlineLeaderboardPage> GetLeaderboardAsync(
            string boardId,
            int limit = 50,
            string? cursor = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineLeaderboardPage.Empty(boardId));

        public ValueTask<OnlineMailbox> GetMailboxAsync(
            string guestId,
            string status = OnlineMailStatuses.Unread,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineMailbox.Empty);

        public ValueTask<OnlineMailActionResult> MarkMailReadAsync(
            string guestId,
            string mailId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineMailActionResult.Unavailable("Not configured."));

        public ValueTask<OnlineAnnouncementFeed> GetAnnouncementsAsync(
            string worldviewId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineAnnouncementFeed.Empty(worldviewId));
    }
}
