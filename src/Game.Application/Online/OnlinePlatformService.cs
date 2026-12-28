using Game.Foundation.Abstractions;

namespace Game.Application;

public sealed class OnlinePlatformService
{
    private readonly object _gate = new();
    private readonly IClock _clock;

    private IOnlineService _onlineService;
    private OnlineStatus _status = OnlineStatus.Offline();
    private OnlineCapabilities _capabilities = OnlineCapabilities.Offline;
    private OnlineContentManifest _manifest = OnlineContentManifest.Empty;
    private int _serviceVersion;

    public OnlinePlatformService(IOnlineService onlineService, IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(onlineService);
        _onlineService = onlineService;
        _clock = clock ?? SystemClock.Instance;
    }

    public OnlineStatus Status
    {
        get
        {
            lock (_gate)
            {
                return _status;
            }
        }
    }

    public OnlineCapabilities Capabilities
    {
        get
        {
            lock (_gate)
            {
                return _capabilities;
            }
        }
    }

    public OnlineContentManifest Manifest
    {
        get
        {
            lock (_gate)
            {
                return _manifest;
            }
        }
    }

    public IReadOnlyList<OnlineActivitySummary> Activities => Manifest.Activities;

    public bool IsOnline => Status.IsOnline;

    public void ReplaceService(IOnlineService onlineService, bool disposeCurrent = false)
    {
        ArgumentNullException.ThrowIfNull(onlineService);

        IOnlineService? previous;
        lock (_gate)
        {
            if (ReferenceEquals(_onlineService, onlineService))
            {
                return;
            }

            previous = _onlineService;
            _onlineService = onlineService;
            _serviceVersion++;
            _status = OnlineStatus.Offline("Online service configuration changed.");
            _capabilities = OnlineCapabilities.Offline;
            _manifest = OnlineContentManifest.Empty;
        }

        if (disposeCurrent && previous is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    public async ValueTask<OnlineRefreshResult> RefreshAsync(CancellationToken cancellationToken = default)
    {
        IOnlineService onlineService;
        int serviceVersion;
        lock (_gate)
        {
            onlineService = _onlineService;
            serviceVersion = _serviceVersion;
        }

        var status = await onlineService.GetStatusAsync(cancellationToken);
        var capabilities = await onlineService.GetCapabilitiesAsync(cancellationToken);
        var manifest = await onlineService.GetManifestAsync(cancellationToken);

        lock (_gate)
        {
            if (serviceVersion == _serviceVersion)
            {
                _status = status;
                _capabilities = capabilities;
                _manifest = manifest;
            }
        }

        return new OnlineRefreshResult(status, capabilities, manifest);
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
        var onlineService = GetOnlineService();
        return onlineService.SubmitBattleReportAsync(guestId, payload, cancellationToken);
    }

    public ValueTask<OnlineAccountSession> GetAccountSessionAsync(
        string guestId,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        var onlineService = GetOnlineService();
        return onlineService.GetAccountSessionAsync(guestId.Trim(), cancellationToken);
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

        var onlineService = GetOnlineService();
        return onlineService.GetRewardsAsync(guestId, status, cancellationToken);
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
        var onlineService = GetOnlineService();
        return onlineService.ClaimRewardAsync(guestId, rewardId, cancellationToken);
    }

    public ValueTask<IReadOnlyList<OnlineCloudSaveMetadata>> GetCloudSavesAsync(
        string guestId,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        var onlineService = GetOnlineService();
        return onlineService.GetCloudSavesAsync(guestId.Trim(), cancellationToken);
    }

    public ValueTask<OnlineCloudSaveUploadResult> UploadCloudSaveAsync(
        string guestId,
        OnlineCloudSavePayload payload,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        ArgumentNullException.ThrowIfNull(payload);
        ValidateRequiredId(payload.SlotId, nameof(payload.SlotId));
        if (string.IsNullOrWhiteSpace(payload.SaveJson))
        {
            throw new ArgumentException("Cloud save payload requires save json.", nameof(payload));
        }

        var onlineService = GetOnlineService();
        return onlineService.UploadCloudSaveAsync(guestId.Trim(), payload, cancellationToken);
    }

    public ValueTask<OnlineCloudSaveDownloadResult> DownloadCloudSaveAsync(
        string guestId,
        string slotId,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        ValidateRequiredId(slotId, nameof(slotId));
        var onlineService = GetOnlineService();
        return onlineService.DownloadCloudSaveAsync(guestId.Trim(), slotId.Trim(), cancellationToken);
    }

    public ValueTask<OnlineLeaderboardSubmitResult> SubmitLeaderboardScoreAsync(
        string guestId,
        OnlineLeaderboardScoreSubmission submission,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        ArgumentNullException.ThrowIfNull(submission);
        ValidateRequiredId(submission.BoardId, nameof(submission.BoardId));
        var onlineService = GetOnlineService();
        return onlineService.SubmitLeaderboardScoreAsync(guestId.Trim(), submission, cancellationToken);
    }

    public ValueTask<OnlineLeaderboardPage> GetLeaderboardAsync(
        string boardId,
        int limit = 50,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        ValidateRequiredId(boardId, nameof(boardId));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var onlineService = GetOnlineService();
        return onlineService.GetLeaderboardAsync(boardId.Trim(), Math.Clamp(limit, 1, 100), cursor, cancellationToken);
    }

    public ValueTask<OnlineMailbox> GetMailboxAsync(
        string guestId,
        string status = OnlineMailStatuses.Unread,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        var normalizedStatus = string.IsNullOrWhiteSpace(status)
            ? OnlineMailStatuses.Unread
            : status.Trim();
        var onlineService = GetOnlineService();
        return onlineService.GetMailboxAsync(guestId.Trim(), normalizedStatus, cancellationToken);
    }

    public ValueTask<OnlineMailActionResult> MarkMailReadAsync(
        string guestId,
        string mailId,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        ValidateRequiredId(mailId, nameof(mailId));
        var onlineService = GetOnlineService();
        return onlineService.MarkMailReadAsync(guestId.Trim(), mailId.Trim(), cancellationToken);
    }

    public ValueTask<OnlineAnnouncementFeed> GetAnnouncementsAsync(
        string worldviewId,
        CancellationToken cancellationToken = default)
    {
        ValidateRequiredId(worldviewId, nameof(worldviewId));
        var onlineService = GetOnlineService();
        return onlineService.GetAnnouncementsAsync(worldviewId.Trim(), cancellationToken);
    }

    public bool IsFeatureEnabled(string featureId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(featureId);
        var status = Status;
        var capabilities = Capabilities;
        if (!status.IsOnline)
        {
            return false;
        }

        return capabilities.Features.Any(feature =>
            feature.Enabled &&
            string.Equals(feature.Id, featureId, StringComparison.Ordinal));
    }

    public IReadOnlyList<OnlineActivitySummary> GetAvailableActivities(string worldviewId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worldviewId);
        var status = Status;
        var manifest = Manifest;
        var capabilities = Capabilities;
        if (!status.IsOnline)
        {
            return [];
        }

        var now = status.ServerTime
            ?? manifest.ServerTime
            ?? capabilities.ServerTime
            ?? _clock.UtcNow;
        return manifest.Activities
            .Where(activity => IsActivityAvailable(activity, worldviewId, now, status, capabilities))
            .OrderBy(static activity => activity.Id, StringComparer.Ordinal)
            .ToList();
    }

    public bool TryGetActivity(string activityId, out OnlineActivitySummary? activity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(activityId);
        var manifest = Manifest;
        activity = manifest.Activities.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, activityId, StringComparison.Ordinal));
        return activity is not null;
    }

    public ValueTask<IReadOnlyList<OnlineQuestOffer>> GetQuestOffersAsync(
        string guestId,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        return GetOnlineService().GetQuestOffersAsync(guestId.Trim(), cancellationToken);
    }

    public ValueTask<OnlineQuestActionResult> AcceptQuestOfferAsync(
        string guestId,
        string offerId,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        ValidateRequiredId(offerId, nameof(offerId));
        ValidateRequiredId(idempotencyKey, nameof(idempotencyKey));
        return GetOnlineService().AcceptQuestOfferAsync(
            guestId.Trim(), offerId.Trim(), idempotencyKey.Trim(), cancellationToken);
    }

    public ValueTask<OnlineQuestActionResult> SubmitQuestCompletionAsync(
        string guestId,
        string instanceId,
        IReadOnlyDictionary<string, int> progress,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        ValidateGuestId(guestId);
        ValidateRequiredId(instanceId, nameof(instanceId));
        ValidateRequiredId(idempotencyKey, nameof(idempotencyKey));
        ArgumentNullException.ThrowIfNull(progress);
        return GetOnlineService().SubmitQuestCompletionAsync(
            guestId.Trim(), instanceId.Trim(), progress, idempotencyKey.Trim(), cancellationToken);
    }

    private IOnlineService GetOnlineService()
    {
        lock (_gate)
        {
            return _onlineService;
        }
    }

    private static void ValidateGuestId(string guestId)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }
    }

    private static void ValidateRequiredId(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value must not be empty.", parameterName);
        }
    }

    private bool IsActivityAvailable(
        OnlineActivitySummary activity,
        string worldviewId,
        DateTimeOffset now,
        OnlineStatus status,
        OnlineCapabilities capabilities)
    {
        if (activity.RequiresOnline && !status.IsOnline)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(activity.WorldviewId) &&
            !string.Equals(activity.WorldviewId, worldviewId, StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(activity.FeatureId) &&
            !capabilities.Features.Any(feature =>
                feature.Enabled &&
                string.Equals(feature.Id, activity.FeatureId, StringComparison.Ordinal)))
        {
            return false;
        }

        if (activity.StartsAt is { } startsAt && now < startsAt)
        {
            return false;
        }

        if (activity.EndsAt is { } endsAt && now >= endsAt)
        {
            return false;
        }

        return true;
    }
}
