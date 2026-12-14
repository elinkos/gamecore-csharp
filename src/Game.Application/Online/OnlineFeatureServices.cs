using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Game.Core.Persistence;
using Game.Core.Serialization;

namespace Game.Application;

public sealed class OnlineAccountService
{
    private readonly GameSession _session;

    public OnlineAccountService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public ValueTask<OnlineAccountSession> GetSessionAsync(CancellationToken cancellationToken = default) =>
        _session.OnlinePlatformService.GetAccountSessionAsync(
            _session.OnlineIdentity.GuestId,
            cancellationToken);
}

public sealed record OnlineCloudSaveLoadResult(
    bool Success,
    string Status,
    string Message,
    OnlineCloudSaveMetadata? Metadata)
{
    public static OnlineCloudSaveLoadResult Loaded(OnlineCloudSaveMetadata? metadata) =>
        new(true, OnlineCloudSaveStatuses.Downloaded, "Cloud save loaded.", metadata);

    /// <summary>云端与本地进度不一致，未装载、未改动本地状态；须由宿主显式确认后再覆盖。</summary>
    public static OnlineCloudSaveLoadResult Conflict(OnlineCloudSaveMetadata? metadata) =>
        new(
            false,
            OnlineCloudSaveStatuses.Conflict,
            "Cloud save differs from local progress; local state was left unchanged.",
            metadata);

    public static OnlineCloudSaveLoadResult Failed(string status, string message, OnlineCloudSaveMetadata? metadata = null) =>
        new(
            false,
            string.IsNullOrWhiteSpace(status) ? OnlineCloudSaveStatuses.Unavailable : status.Trim(),
            string.IsNullOrWhiteSpace(message) ? "Cloud save could not be loaded." : message.Trim(),
            metadata);
}

public sealed class OnlineCloudSaveService
{
    private readonly GameSession _session;
    private readonly Func<DateTimeOffset> _clock;

    public OnlineCloudSaveService(
        GameSession session,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _clock = clock ?? (() => _session.Clock.UtcNow);
    }

    public ValueTask<IReadOnlyList<OnlineCloudSaveMetadata>> ListAsync(
        CancellationToken cancellationToken = default) =>
        _session.OnlinePlatformService.GetCloudSavesAsync(
            _session.OnlineIdentity.GuestId,
            cancellationToken);

    public async ValueTask<OnlineCloudSaveUploadResult> UploadCurrentSaveAsync(
        string slotId,
        string? displayName = null,
        long baseRevision = 0,
        CancellationToken cancellationToken = default)
    {
        ValidateId(slotId, nameof(slotId));
        ArgumentOutOfRangeException.ThrowIfNegative(baseRevision);

        var save = _session.SaveGameService.CreateSave();
        var saveJson = JsonSerializer.Serialize(save, GameCoreJsonContext.PortableDefault.SaveGame);
        var payload = new OnlineCloudSavePayload
        {
            SlotId = slotId.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? slotId.Trim() : displayName.Trim(),
            WorldviewId = ResolveWorldviewId(),
            SaveVersion = save.Version,
            BaseRevision = baseRevision,
            ContentHash = ComputeContentHash(saveJson),
            SaveJson = saveJson,
            ClientTime = _clock(),
        };

        return await _session.OnlinePlatformService.UploadCloudSaveAsync(
            _session.OnlineIdentity.GuestId,
            payload,
            cancellationToken);
    }

    public ValueTask<OnlineCloudSaveDownloadResult> DownloadAsync(
        string slotId,
        CancellationToken cancellationToken = default)
    {
        ValidateId(slotId, nameof(slotId));
        return _session.OnlinePlatformService.DownloadCloudSaveAsync(
            _session.OnlineIdentity.GuestId,
            slotId.Trim(),
            cancellationToken);
    }

    /// <summary>
    /// 下载云端存档并装载。默认不静默覆盖本地进度：云端内容与当前本地存档不一致时返回
    /// <see cref="OnlineCloudSaveStatuses.Conflict"/> 且不修改本地状态；宿主确认以云端为准后
    /// 才传入 <paramref name="overwriteLocalProgress"/> = true 重试。
    /// </summary>
    public async ValueTask<OnlineCloudSaveLoadResult> DownloadAndLoadAsync(
        string slotId,
        bool overwriteLocalProgress = false,
        CancellationToken cancellationToken = default)
    {
        var result = await DownloadAsync(slotId, cancellationToken);
        if (!result.Success)
        {
            return OnlineCloudSaveLoadResult.Failed(result.Status, result.Message, result.Metadata);
        }

        if (string.IsNullOrWhiteSpace(result.SaveJson))
        {
            return OnlineCloudSaveLoadResult.Failed(
                OnlineCloudSaveStatuses.Rejected,
                "Cloud save response did not include save json.",
                result.Metadata);
        }

        try
        {
            var save = JsonSerializer.Deserialize(result.SaveJson, GameCoreJsonContext.PortableDefault.SaveGame)
                ?? throw new InvalidOperationException("Cloud save json was empty.");

            // 两侧都经同一序列化路径归一化后比较内容哈希，不信任服务端回传的元数据哈希。
            var cloudHash = ComputeContentHash(JsonSerializer.Serialize(save, GameCoreJsonContext.PortableDefault.SaveGame));
            var localHash = ComputeContentHash(
                JsonSerializer.Serialize(_session.SaveGameService.CreateSave(), GameCoreJsonContext.PortableDefault.SaveGame));

            if (!overwriteLocalProgress
                && !string.Equals(cloudHash, localHash, StringComparison.Ordinal))
            {
                return OnlineCloudSaveLoadResult.Conflict(result.Metadata);
            }

            _session.SaveGameService.LoadSave(save);
            return OnlineCloudSaveLoadResult.Loaded(result.Metadata);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        {
            return OnlineCloudSaveLoadResult.Failed(
                OnlineCloudSaveStatuses.Rejected,
                $"Cloud save payload is invalid: {exception.Message}",
                result.Metadata);
        }
    }

    private string ResolveWorldviewId() =>
        string.IsNullOrWhiteSpace(_session.State.Adventure.WorldviewId)
            ? _session.WorldviewService.ActiveWorldviewId
            : _session.State.Adventure.WorldviewId;

    private static string ComputeContentHash(string saveJson)
    {
        var bytes = Encoding.UTF8.GetBytes(saveJson);
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    private static void ValidateId(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value must not be empty.", parameterName);
        }
    }
}

public sealed class OnlineLeaderboardService
{
    private readonly GameSession _session;

    public OnlineLeaderboardService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public ValueTask<OnlineLeaderboardSubmitResult> SubmitScoreAsync(
        string boardId,
        long score,
        string? displayName = null,
        string? runId = null,
        IReadOnlyDictionary<string, string>? metadata = null,
        CancellationToken cancellationToken = default)
    {
        ValidateId(boardId, nameof(boardId));
        var submission = new OnlineLeaderboardScoreSubmission
        {
            BoardId = boardId.Trim(),
            WorldviewId = ResolveWorldviewId(),
            Score = score,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? _session.OnlineIdentity.GuestId : displayName.Trim(),
            RunId = string.IsNullOrWhiteSpace(runId) ? string.Empty : runId.Trim(),
            Metadata = metadata is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : metadata
                    .Where(static pair => !string.IsNullOrWhiteSpace(pair.Key))
                    .ToDictionary(static pair => pair.Key.Trim(), static pair => pair.Value, StringComparer.Ordinal),
        };

        return _session.OnlinePlatformService.SubmitLeaderboardScoreAsync(
            _session.OnlineIdentity.GuestId,
            submission,
            cancellationToken);
    }

    public ValueTask<OnlineLeaderboardPage> GetLeaderboardAsync(
        string boardId,
        int limit = 50,
        string? cursor = null,
        CancellationToken cancellationToken = default) =>
        _session.OnlinePlatformService.GetLeaderboardAsync(
            boardId,
            limit,
            cursor,
            cancellationToken);

    private string ResolveWorldviewId() =>
        string.IsNullOrWhiteSpace(_session.State.Adventure.WorldviewId)
            ? _session.WorldviewService.ActiveWorldviewId
            : _session.State.Adventure.WorldviewId;

    private static void ValidateId(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value must not be empty.", parameterName);
        }
    }
}

public sealed class OnlineMailboxService
{
    private readonly GameSession _session;

    public OnlineMailboxService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public ValueTask<OnlineMailbox> GetMailboxAsync(
        string status = OnlineMailStatuses.Unread,
        CancellationToken cancellationToken = default) =>
        _session.OnlinePlatformService.GetMailboxAsync(
            _session.OnlineIdentity.GuestId,
            status,
            cancellationToken);

    public ValueTask<OnlineMailActionResult> MarkReadAsync(
        string mailId,
        CancellationToken cancellationToken = default) =>
        _session.OnlinePlatformService.MarkMailReadAsync(
            _session.OnlineIdentity.GuestId,
            mailId,
            cancellationToken);
}

public sealed class OnlineAnnouncementService
{
    private readonly GameSession _session;

    public OnlineAnnouncementService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public ValueTask<OnlineAnnouncementFeed> GetFeedAsync(CancellationToken cancellationToken = default) =>
        _session.OnlinePlatformService.GetAnnouncementsAsync(
            _session.WorldviewService.ActiveWorldviewId,
            cancellationToken);
}
