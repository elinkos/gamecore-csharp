namespace Game.Application;

public interface IOnlineService
{
    ValueTask<OnlineStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    ValueTask<OnlineCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default);

    ValueTask<OnlineContentManifest> GetManifestAsync(CancellationToken cancellationToken = default);

    ValueTask<OnlineAccountSession> GetAccountSessionAsync(
        string guestId,
        CancellationToken cancellationToken = default);

    ValueTask<OnlineBattleReportSubmissionResult> SubmitBattleReportAsync(
        string guestId,
        OnlineBattleReportPayload payload,
        CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<OnlineRewardGrant>> GetRewardsAsync(
        string guestId,
        string status = OnlineRewardStatuses.Pending,
        CancellationToken cancellationToken = default);

    ValueTask<OnlineRewardClaimResult> ClaimRewardAsync(
        string guestId,
        string rewardId,
        CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<OnlineCloudSaveMetadata>> GetCloudSavesAsync(
        string guestId,
        CancellationToken cancellationToken = default);

    ValueTask<OnlineCloudSaveUploadResult> UploadCloudSaveAsync(
        string guestId,
        OnlineCloudSavePayload payload,
        CancellationToken cancellationToken = default);

    ValueTask<OnlineCloudSaveDownloadResult> DownloadCloudSaveAsync(
        string guestId,
        string slotId,
        CancellationToken cancellationToken = default);

    ValueTask<OnlineLeaderboardSubmitResult> SubmitLeaderboardScoreAsync(
        string guestId,
        OnlineLeaderboardScoreSubmission submission,
        CancellationToken cancellationToken = default);

    ValueTask<OnlineLeaderboardPage> GetLeaderboardAsync(
        string boardId,
        int limit = 50,
        string? cursor = null,
        CancellationToken cancellationToken = default);

    ValueTask<OnlineMailbox> GetMailboxAsync(
        string guestId,
        string status = OnlineMailStatuses.Unread,
        CancellationToken cancellationToken = default);

    ValueTask<OnlineMailActionResult> MarkMailReadAsync(
        string guestId,
        string mailId,
        CancellationToken cancellationToken = default);

    ValueTask<OnlineAnnouncementFeed> GetAnnouncementsAsync(
        string worldviewId,
        CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<OnlineQuestOffer>> GetQuestOffersAsync(
        string guestId,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<IReadOnlyList<OnlineQuestOffer>>([]);

    ValueTask<OnlineQuestActionResult> AcceptQuestOfferAsync(
        string guestId,
        string offerId,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(OnlineQuestActionResult.Unavailable("Online quest service is unavailable."));

    ValueTask<OnlineQuestActionResult> SubmitQuestCompletionAsync(
        string guestId,
        string instanceId,
        IReadOnlyDictionary<string, int> progress,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(OnlineQuestActionResult.Unavailable("Online quest service is unavailable."));
}
