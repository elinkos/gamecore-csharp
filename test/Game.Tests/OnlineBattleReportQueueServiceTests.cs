using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Tests;

public sealed class OnlineBattleReportQueueServiceTests
{
    private const string GuestId = "guest_test00000001";
    private static readonly DateTimeOffset FixedNow = new(2026, 6, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Enqueue_AddsStableEntryAndDeduplicatesByIdempotencyKey()
    {
        var session = CreateSession(new FakeOnlineService());
        AddBattleHistory(session, "battle_run_00000001");

        var first = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000001", "trial_sword_tomb");
        var second = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000001", "trial_sword_tomb");

        Assert.Same(first, second);
        Assert.Single(session.State.OnlineBattleReports.Entries);
        Assert.Equal(1, first.EntryNumber);
        Assert.Equal("battle_run_00000001", first.RunId);
        Assert.Equal("trial_sword_tomb", first.ActivityId);
        Assert.Equal("xianwu:activity:trial_sword_tomb:battle:battle_run_00000001", first.IdempotencyKey);
        Assert.Equal(OnlineBattleReportQueueStatuses.Pending, first.Status);
    }

    [Fact]
    public void Enqueue_PublishesQueueChangedOnlyWhenEntryIsAdded()
    {
        var session = CreateSession(new FakeOnlineService());
        AddBattleHistory(session, "battle_run_00000006");
        var eventCount = 0;
        using var subscription = session.Events.Subscribe<OnlineBattleReportQueueChangedEvent>(_ => eventCount++);

        session.OnlineBattleReportQueueService.Enqueue("battle_run_00000006");
        session.OnlineBattleReportQueueService.Enqueue("battle_run_00000006");

        Assert.Equal(1, eventCount);
    }

    [Fact]
    public void GetSummary_ReturnsCountsByStatus()
    {
        var session = CreateSession(new FakeOnlineService());
        AddBattleHistory(session, "battle_run_00000007");
        AddBattleHistory(session, "battle_run_00000008");
        AddBattleHistory(session, "battle_run_00000009");
        var pending = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000007");
        var failed = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000008");
        var submitted = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000009");

        session.State.OnlineBattleReports.MarkFailed(failed.EntryNumber, FixedNow, "temporary failure");
        session.State.OnlineBattleReports.MarkSubmitted(submitted.EntryNumber, FixedNow, duplicate: false);

        var summary = session.OnlineBattleReportQueueService.GetSummary(FixedNow);

        Assert.Equal(3, summary.TotalCount);
        Assert.Equal(1, summary.PendingCount);
        Assert.Equal(1, summary.FailedCount);
        Assert.Equal(0, summary.RejectedCount);
        Assert.Equal(1, summary.SubmittedCount);
        Assert.Equal(1, summary.ProcessableCount);
        Assert.Equal(1, summary.WaitingRetryCount);
        Assert.Equal(FixedNow.AddSeconds(60), summary.NextRetryAtUtc);
        Assert.Equal(OnlineBattleReportQueueStatuses.Pending, pending.Status);
    }

    [Fact]
    public async Task ProcessPendingAsync_SubmitsPendingEntriesWithGuestIdentity()
    {
        var service = new FakeOnlineService
        {
            ResultFactory = payload => OnlineBattleReportSubmissionResult.Submitted(new OnlineBattleReportReceipt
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
        var session = CreateSession(service);
        AddBattleHistory(session, "battle_run_00000002");
        var entry = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000002");

        var result = await new OnlineBattleReportQueueService(session, () => FixedNow)
            .ProcessPendingAsync();

        Assert.Equal(1, result.SubmittedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(0, result.RejectedCount);
        Assert.Equal([entry], result.Entries);
        Assert.Equal([GuestId], service.GuestIds);
        Assert.Equal(["xianwu:battle:battle_run_00000002"], service.Payloads.Select(static payload => payload.IdempotencyKey).ToArray());
        Assert.Equal(OnlineBattleReportQueueStatuses.Submitted, entry.Status);
        Assert.Equal(1, entry.AttemptCount);
        Assert.Equal(FixedNow, entry.LastAttemptAtUtc);
        Assert.Equal(FixedNow, entry.SubmittedAtUtc);
        Assert.Null(entry.LastError);
    }

    [Fact]
    public async Task ProcessPendingAsync_PublishesQueueChangedWhenEntriesAreProcessed()
    {
        var service = new FakeOnlineService
        {
            ResultFactory = payload => OnlineBattleReportSubmissionResult.Submitted(new OnlineBattleReportReceipt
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
        var session = CreateSession(service);
        AddBattleHistory(session, "battle_run_00000010");
        session.OnlineBattleReportQueueService.Enqueue("battle_run_00000010");
        var eventCount = 0;
        using var subscription = session.Events.Subscribe<OnlineBattleReportQueueChangedEvent>(_ => eventCount++);

        await new OnlineBattleReportQueueService(session, () => FixedNow)
            .ProcessPendingAsync();

        Assert.Equal(1, eventCount);
    }

    [Fact]
    public async Task ProcessPendingAsync_MarksFailedEntriesForRetry()
    {
        var service = new FakeOnlineService
        {
            ResultFactory = _ => OnlineBattleReportSubmissionResult.Unavailable("server unavailable"),
        };
        var session = CreateSession(service);
        AddBattleHistory(session, "battle_run_00000003");
        var entry = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000003");

        var result = await new OnlineBattleReportQueueService(session, () => FixedNow)
            .ProcessPendingAsync();

        Assert.Equal(0, result.SubmittedCount);
        Assert.Equal(1, result.FailedCount);
        Assert.Equal(0, result.RejectedCount);
        Assert.Equal(OnlineBattleReportQueueStatuses.Failed, entry.Status);
        Assert.Equal(1, entry.AttemptCount);
        Assert.Equal(FixedNow, entry.LastAttemptAtUtc);
        Assert.Null(entry.SubmittedAtUtc);
        Assert.Equal("server unavailable", entry.LastError);
        Assert.Equal([entry], session.State.OnlineBattleReports.PendingEntries);

        var summary = session.OnlineBattleReportQueueService.GetSummary(FixedNow);
        Assert.Equal(0, summary.ProcessableCount);
        Assert.Equal(1, summary.WaitingRetryCount);
        Assert.Equal(FixedNow.AddSeconds(60), summary.NextRetryAtUtc);
    }

    [Fact]
    public async Task ProcessPendingAsync_MarksRejectedEntriesAsTerminal()
    {
        var service = new FakeOnlineService
        {
            ResultFactory = _ => OnlineBattleReportSubmissionResult.Rejected(
                "invalid_battle_report",
                "Session.CommandCount must match CommandTrace length"),
        };
        var session = CreateSession(service);
        AddBattleHistory(session, "battle_run_00000013");
        var entry = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000013");
        var queue = new OnlineBattleReportQueueService(session, () => FixedNow);

        var result = await queue.ProcessPendingAsync();
        var retried = await queue.ProcessPendingAsync();

        Assert.Equal(0, result.SubmittedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(1, result.RejectedCount);
        Assert.Equal([entry], result.Entries);
        Assert.Empty(retried.Entries);
        Assert.Single(service.Payloads);
        Assert.Equal(OnlineBattleReportQueueStatuses.Rejected, entry.Status);
        Assert.Equal(1, entry.AttemptCount);
        Assert.Equal(FixedNow, entry.LastAttemptAtUtc);
        Assert.Null(entry.SubmittedAtUtc);
        Assert.Equal("invalid_battle_report: Session.CommandCount must match CommandTrace length", entry.LastError);
        Assert.Empty(session.State.OnlineBattleReports.PendingEntries);

        var summary = queue.GetSummary(FixedNow);
        Assert.Equal(1, summary.RejectedCount);
        Assert.Equal(0, summary.ProcessableCount);
        Assert.Equal(0, summary.WaitingRetryCount);
        Assert.Null(summary.NextRetryAtUtc);
    }

    [Fact]
    public async Task ProcessPendingAsync_RetriesFailedEntriesAfterBackoff()
    {
        var service = new FakeOnlineService
        {
            ResultFactory = _ => OnlineBattleReportSubmissionResult.Unavailable("first failure"),
        };
        var session = CreateSession(service);
        AddBattleHistory(session, "battle_run_00000004");
        var entry = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000004");
        var now = FixedNow;
        var queue = new OnlineBattleReportQueueService(session, () => now);

        await queue.ProcessPendingAsync();
        service.ResultFactory = payload => OnlineBattleReportSubmissionResult.Submitted(new OnlineBattleReportReceipt
        {
            GuestId = GuestId,
            IdempotencyKey = payload.IdempotencyKey,
            RunId = payload.RunId,
            BattleId = payload.BattleId,
            WorldviewId = payload.WorldviewId,
            Outcome = payload.Outcome,
            AcceptedAt = FixedNow.AddMinutes(5),
            Duplicate = true,
        });

        var skipped = await queue.ProcessPendingAsync();

        Assert.Equal(0, skipped.SubmittedCount);
        Assert.Equal(0, skipped.FailedCount);
        Assert.Equal(0, skipped.RejectedCount);
        Assert.Empty(skipped.Entries);
        Assert.Single(service.Payloads);
        Assert.Equal(OnlineBattleReportQueueStatuses.Failed, entry.Status);

        now = FixedNow.AddSeconds(60);
        var result = await queue.ProcessPendingAsync();

        Assert.Equal(1, result.SubmittedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(0, result.RejectedCount);
        Assert.Equal(OnlineBattleReportQueueStatuses.Submitted, entry.Status);
        Assert.Equal(2, entry.AttemptCount);
        Assert.Equal(FixedNow.AddMinutes(5), entry.SubmittedAtUtc);
        Assert.Equal("duplicate", entry.LastError);
    }

    [Fact]
    public async Task ProcessPendingAsync_UsesConfiguredBatchSizeAndRetryDelay()
    {
        var service = new FakeOnlineService
        {
            ResultFactory = _ => OnlineBattleReportSubmissionResult.Unavailable("server unavailable"),
        };
        var state = new GameState();
        state.Adventure.SetWorldviewId("xianwu");
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(),
            config: new GameConfig
            {
                OnlineBattleReportSubmitBatchSize = 1,
                OnlineBattleReportRetryBaseDelaySeconds = 10,
                OnlineBattleReportRetryMaxDelaySeconds = 15,
            },
            onlineService: service,
            onlineIdentity: OnlineIdentityState.Restore(
                new OnlineIdentityRecord(
                    OnlineIdentityRecord.CurrentVersion,
                    GuestId,
                    FixedNow,
                    FixedNow),
                FixedNow));
        AddBattleHistory(session, "battle_run_00000011");
        AddBattleHistory(session, "battle_run_00000012");
        var first = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000011");
        var second = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000012");

        var queue = new OnlineBattleReportQueueService(session, () => FixedNow);
        var firstBatch = await queue.ProcessPendingAsync();

        Assert.Equal([first], firstBatch.Entries);
        Assert.Equal(OnlineBattleReportQueueStatuses.Failed, first.Status);
        Assert.Equal(OnlineBattleReportQueueStatuses.Pending, second.Status);
        var summary = queue.GetSummary(FixedNow);
        Assert.Equal(1, summary.ProcessableCount);
        Assert.Equal(1, summary.WaitingRetryCount);
        Assert.Equal(FixedNow.AddSeconds(10), summary.NextRetryAtUtc);

        session.State.OnlineBattleReports.MarkFailed(first.EntryNumber, FixedNow.AddSeconds(10), "second failure");
        summary = queue.GetSummary(FixedNow.AddSeconds(10));

        Assert.Equal(FixedNow.AddSeconds(25), summary.NextRetryAtUtc);
    }

    [Fact]
    public void SaveGame_RoundTripsOnlineBattleReportQueue()
    {
        var session = CreateSession(new FakeOnlineService());
        AddBattleHistory(session, "battle_run_00000005");
        var entry = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000005", "trial_sword_tomb");
        session.State.OnlineBattleReports.MarkFailed(entry.EntryNumber, FixedNow, "temporary network failure");

        var saveGame = session.SaveGameService.CreateSave();
        session.SaveGameService.LoadSave(saveGame);

        var restored = Assert.Single(session.State.OnlineBattleReports.Entries);
        Assert.Equal(SaveGame.CurrentVersion, saveGame.Version);
        Assert.Equal(entry.EntryNumber, restored.EntryNumber);
        Assert.Equal("battle_run_00000005", restored.RunId);
        Assert.Equal("trial_sword_tomb", restored.ActivityId);
        Assert.Equal(entry.IdempotencyKey, restored.IdempotencyKey);
        Assert.Equal(OnlineBattleReportQueueStatuses.Failed, restored.Status);
        Assert.Equal(1, restored.AttemptCount);
        Assert.Equal(FixedNow, restored.LastAttemptAtUtc);
        Assert.Equal("temporary network failure", restored.LastError);
    }

    [Fact]
    public void SaveGame_RoundTripsRejectedOnlineBattleReportQueue()
    {
        var session = CreateSession(new FakeOnlineService());
        AddBattleHistory(session, "battle_run_00000014");
        var entry = session.OnlineBattleReportQueueService.Enqueue("battle_run_00000014", "trial_sword_tomb");
        session.State.OnlineBattleReports.MarkRejected(
            entry.EntryNumber,
            FixedNow,
            "invalid_battle_report: command count mismatch");

        var saveGame = session.SaveGameService.CreateSave();
        session.SaveGameService.LoadSave(saveGame);

        var restored = Assert.Single(session.State.OnlineBattleReports.Entries);
        Assert.Equal(OnlineBattleReportQueueStatuses.Rejected, restored.Status);
        Assert.Equal(1, restored.AttemptCount);
        Assert.Equal(FixedNow, restored.LastAttemptAtUtc);
        Assert.Null(restored.SubmittedAtUtc);
        Assert.Equal("invalid_battle_report: command count mismatch", restored.LastError);
        Assert.Empty(session.State.OnlineBattleReports.PendingEntries);
    }

    private static GameSession CreateSession(IOnlineService onlineService)
    {
        var state = new GameState();
        state.Adventure.SetWorldviewId("xianwu");
        return new GameSession(
            state,
            TestContentFactory.CreateRepository(),
            onlineService: onlineService,
            onlineIdentity: OnlineIdentityState.Restore(
                new OnlineIdentityRecord(
                    OnlineIdentityRecord.CurrentVersion,
                    GuestId,
                    FixedNow,
                    FixedNow),
                FixedNow));
    }

    private static void AddBattleHistory(GameSession session, string runId)
    {
        session.State.BattleHistory.Append(
            session.State.Clock,
            runId,
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"],
            settlement: new BattleHistorySettlement(
                ExperiencePerMember: 12,
                Silver: 34,
                Gold: 0,
                Drops: []));
    }

    private sealed class FakeOnlineService : IOnlineService
    {
        public Func<OnlineBattleReportPayload, OnlineBattleReportSubmissionResult> ResultFactory { get; set; } =
            static _ => OnlineBattleReportSubmissionResult.Unavailable("Not configured.");

        public List<string> GuestIds { get; } = [];

        public List<OnlineBattleReportPayload> Payloads { get; } = [];

        public ValueTask<OnlineStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineStatus.Online());

        public ValueTask<OnlineCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new OnlineCapabilities
            {
                WorldviewId = "xianwu",
                Features =
                [
                    new OnlineFeatureFlag
                    {
                        Id = "seasonal_trial",
                        Enabled = true,
                    },
                ],
            });

        public ValueTask<OnlineContentManifest> GetManifestAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new OnlineContentManifest
            {
                WorldviewId = "xianwu",
                Activities =
                [
                    new OnlineActivitySummary
                    {
                        Id = "trial_sword_tomb",
                        FeatureId = "seasonal_trial",
                        WorldviewId = "xianwu",
                    },
                ],
            });

        public ValueTask<OnlineBattleReportSubmissionResult> SubmitBattleReportAsync(
            string guestId,
            OnlineBattleReportPayload payload,
            CancellationToken cancellationToken = default)
        {
            GuestIds.Add(guestId);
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

        public ValueTask<OnlineAccountSession> GetAccountSessionAsync(
            string guestId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineAccountSession.Offline(guestId));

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
