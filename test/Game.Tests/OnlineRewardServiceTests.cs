using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Tests;

public sealed class OnlineRewardServiceTests
{
    private const string GuestId = "guest_reward_test_0001";
    private static readonly DateTimeOffset FixedNow = new(2026, 6, 10, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ClaimPendingRewardsAsync_AppliesRewardsAndPersistsAppliedReward()
    {
        var smallPill = CreateItem("small_pill");
        var ironSword = TestContentFactory.CreateEquipment("iron_sword");
        var rewardItems = new[]
        {
            new OnlineRewardItem { Type = OnlineRewardTypes.Currency, ContentId = OnlineRewardCurrencies.Silver, Quantity = 500 },
            new OnlineRewardItem { Type = OnlineRewardTypes.Item, ContentId = "small_pill", Quantity = 2 },
            new OnlineRewardItem { Type = OnlineRewardTypes.Equipment, ContentId = "iron_sword", Quantity = 1 },
        };
        var online = new FakeOnlineService();
        online.PendingRewards.Add(CreateGrant("reward_001", rewardItems));
        online.ClaimResults["reward_001"] = OnlineRewardClaimResult.Claimed(CreateReceipt("reward_001", rewardItems));
        var session = CreateSession(
            online,
            TestContentFactory.CreateRepository(items: [smallPill], equipment: [ironSword]));
        var publishedEvents = new List<ISessionEvent>();
        using var subscription = session.Events.SubscribeAll(publishedEvents.Add);

        var result = await new OnlineRewardService(session, () => FixedNow).ClaimPendingRewardsAsync();

        Assert.Equal(1, result.ClaimedCount);
        Assert.Equal(1, result.AppliedCount);
        Assert.Equal(0, result.SkippedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(500, session.State.Currency.Silver);
        Assert.Equal(2, GetStack(session, "small_pill").Quantity);
        Assert.Equal(1, GetStack(session, "iron_sword").Quantity);
        Assert.True(session.State.OnlineRewards.HasApplied("reward_001"));
        Assert.Equal(FixedNow, Assert.Single(session.State.OnlineRewards.AppliedRewards).AppliedAtUtc);
        Assert.Contains(publishedEvents, static sessionEvent => sessionEvent is CurrencyChangedEvent);
        Assert.Contains(publishedEvents, static sessionEvent => sessionEvent is OnlineRewardClaimedEvent { RewardId: "reward_001", ActivityId: "trial_sword_tomb", RewardItemCount: 3 });
        Assert.Contains(publishedEvents, static sessionEvent => sessionEvent is ToastRequestedEvent { Message: "在线奖励已领取。" });

        var saveGame = session.SaveGameService.CreateSave();
        session.SaveGameService.LoadSave(saveGame);

        Assert.Equal(SaveGame.CurrentVersion, saveGame.Version);
        Assert.True(session.State.OnlineRewards.HasApplied("reward_001"));
        Assert.Equal(FixedNow, Assert.Single(session.State.OnlineRewards.AppliedRewards).AppliedAtUtc);
    }

    [Fact]
    public async Task ClaimAndApplyAsync_SkipsAlreadyAppliedLocalReward()
    {
        var rewardItems = new[]
        {
            new OnlineRewardItem { Type = OnlineRewardTypes.Currency, ContentId = OnlineRewardCurrencies.Silver, Quantity = 500 },
        };
        var online = new FakeOnlineService();
        online.ClaimResults["reward_001"] = OnlineRewardClaimResult.Claimed(CreateReceipt("reward_001", rewardItems, duplicate: true));
        var session = CreateSession(online, TestContentFactory.CreateRepository());
        session.State.OnlineRewards.MarkApplied("reward_001", FixedNow.AddMinutes(-5));

        var result = await new OnlineRewardService(session, () => FixedNow).ClaimAndApplyAsync("reward_001");

        Assert.Equal(1, result.ClaimedCount);
        Assert.Equal(0, result.AppliedCount);
        Assert.Equal(1, result.SkippedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(0, session.State.Currency.Silver);
        Assert.Single(session.State.OnlineRewards.AppliedRewards);
        Assert.Equal(["reward_001"], online.ClaimedRewardIds);
    }

    [Fact]
    public async Task ClaimAndApplyAsync_DoesNotMarkAppliedWhenLocalContentIsMissing()
    {
        var rewardItems = new[]
        {
            new OnlineRewardItem { Type = OnlineRewardTypes.Item, ContentId = "missing_item", Quantity = 1 },
        };
        var online = new FakeOnlineService();
        online.ClaimResults["reward_001"] = OnlineRewardClaimResult.Claimed(CreateReceipt("reward_001", rewardItems));
        var session = CreateSession(online, TestContentFactory.CreateRepository());

        var result = await new OnlineRewardService(session, () => FixedNow).ClaimAndApplyAsync("reward_001");

        Assert.Equal(1, result.ClaimedCount);
        Assert.Equal(0, result.AppliedCount);
        Assert.Equal(0, result.SkippedCount);
        Assert.Equal(1, result.FailedCount);
        Assert.Empty(session.State.Inventory.Entries);
        Assert.False(session.State.OnlineRewards.HasApplied("reward_001"));
        Assert.Contains(result.Messages, message => message.Contains("missing_item", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetPendingRewardsAsync_UsesGuestIdentityAndPendingStatus()
    {
        var online = new FakeOnlineService();
        online.PendingRewards.Add(CreateGrant("reward_001", []));
        var session = CreateSession(online, TestContentFactory.CreateRepository());

        var rewards = await new OnlineRewardService(session, () => FixedNow).GetPendingRewardsAsync();

        Assert.Single(rewards);
        Assert.Equal([GuestId], online.RewardGuestIds);
        Assert.Equal([OnlineRewardStatuses.Pending], online.RewardStatuses);
    }

    private static GameSession CreateSession(
        IOnlineService onlineService,
        Game.Foundation.Abstractions.IContentRepository repository)
    {
        var state = new GameState();
        state.Adventure.SetWorldviewId("xianwu");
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
                FixedNow));
    }

    private static NormalItemDefinition CreateItem(string id) =>
        new()
        {
            Id = id,
            Name = id,
            Type = ItemType.Consumable,
            CanDrop = true,
        };

    private static StackInventoryEntry GetStack(GameSession session, string itemId) =>
        Assert.IsType<StackInventoryEntry>(
            session.State.Inventory.Entries.Single(entry => entry.Definition.Id == itemId));

    private static OnlineRewardGrant CreateGrant(
        string rewardId,
        IReadOnlyList<OnlineRewardItem> rewards) =>
        new()
        {
            RewardId = rewardId,
            GuestId = GuestId,
            IdempotencyKey = $"xianwu:activity:trial_sword_tomb:battle:{rewardId}",
            RunId = "battle_run_00000001",
            BattleId = "battle_gate",
            ActivityId = "trial_sword_tomb",
            WorldviewId = "xianwu",
            Outcome = "win",
            Status = OnlineRewardStatuses.Pending,
            Rewards = rewards,
            CreatedAt = FixedNow,
        };

    private static OnlineRewardClaimReceipt CreateReceipt(
        string rewardId,
        IReadOnlyList<OnlineRewardItem> rewards,
        bool duplicate = false) =>
        new()
        {
            RewardId = rewardId,
            GuestId = GuestId,
            IdempotencyKey = $"xianwu:activity:trial_sword_tomb:battle:{rewardId}",
            RunId = "battle_run_00000001",
            BattleId = "battle_gate",
            ActivityId = "trial_sword_tomb",
            WorldviewId = "xianwu",
            Outcome = "win",
            Rewards = rewards,
            ClaimedAt = FixedNow,
            Duplicate = duplicate,
        };

    private sealed class FakeOnlineService : IOnlineService
    {
        public List<OnlineRewardGrant> PendingRewards { get; } = [];

        public Dictionary<string, OnlineRewardClaimResult> ClaimResults { get; } = new(StringComparer.Ordinal);

        public List<string> RewardGuestIds { get; } = [];

        public List<string> RewardStatuses { get; } = [];

        public List<string> ClaimedRewardIds { get; } = [];

        public ValueTask<OnlineStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineStatus.Online());

        public ValueTask<OnlineCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new OnlineCapabilities { WorldviewId = "xianwu" });

        public ValueTask<OnlineContentManifest> GetManifestAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new OnlineContentManifest { WorldviewId = "xianwu" });

        public ValueTask<OnlineBattleReportSubmissionResult> SubmitBattleReportAsync(
            string guestId,
            OnlineBattleReportPayload payload,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(OnlineBattleReportSubmissionResult.Unavailable("Not configured."));

        public ValueTask<IReadOnlyList<OnlineRewardGrant>> GetRewardsAsync(
            string guestId,
            string status = OnlineRewardStatuses.Pending,
            CancellationToken cancellationToken = default)
        {
            RewardGuestIds.Add(guestId);
            RewardStatuses.Add(status);
            return ValueTask.FromResult<IReadOnlyList<OnlineRewardGrant>>(
                PendingRewards.Where(reward => reward.Status == status).ToArray());
        }

        public ValueTask<OnlineRewardClaimResult> ClaimRewardAsync(
            string guestId,
            string rewardId,
            CancellationToken cancellationToken = default)
        {
            ClaimedRewardIds.Add(rewardId);
            return ValueTask.FromResult(ClaimResults.TryGetValue(rewardId, out var result)
                ? result
                : OnlineRewardClaimResult.Unavailable("Not configured."));
        }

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
