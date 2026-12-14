using Game.Application;
using Game.Core.Model;

namespace Game.Tests;

public sealed class OnlinePlatformServiceTests
{
    [Fact]
    public async Task GameSession_UsesOfflineOnlineServiceByDefault()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());

        var result = await session.OnlinePlatformService.RefreshAsync();

        Assert.False(result.Status.IsOnline);
        Assert.Equal(OnlineConnectionState.Offline, session.OnlinePlatformService.Status.State);
        Assert.Empty(session.OnlinePlatformService.Capabilities.Features);
        Assert.Empty(session.OnlinePlatformService.Manifest.Activities);
    }

    [Fact]
    public async Task RefreshAsync_CachesStatusCapabilitiesAndManifest()
    {
        var service = new FakeOnlineService
        {
            Status = OnlineStatus.Online(
                serverVersion: "0.1.0",
                serverTime: new DateTimeOffset(2026, 6, 8, 12, 0, 0, TimeSpan.Zero)),
            Capabilities = new OnlineCapabilities
            {
                SchemaVersion = 1,
                WorldviewId = "xianwu",
                Features =
                [
                    new OnlineFeatureFlag
                    {
                        Id = "seasonal_trial",
                        DisplayName = "Seasonal Trial",
                        Enabled = true,
                    },
                ],
            },
            Manifest = new OnlineContentManifest
            {
                SchemaVersion = 1,
                ContentVersion = "2026.06.08",
                WorldviewId = "xianwu",
                Activities =
                [
                    new OnlineActivitySummary
                    {
                        Id = "trial_sword_tomb",
                        DisplayName = "Sword Tomb Trial",
                        FeatureId = "seasonal_trial",
                        WorldviewId = "xianwu",
                        StartsAt = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero),
                        EndsAt = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero),
                    },
                ],
            },
        };
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository(), onlineService: service);

        var result = await session.OnlinePlatformService.RefreshAsync();

        Assert.True(result.Status.IsOnline);
        Assert.Equal("0.1.0", session.OnlinePlatformService.Status.ServerVersion);
        Assert.True(session.OnlinePlatformService.IsFeatureEnabled("seasonal_trial"));
        var activity = Assert.Single(session.OnlinePlatformService.GetAvailableActivities("xianwu"));
        Assert.Equal("trial_sword_tomb", activity.Id);
    }

    [Fact]
    public async Task GetAvailableActivities_FiltersByOnlineStatusFeatureWorldviewAndTime()
    {
        var service = new FakeOnlineService
        {
            Status = OnlineStatus.Online(
                serverTime: new DateTimeOffset(2026, 6, 8, 12, 0, 0, TimeSpan.Zero)),
            Capabilities = new OnlineCapabilities
            {
                WorldviewId = "xianwu",
                Features =
                [
                    new OnlineFeatureFlag { Id = "enabled_feature", Enabled = true },
                    new OnlineFeatureFlag { Id = "disabled_feature", Enabled = false },
                ],
            },
            Manifest = new OnlineContentManifest
            {
                Activities =
                [
                    new OnlineActivitySummary
                    {
                        Id = "available",
                        FeatureId = "enabled_feature",
                        WorldviewId = "xianwu",
                        StartsAt = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero),
                        EndsAt = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero),
                    },
                    new OnlineActivitySummary
                    {
                        Id = "wrong_worldview",
                        FeatureId = "enabled_feature",
                        WorldviewId = "sci_fi",
                    },
                    new OnlineActivitySummary
                    {
                        Id = "disabled",
                        FeatureId = "disabled_feature",
                        WorldviewId = "xianwu",
                    },
                    new OnlineActivitySummary
                    {
                        Id = "expired",
                        FeatureId = "enabled_feature",
                        WorldviewId = "xianwu",
                        EndsAt = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero),
                    },
                ],
            },
        };
        var online = new OnlinePlatformService(service);

        await online.RefreshAsync();

        var activity = Assert.Single(online.GetAvailableActivities("xianwu"));
        Assert.Equal("available", activity.Id);
    }

    [Fact]
    public async Task ReplaceService_ClearsCachedOnlineStateAndUsesNewService()
    {
        var first = new FakeOnlineService
        {
            Status = OnlineStatus.Online(serverVersion: "old"),
            Capabilities = new OnlineCapabilities
            {
                Features = [new OnlineFeatureFlag { Id = "old_feature", Enabled = true }],
            },
            Manifest = new OnlineContentManifest
            {
                ContentVersion = "old",
                Activities =
                [
                    new OnlineActivitySummary
                    {
                        Id = "old_activity",
                        FeatureId = "old_feature",
                        WorldviewId = "xianwu",
                    },
                ],
            },
        };
        var second = new FakeOnlineService
        {
            Status = OnlineStatus.Online(serverVersion: "new"),
            Capabilities = new OnlineCapabilities
            {
                Features = [new OnlineFeatureFlag { Id = "new_feature", Enabled = true }],
            },
            Manifest = new OnlineContentManifest
            {
                ContentVersion = "new",
                Activities =
                [
                    new OnlineActivitySummary
                    {
                        Id = "new_activity",
                        FeatureId = "new_feature",
                        WorldviewId = "xianwu",
                    },
                ],
            },
        };
        var online = new OnlinePlatformService(first);

        await online.RefreshAsync();
        Assert.Equal("old", online.Status.ServerVersion);

        online.ReplaceService(second, disposeCurrent: true);

        Assert.True(first.Disposed);
        Assert.False(online.IsOnline);
        Assert.Empty(online.Activities);

        await online.RefreshAsync();

        Assert.Equal("new", online.Status.ServerVersion);
        Assert.False(online.IsFeatureEnabled("old_feature"));
        Assert.True(online.IsFeatureEnabled("new_feature"));
        var activity = Assert.Single(online.GetAvailableActivities("xianwu"));
        Assert.Equal("new_activity", activity.Id);
    }

    private sealed class FakeOnlineService : IOnlineService, IDisposable
    {
        public OnlineStatus Status { get; init; } = OnlineStatus.Offline();
        public OnlineCapabilities Capabilities { get; init; } = OnlineCapabilities.Offline;
        public OnlineContentManifest Manifest { get; init; } = OnlineContentManifest.Empty;
        public bool Disposed { get; private set; }

        public ValueTask<OnlineStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Status);

        public ValueTask<OnlineCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Capabilities);

        public ValueTask<OnlineContentManifest> GetManifestAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Manifest);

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

        public void Dispose()
        {
            Disposed = true;
        }
    }
}
