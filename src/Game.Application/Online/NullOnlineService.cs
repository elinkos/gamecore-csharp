namespace Game.Application;

public sealed class NullOnlineService : IOnlineService
{
    public static NullOnlineService Instance { get; } = new();

    private NullOnlineService()
    {
    }

    public ValueTask<OnlineStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(OnlineStatus.Offline());

    public ValueTask<OnlineCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(OnlineCapabilities.Offline);

    public ValueTask<OnlineContentManifest> GetManifestAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(OnlineContentManifest.Empty);

    public ValueTask<OnlineAccountSession> GetAccountSessionAsync(
        string guestId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        return ValueTask.FromResult(OnlineAccountSession.Offline(guestId));
    }

    public ValueTask<OnlineBattleReportSubmissionResult> SubmitBattleReportAsync(
        string guestId,
        OnlineBattleReportPayload payload,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        ArgumentNullException.ThrowIfNull(payload);
        return ValueTask.FromResult(OnlineBattleReportSubmissionResult.Unavailable("Online service is offline."));
    }

    public ValueTask<IReadOnlyList<OnlineRewardGrant>> GetRewardsAsync(
        string guestId,
        string status = OnlineRewardStatuses.Pending,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        return ValueTask.FromResult<IReadOnlyList<OnlineRewardGrant>>([]);
    }

    public ValueTask<OnlineRewardClaimResult> ClaimRewardAsync(
        string guestId,
        string rewardId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(rewardId);
        return ValueTask.FromResult(OnlineRewardClaimResult.Unavailable("Online service is offline."));
    }

    public ValueTask<IReadOnlyList<OnlineCloudSaveMetadata>> GetCloudSavesAsync(
        string guestId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        return ValueTask.FromResult<IReadOnlyList<OnlineCloudSaveMetadata>>([]);
    }

    public ValueTask<OnlineCloudSaveUploadResult> UploadCloudSaveAsync(
        string guestId,
        OnlineCloudSavePayload payload,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        ArgumentNullException.ThrowIfNull(payload);
        return ValueTask.FromResult(OnlineCloudSaveUploadResult.Unavailable("Online service is offline."));
    }

    public ValueTask<OnlineCloudSaveDownloadResult> DownloadCloudSaveAsync(
        string guestId,
        string slotId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(slotId);
        return ValueTask.FromResult(OnlineCloudSaveDownloadResult.Unavailable("Online service is offline."));
    }

    public ValueTask<OnlineLeaderboardSubmitResult> SubmitLeaderboardScoreAsync(
        string guestId,
        OnlineLeaderboardScoreSubmission submission,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        ArgumentNullException.ThrowIfNull(submission);
        return ValueTask.FromResult(OnlineLeaderboardSubmitResult.Unavailable("Online service is offline."));
    }

    public ValueTask<OnlineLeaderboardPage> GetLeaderboardAsync(
        string boardId,
        int limit = 50,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(boardId);
        return ValueTask.FromResult(OnlineLeaderboardPage.Empty(boardId));
    }

    public ValueTask<OnlineMailbox> GetMailboxAsync(
        string guestId,
        string status = OnlineMailStatuses.Unread,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        return ValueTask.FromResult(OnlineMailbox.Empty);
    }

    public ValueTask<OnlineMailActionResult> MarkMailReadAsync(
        string guestId,
        string mailId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(mailId);
        return ValueTask.FromResult(OnlineMailActionResult.Unavailable("Online service is offline."));
    }

    public ValueTask<OnlineAnnouncementFeed> GetAnnouncementsAsync(
        string worldviewId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worldviewId);
        return ValueTask.FromResult(OnlineAnnouncementFeed.Empty(worldviewId));
    }
}
