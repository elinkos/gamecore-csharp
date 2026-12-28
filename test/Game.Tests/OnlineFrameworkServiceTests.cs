using System.Text.Json;
using Game.Application;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;

using Game.Foundation.Serialization;

namespace Game.Tests;

public sealed class OnlineFrameworkServiceTests
{
    private const string GuestId = "guest_online_framework_0001";
    private static readonly DateTimeOffset FixedNow = new(2026, 6, 19, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CloudSaveService_UploadsCanonicalSavePayload()
    {
        var online = new FakeOnlineService();
        var session = CreateSession(online);
        session.State.Currency.AddSilver(123);

        var result = await new OnlineCloudSaveService(session, () => FixedNow)
            .UploadCurrentSaveAsync("slot_1", "Slot 1", baseRevision: 7);

        Assert.True(result.Success);
        Assert.Equal([GuestId], online.CloudSaveUploadGuestIds);
        var payload = Assert.Single(online.CloudSaveUploads);
        Assert.Equal("slot_1", payload.SlotId);
        Assert.Equal("Slot 1", payload.DisplayName);
        Assert.Equal("xianwu", payload.WorldviewId);
        Assert.Equal(SaveGame.CurrentVersion, payload.SaveVersion);
        Assert.Equal(7, payload.BaseRevision);
        Assert.False(string.IsNullOrWhiteSpace(payload.ContentHash));
        var save = JsonSerializer.Deserialize<SaveGame>(payload.SaveJson, GameJson.Default);
        Assert.NotNull(save);
        Assert.Equal(SaveGame.CurrentVersion, save!.Version);
        Assert.Equal(123, save.Currency.Silver);
    }

    [Fact]
    public async Task CloudSaveService_DownloadAndLoad_ReplacesCurrentStateWhenConfirmed()
    {
        var sourceSession = CreateSession(new FakeOnlineService());
        sourceSession.State.Currency.AddSilver(456);
        var saveJson = JsonSerializer.Serialize(sourceSession.SaveGameService.CreateSave(), GameJson.Default);
        var metadata = new OnlineCloudSaveMetadata
        {
            SlotId = "slot_1",
            WorldviewId = "xianwu",
            SaveVersion = SaveGame.CurrentVersion,
            Revision = 2,
            UpdatedAt = FixedNow,
        };
        var online = new FakeOnlineService
        {
            DownloadResult = OnlineCloudSaveDownloadResult.Downloaded(metadata, saveJson),
        };
        var session = CreateSession(online);

        var result = await session.OnlineCloudSaveService.DownloadAndLoadAsync(
            "slot_1",
            overwriteLocalProgress: true);

        Assert.True(result.Success);
        Assert.Equal(456, session.State.Currency.Silver);
        Assert.Equal(["slot_1"], online.CloudSaveDownloadSlotIds);
    }

    [Fact]
    public async Task CloudSaveService_DownloadAndLoad_DoesNotSilentlyOverwriteDivergentLocalProgress()
    {
        var sourceSession = CreateSession(new FakeOnlineService());
        sourceSession.State.Currency.AddSilver(456);
        var saveJson = JsonSerializer.Serialize(sourceSession.SaveGameService.CreateSave(), GameJson.Default);
        var metadata = new OnlineCloudSaveMetadata
        {
            SlotId = "slot_1",
            WorldviewId = "xianwu",
            SaveVersion = SaveGame.CurrentVersion,
            Revision = 2,
            UpdatedAt = FixedNow,
        };
        var online = new FakeOnlineService
        {
            DownloadResult = OnlineCloudSaveDownloadResult.Downloaded(metadata, saveJson),
        };
        var session = CreateSession(online);
        session.State.Currency.AddSilver(999);

        var result = await session.OnlineCloudSaveService.DownloadAndLoadAsync("slot_1");

        Assert.False(result.Success);
        Assert.Equal(OnlineCloudSaveStatuses.Conflict, result.Status);
        Assert.Equal(metadata, result.Metadata);
        Assert.Equal(999, session.State.Currency.Silver);
    }

    [Fact]
    public async Task CloudSaveService_DownloadAndLoad_IdenticalContentIsNotReportedAsConflict()
    {
        var online = new FakeOnlineService();
        var session = CreateSession(online);
        session.State.Currency.AddSilver(777);
        var saveJson = JsonSerializer.Serialize(session.SaveGameService.CreateSave(), GameJson.Default);
        online.DownloadResult = OnlineCloudSaveDownloadResult.Downloaded(
            new OnlineCloudSaveMetadata { SlotId = "slot_1", WorldviewId = "xianwu" },
            saveJson);

        var result = await session.OnlineCloudSaveService.DownloadAndLoadAsync("slot_1");

        Assert.True(result.Success);
        Assert.Equal(OnlineCloudSaveStatuses.Downloaded, result.Status);
        Assert.Equal(777, session.State.Currency.Silver);
    }

    [Fact]
    public async Task LeaderboardMailboxAndAnnouncementServices_UseSessionIdentityAndWorldview()
    {
        var online = new FakeOnlineService();
        var session = CreateSession(online);

        await session.OnlineLeaderboardService.SubmitScoreAsync(
            "tower_depth",
            999,
            displayName: "Hero",
            runId: "run_1",
            metadata: new Dictionary<string, string> { ["difficulty"] = "hard" });
        await session.OnlineLeaderboardService.GetLeaderboardAsync("tower_depth", limit: 5, cursor: "next");
        await session.OnlineMailboxService.GetMailboxAsync(OnlineMailStatuses.All);
        await session.OnlineMailboxService.MarkReadAsync("mail_1");
        await session.OnlineAnnouncementService.GetFeedAsync();
        await session.OnlineAccountService.GetSessionAsync();

        Assert.Equal([GuestId], online.LeaderboardGuestIds);
        var submission = Assert.Single(online.LeaderboardSubmissions);
        Assert.Equal("tower_depth", submission.BoardId);
        Assert.Equal("xianwu", submission.WorldviewId);
        Assert.Equal(999, submission.Score);
        Assert.Equal("Hero", submission.DisplayName);
        Assert.Equal("run_1", submission.RunId);
        Assert.Equal("hard", submission.Metadata["difficulty"]);
        Assert.Equal([("tower_depth", 5, "next")], online.LeaderboardRequests);
        Assert.Equal([GuestId], online.MailboxGuestIds);
        Assert.Equal([OnlineMailStatuses.All], online.MailboxStatuses);
        Assert.Equal([(GuestId, "mail_1")], online.MailReadRequests);
        Assert.Equal(["xianwu"], online.AnnouncementWorldviews);
        Assert.Equal([GuestId], online.AccountGuestIds);
    }

    [Fact]
    public void FrameworkReadiness_IncludesOnlineFrameworkChecks()
    {
        var session = CreateSession(new FakeOnlineService());

        var report = session.GameFrameworkReadinessService.Scan();

        Assert.Contains(report.Checks, static check => check.Id == "online.identity" && check.Passed);
        Assert.Contains(report.Checks, static check => check.Id == "online.cloud_saves" && check.Passed);
        Assert.Contains(report.Checks, static check => check.Id == "online.leaderboards" && check.Passed);
        Assert.Contains(report.Checks, static check => check.Id == "online.mailbox" && check.Passed);
        Assert.Contains(report.Checks, static check => check.Id == "online.announcements" && check.Passed);
        Assert.DoesNotContain(report.Issues, static issue => issue.Area == "online");
    }

    private static GameSession CreateSession(IOnlineService onlineService)
    {
        var state = new GameState();
        state.Adventure.SetWorldviewId("xianwu");
        return new GameSession(
            state,
            TestContentFactory.CreateRepository(
                characters:
                [
                    TestContentFactory.CreateCharacterDefinition("hero"),
                ]),
            onlineService: onlineService,
            onlineIdentity: OnlineIdentityState.Restore(
                new OnlineIdentityRecord(
                    OnlineIdentityRecord.CurrentVersion,
                    GuestId,
                    FixedNow,
                    FixedNow),
                FixedNow));
    }

    private sealed class FakeOnlineService : IOnlineService
    {
        public List<string> AccountGuestIds { get; } = [];
        public List<string> CloudSaveUploadGuestIds { get; } = [];
        public List<OnlineCloudSavePayload> CloudSaveUploads { get; } = [];
        public List<string> CloudSaveDownloadSlotIds { get; } = [];
        public List<string> LeaderboardGuestIds { get; } = [];
        public List<OnlineLeaderboardScoreSubmission> LeaderboardSubmissions { get; } = [];
        public List<(string BoardId, int Limit, string? Cursor)> LeaderboardRequests { get; } = [];
        public List<string> MailboxGuestIds { get; } = [];
        public List<string> MailboxStatuses { get; } = [];
        public List<(string GuestId, string MailId)> MailReadRequests { get; } = [];
        public List<string> AnnouncementWorldviews { get; } = [];
        public OnlineCloudSaveDownloadResult DownloadResult { get; set; } =
            OnlineCloudSaveDownloadResult.Unavailable("Not configured.");

        public ValueTask<OnlineStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineStatus.Online());

        public ValueTask<OnlineCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new OnlineCapabilities { WorldviewId = "xianwu" });

        public ValueTask<OnlineContentManifest> GetManifestAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new OnlineContentManifest { WorldviewId = "xianwu" });

        public ValueTask<OnlineAccountSession> GetAccountSessionAsync(
            string guestId,
            CancellationToken cancellationToken = default)
        {
            AccountGuestIds.Add(guestId);
            return ValueTask.FromResult(new OnlineAccountSession
            {
                GuestId = guestId,
                AccountId = guestId,
                DisplayName = "Test Guest",
                IsGuest = true,
                ServerTime = FixedNow,
            });
        }

        public ValueTask<OnlineBattleReportSubmissionResult> SubmitBattleReportAsync(
            string guestId,
            OnlineBattleReportPayload payload,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineBattleReportSubmissionResult.Unavailable("Not configured."));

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
            CancellationToken cancellationToken = default)
        {
            CloudSaveUploadGuestIds.Add(guestId);
            CloudSaveUploads.Add(payload);
            return ValueTask.FromResult(OnlineCloudSaveUploadResult.Uploaded(new OnlineCloudSaveMetadata
            {
                SlotId = payload.SlotId,
                DisplayName = payload.DisplayName,
                WorldviewId = payload.WorldviewId,
                SaveVersion = payload.SaveVersion,
                Revision = payload.BaseRevision + 1,
                ContentHash = payload.ContentHash,
                SizeBytes = payload.SaveJson.Length,
                UpdatedAt = FixedNow,
            }));
        }

        public ValueTask<OnlineCloudSaveDownloadResult> DownloadCloudSaveAsync(
            string guestId,
            string slotId,
            CancellationToken cancellationToken = default)
        {
            CloudSaveDownloadSlotIds.Add(slotId);
            return ValueTask.FromResult(DownloadResult);
        }

        public ValueTask<OnlineLeaderboardSubmitResult> SubmitLeaderboardScoreAsync(
            string guestId,
            OnlineLeaderboardScoreSubmission submission,
            CancellationToken cancellationToken = default)
        {
            LeaderboardGuestIds.Add(guestId);
            LeaderboardSubmissions.Add(submission);
            return ValueTask.FromResult(OnlineLeaderboardSubmitResult.Submitted(new OnlineLeaderboardEntry
            {
                Rank = 1,
                GuestId = guestId,
                DisplayName = submission.DisplayName,
                Score = submission.Score,
                WorldviewId = submission.WorldviewId,
                SubmittedAt = FixedNow,
                Metadata = submission.Metadata,
            }));
        }

        public ValueTask<OnlineLeaderboardPage> GetLeaderboardAsync(
            string boardId,
            int limit = 50,
            string? cursor = null,
            CancellationToken cancellationToken = default)
        {
            LeaderboardRequests.Add((boardId, limit, cursor));
            return ValueTask.FromResult(new OnlineLeaderboardPage
            {
                BoardId = boardId,
                ServerTime = FixedNow,
                Entries = [],
            });
        }

        public ValueTask<OnlineMailbox> GetMailboxAsync(
            string guestId,
            string status = OnlineMailStatuses.Unread,
            CancellationToken cancellationToken = default)
        {
            MailboxGuestIds.Add(guestId);
            MailboxStatuses.Add(status);
            return ValueTask.FromResult(OnlineMailbox.Empty);
        }

        public ValueTask<OnlineMailActionResult> MarkMailReadAsync(
            string guestId,
            string mailId,
            CancellationToken cancellationToken = default)
        {
            MailReadRequests.Add((guestId, mailId));
            return ValueTask.FromResult(OnlineMailActionResult.Completed(mailId));
        }

        public ValueTask<OnlineAnnouncementFeed> GetAnnouncementsAsync(
            string worldviewId,
            CancellationToken cancellationToken = default)
        {
            AnnouncementWorldviews.Add(worldviewId);
            return ValueTask.FromResult(OnlineAnnouncementFeed.Empty(worldviewId));
        }
    }
}
