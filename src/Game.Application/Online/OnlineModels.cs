namespace Game.Application;

public enum OnlineConnectionState
{
    Offline,
    Online,
    Degraded,
}

public sealed record OnlineStatus
{
    public OnlineConnectionState State { get; set; } = OnlineConnectionState.Offline;
    public string Message { get; set; } = "Offline mode.";
    public string ServerVersion { get; set; } = string.Empty;
    public DateTimeOffset? ServerTime { get; set; }

    public bool IsOnline => State is OnlineConnectionState.Online or OnlineConnectionState.Degraded;

    public static OnlineStatus Offline(string message = "Offline mode.") =>
        new()
        {
            State = OnlineConnectionState.Offline,
            Message = message,
        };

    public static OnlineStatus Online(
        string message = "Online.",
        string serverVersion = "",
        DateTimeOffset? serverTime = null) =>
        new()
        {
            State = OnlineConnectionState.Online,
            Message = message,
            ServerVersion = serverVersion,
            ServerTime = serverTime,
        };
}

public sealed record OnlineFeatureFlag
{
    public required string Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public bool RequiresOnline { get; set; } = true;
}

public sealed record OnlineCapabilities
{
    public int SchemaVersion { get; set; } = 1;
    public string WorldviewId { get; set; } = string.Empty;
    public DateTimeOffset? ServerTime { get; set; }
    public IReadOnlyList<OnlineFeatureFlag> Features { get; set; } = [];

    public static OnlineCapabilities Offline { get; } =
        new()
        {
            SchemaVersion = 1,
            WorldviewId = string.Empty,
            Features = [],
        };
}

public sealed record OnlineRewardSummary
{
    public required string Type { get; set; }
    public required string ContentId { get; set; }
    public int Quantity { get; set; } = 1;
    public IReadOnlyList<string> Outcomes { get; set; } = [];
}

public static class OnlineRewardStatuses
{
    public const string Pending = "pending";
    public const string Claimed = "claimed";
}

public static class OnlineRewardTypes
{
    public const string Currency = "currency";
    public const string Item = "item";
    public const string Equipment = "equipment";
}

public static class OnlineRewardCurrencies
{
    public const string Silver = "silver";
    public const string Gold = "gold";
}

public sealed record OnlineRewardItem
{
    public required string Type { get; set; }
    public required string ContentId { get; set; }
    public int Quantity { get; set; } = 1;
}

public sealed record OnlineRewardGrant
{
    public required string RewardId { get; set; }
    public required string GuestId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string RunId { get; set; }
    public required string BattleId { get; set; }
    public string? EncounterId { get; set; }
    public required string ActivityId { get; set; }
    public required string WorldviewId { get; set; }
    public required string Outcome { get; set; }
    public string Status { get; set; } = OnlineRewardStatuses.Pending;
    public IReadOnlyList<OnlineRewardItem> Rewards { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ClaimedAt { get; set; }
}

public sealed record OnlineRewardsResponse
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset ServerTime { get; set; }
    public IReadOnlyList<OnlineRewardGrant> Rewards { get; set; } = [];
}

public sealed record OnlineRewardClaimReceipt
{
    public int SchemaVersion { get; set; } = 1;
    public required string RewardId { get; set; }
    public required string GuestId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string RunId { get; set; }
    public required string BattleId { get; set; }
    public string? EncounterId { get; set; }
    public required string ActivityId { get; set; }
    public required string WorldviewId { get; set; }
    public required string Outcome { get; set; }
    public IReadOnlyList<OnlineRewardItem> Rewards { get; set; } = [];
    public DateTimeOffset ClaimedAt { get; set; }
    public bool Duplicate { get; set; }
}

public static class OnlineRewardClaimStatuses
{
    public const string Claimed = "claimed";
    public const string Unavailable = "unavailable";
    public const string Rejected = "rejected";
}

public sealed record OnlineRewardClaimResult
{
    public bool Success { get; set; }
    public string Status { get; set; } = OnlineRewardClaimStatuses.Unavailable;
    public string? ErrorCode { get; set; }
    public string Message { get; set; } = string.Empty;
    public OnlineRewardClaimReceipt? Receipt { get; set; }

    public bool IsRejected => Status == OnlineRewardClaimStatuses.Rejected;
    public bool IsRetryableFailure => !Success && !IsRejected;

    public static OnlineRewardClaimResult Claimed(OnlineRewardClaimReceipt receipt) =>
        new()
        {
            Success = true,
            Status = OnlineRewardClaimStatuses.Claimed,
            Message = receipt.Duplicate ? "Online reward was already claimed." : "Online reward claimed.",
            Receipt = receipt,
        };

    public static OnlineRewardClaimResult Unavailable(string message) =>
        new()
        {
            Success = false,
            Status = OnlineRewardClaimStatuses.Unavailable,
            Message = string.IsNullOrWhiteSpace(message) ? "Online reward claim failed." : message.Trim(),
        };

    public static OnlineRewardClaimResult Rejected(string errorCode, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        return new OnlineRewardClaimResult
        {
            Success = false,
            Status = OnlineRewardClaimStatuses.Rejected,
            ErrorCode = errorCode.Trim(),
            Message = string.IsNullOrWhiteSpace(message) ? "Online reward claim was rejected." : message.Trim(),
        };
    }
}

public sealed record OnlineActivitySummary
{
    public required string Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string FeatureId { get; set; } = string.Empty;
    public string WorldviewId { get; set; } = string.Empty;
    public bool RequiresOnline { get; set; } = true;
    public DateTimeOffset? StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public IReadOnlyList<string> Tags { get; set; } = [];
    public Dictionary<string, string> Parameters { get; set; } = new(StringComparer.Ordinal);
    public IReadOnlyList<OnlineRewardSummary> Rewards { get; set; } = [];
}

public sealed record OnlineContentManifest
{
    public int SchemaVersion { get; set; } = 1;
    public string ContentVersion { get; set; } = "offline";
    public string MinClientVersion { get; set; } = string.Empty;
    public string WorldviewId { get; set; } = string.Empty;
    public DateTimeOffset? ServerTime { get; set; }
    public IReadOnlyList<OnlineFeatureFlag> Features { get; set; } = [];
    public IReadOnlyList<OnlineActivitySummary> Activities { get; set; } = [];

    public static OnlineContentManifest Empty { get; } =
        new()
        {
            SchemaVersion = 1,
            ContentVersion = "offline",
            WorldviewId = string.Empty,
            Features = [],
            Activities = [],
        };
}

public sealed record OnlineRefreshResult(
    OnlineStatus Status,
    OnlineCapabilities Capabilities,
    OnlineContentManifest Manifest);

public static class OnlineQuestStatuses
{
    public const string Offered = "offered";
    public const string Accepted = "accepted";
    public const string Completed = "completed";
    public const string Claimed = "claimed";
    public const string Expired = "expired";
    public const string Rejected = "rejected";
}

public sealed record OnlineQuestObjectiveSnapshot
{
    public required string Id { get; set; }
    public required string Type { get; set; }
    public required string TargetId { get; set; }
    public int RequiredCount { get; set; } = 1;
    public string Description { get; set; } = string.Empty;
}

public sealed record OnlineQuestRewardSnapshot
{
    public int Experience { get; set; }
    public int Silver { get; set; }
    public IReadOnlyList<OnlineRewardItem> Items { get; set; } = [];
}

public sealed record OnlineQuestOffer
{
    public int SchemaVersion { get; set; } = 1;
    public required string OfferId { get; set; }
    public required string QuestTemplateId { get; set; }
    public required string WorldviewId { get; set; }
    public string ContentVersion { get; set; } = string.Empty;
    public string Status { get; set; } = OnlineQuestStatuses.Offered;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public IReadOnlyList<OnlineQuestObjectiveSnapshot> Objectives { get; set; } = [];
    public OnlineQuestRewardSnapshot Reward { get; set; } = new();
    public string Signature { get; set; } = string.Empty;
}

public sealed record OnlineQuestActionResult
{
    public bool Success { get; set; }
    public string Status { get; set; } = OnlineQuestStatuses.Rejected;
    public string Message { get; set; } = string.Empty;
    public OnlineQuestOffer? Offer { get; set; }
    public string? ServerInstanceId { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? RewardId { get; set; }

    public static OnlineQuestActionResult Unavailable(string message) => new()
    {
        Status = "unavailable",
        Message = message,
    };
}

public static class OnlineFeatureIds
{
    public const string AccountSession = "account_session";
    public const string BattleReports = "battle_reports";
    public const string Rewards = "rewards";
    public const string CloudSaves = "cloud_saves";
    public const string Leaderboards = "leaderboards";
    public const string Mailbox = "mailbox";
    public const string Announcements = "announcements";
}

public sealed record OnlineAccountSession
{
    public int SchemaVersion { get; set; } = 1;
    public string GuestId { get; set; } = string.Empty;
    public string AccountId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public bool IsGuest { get; set; } = true;
    // 纯数据：不得在属性初始化器里读时钟；时间由创建它的服务用注入的 IClock 显式赋值。
    public DateTimeOffset ServerTime { get; set; } = default;
    public IReadOnlyList<string> Roles { get; set; } = [];

    public static OnlineAccountSession Offline(string guestId, DateTimeOffset serverTime = default) =>
        new()
        {
            GuestId = string.IsNullOrWhiteSpace(guestId) ? string.Empty : guestId.Trim(),
            AccountId = string.IsNullOrWhiteSpace(guestId) ? string.Empty : guestId.Trim(),
            DisplayName = "Offline Guest",
            IsGuest = true,
            ServerTime = serverTime,
            Roles = ["offline"],
        };
}

public static class OnlineCloudSaveStatuses
{
    public const string Uploaded = "uploaded";
    public const string Downloaded = "downloaded";
    public const string Unavailable = "unavailable";
    public const string Conflict = "conflict";
    public const string Rejected = "rejected";
    public const string NotFound = "not_found";
}

public sealed record OnlineCloudSaveMetadata
{
    public int SchemaVersion { get; set; } = 1;
    public string SlotId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string WorldviewId { get; set; } = string.Empty;
    public int SaveVersion { get; set; }
    public long Revision { get; set; }
    public string ContentHash { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed record OnlineCloudSavePayload
{
    public int SchemaVersion { get; set; } = 1;
    public string SlotId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string WorldviewId { get; set; } = string.Empty;
    public int SaveVersion { get; set; }
    public long BaseRevision { get; set; }
    public string ContentHash { get; set; } = string.Empty;
    public string SaveJson { get; set; } = string.Empty;
    // 纯数据：ClientTime 由创建它的服务（OnlineCloudSaveService）用注入时钟显式赋值。
    public DateTimeOffset ClientTime { get; set; } = default;
}

public sealed record OnlineCloudSaveUploadResult
{
    public bool Success { get; set; }
    public string Status { get; set; } = OnlineCloudSaveStatuses.Unavailable;
    public string Message { get; set; } = string.Empty;
    public OnlineCloudSaveMetadata? Metadata { get; set; }

    public static OnlineCloudSaveUploadResult Uploaded(OnlineCloudSaveMetadata metadata) =>
        new()
        {
            Success = true,
            Status = OnlineCloudSaveStatuses.Uploaded,
            Message = "Cloud save uploaded.",
            Metadata = metadata,
        };

    public static OnlineCloudSaveUploadResult Unavailable(string message) =>
        new()
        {
            Success = false,
            Status = OnlineCloudSaveStatuses.Unavailable,
            Message = string.IsNullOrWhiteSpace(message) ? "Cloud save upload failed." : message.Trim(),
        };
}

public sealed record OnlineCloudSaveDownloadResult
{
    public bool Success { get; set; }
    public string Status { get; set; } = OnlineCloudSaveStatuses.Unavailable;
    public string Message { get; set; } = string.Empty;
    public OnlineCloudSaveMetadata? Metadata { get; set; }
    public string SaveJson { get; set; } = string.Empty;

    public static OnlineCloudSaveDownloadResult Downloaded(
        OnlineCloudSaveMetadata metadata,
        string saveJson) =>
        new()
        {
            Success = true,
            Status = OnlineCloudSaveStatuses.Downloaded,
            Message = "Cloud save downloaded.",
            Metadata = metadata,
            SaveJson = saveJson,
        };

    public static OnlineCloudSaveDownloadResult Unavailable(string message) =>
        new()
        {
            Success = false,
            Status = OnlineCloudSaveStatuses.Unavailable,
            Message = string.IsNullOrWhiteSpace(message) ? "Cloud save download failed." : message.Trim(),
        };
}

public static class OnlineLeaderboardSubmitStatuses
{
    public const string Submitted = "submitted";
    public const string Unavailable = "unavailable";
    public const string Rejected = "rejected";
}

public sealed record OnlineLeaderboardScoreSubmission
{
    public int SchemaVersion { get; set; } = 1;
    public string BoardId { get; set; } = string.Empty;
    public string WorldviewId { get; set; } = string.Empty;
    public long Score { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string RunId { get; set; } = string.Empty;
    public Dictionary<string, string> Metadata { get; set; } = new(StringComparer.Ordinal);
    // 纯数据：ClientTime 由创建它的服务用注入时钟显式赋值。
    public DateTimeOffset ClientTime { get; set; } = default;
}

public sealed record OnlineLeaderboardEntry
{
    public int Rank { get; set; }
    public string GuestId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public long Score { get; set; }
    public string WorldviewId { get; set; } = string.Empty;
    public DateTimeOffset SubmittedAt { get; set; }
    public Dictionary<string, string> Metadata { get; set; } = new(StringComparer.Ordinal);
}

public sealed record OnlineLeaderboardSubmitResult
{
    public bool Success { get; set; }
    public string Status { get; set; } = OnlineLeaderboardSubmitStatuses.Unavailable;
    public string Message { get; set; } = string.Empty;
    public OnlineLeaderboardEntry? Entry { get; set; }

    public static OnlineLeaderboardSubmitResult Submitted(OnlineLeaderboardEntry entry) =>
        new()
        {
            Success = true,
            Status = OnlineLeaderboardSubmitStatuses.Submitted,
            Message = "Leaderboard score submitted.",
            Entry = entry,
        };

    public static OnlineLeaderboardSubmitResult Unavailable(string message) =>
        new()
        {
            Success = false,
            Status = OnlineLeaderboardSubmitStatuses.Unavailable,
            Message = string.IsNullOrWhiteSpace(message) ? "Leaderboard submission failed." : message.Trim(),
        };
}

public sealed record OnlineLeaderboardPage
{
    public int SchemaVersion { get; set; } = 1;
    public string BoardId { get; set; } = string.Empty;
    // 纯数据：ServerTime 由 OnlineLeaderboardPage.Empty(...) 的调用方用注入时钟显式赋值。
    public DateTimeOffset ServerTime { get; set; } = default;
    public IReadOnlyList<OnlineLeaderboardEntry> Entries { get; set; } = [];
    public string? Cursor { get; set; }
    public string? NextCursor { get; set; }
    public bool HasMore { get; set; }

    public static OnlineLeaderboardPage Empty(string boardId = "", DateTimeOffset serverTime = default) =>
        new()
        {
            BoardId = string.IsNullOrWhiteSpace(boardId) ? string.Empty : boardId.Trim(),
            ServerTime = serverTime,
            Entries = [],
        };
}

public static class OnlineMailStatuses
{
    public const string All = "all";
    public const string Unread = "unread";
    public const string Read = "read";
}

public static class OnlineMailActionStatuses
{
    public const string Completed = "completed";
    public const string Unavailable = "unavailable";
    public const string Rejected = "rejected";
}

public sealed record OnlineMailMessage
{
    public int SchemaVersion { get; set; } = 1;
    public string MailId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string Sender { get; set; } = string.Empty;
    public string Status { get; set; } = OnlineMailStatuses.Unread;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public IReadOnlyList<OnlineRewardItem> Rewards { get; set; } = [];
    public Dictionary<string, string> Metadata { get; set; } = new(StringComparer.Ordinal);
}

public sealed record OnlineMailbox
{
    public int SchemaVersion { get; set; } = 1;
    // 纯数据：ServerTime 由服务用注入时钟显式赋值（空邮箱用 EmptyAt/Empty，离线为零值）。
    public DateTimeOffset ServerTime { get; set; } = default;
    public IReadOnlyList<OnlineMailMessage> Messages { get; set; } = [];

    public static OnlineMailbox Empty { get; } =
        new()
        {
            Messages = [],
        };

    public static OnlineMailbox EmptyAt(DateTimeOffset serverTime) =>
        new()
        {
            ServerTime = serverTime,
            Messages = [],
        };
}

public sealed record OnlineMailActionResult
{
    public bool Success { get; set; }
    public string Status { get; set; } = OnlineMailActionStatuses.Unavailable;
    public string Message { get; set; } = string.Empty;
    public string MailId { get; set; } = string.Empty;

    public static OnlineMailActionResult Completed(string mailId) =>
        new()
        {
            Success = true,
            Status = OnlineMailActionStatuses.Completed,
            Message = "Mail action completed.",
            MailId = string.IsNullOrWhiteSpace(mailId) ? string.Empty : mailId.Trim(),
        };

    public static OnlineMailActionResult Unavailable(string message) =>
        new()
        {
            Success = false,
            Status = OnlineMailActionStatuses.Unavailable,
            Message = string.IsNullOrWhiteSpace(message) ? "Mail action failed." : message.Trim(),
        };
}

public sealed record OnlineAnnouncement
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string WorldviewId { get; set; } = string.Empty;
    public int Priority { get; set; }
    public DateTimeOffset? StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public IReadOnlyList<string> Tags { get; set; } = [];
    public Dictionary<string, string> Metadata { get; set; } = new(StringComparer.Ordinal);
}

public sealed record OnlineAnnouncementFeed
{
    public int SchemaVersion { get; set; } = 1;
    public string WorldviewId { get; set; } = string.Empty;
    // 纯数据：ServerTime 由 OnlineAnnouncementFeed.Empty(...) 的调用方用注入时钟显式赋值。
    public DateTimeOffset ServerTime { get; set; } = default;
    public IReadOnlyList<OnlineAnnouncement> Announcements { get; set; } = [];

    public static OnlineAnnouncementFeed Empty(string worldviewId = "", DateTimeOffset serverTime = default) =>
        new()
        {
            WorldviewId = string.IsNullOrWhiteSpace(worldviewId) ? string.Empty : worldviewId.Trim(),
            ServerTime = serverTime,
            Announcements = [],
        };
}

public sealed record OnlineBattleReportReceipt
{
    public int SchemaVersion { get; set; } = 1;
    public required string GuestId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string RunId { get; set; }
    public required string BattleId { get; set; }
    public string? EncounterId { get; set; }
    public string? ActivityId { get; set; }
    public required string WorldviewId { get; set; }
    public required string Outcome { get; set; }
    public DateTimeOffset AcceptedAt { get; set; }
    public bool Duplicate { get; set; }
}

public static class OnlineBattleReportSubmissionStatuses
{
    public const string Submitted = "submitted";
    public const string Unavailable = "unavailable";
    public const string Rejected = "rejected";
}

public sealed record OnlineBattleReportSubmissionResult
{
    public bool Accepted { get; set; }
    public string Status { get; set; } = OnlineBattleReportSubmissionStatuses.Unavailable;
    public string? ErrorCode { get; set; }
    public bool Duplicate => Receipt?.Duplicate == true;
    public bool IsRejected => Status == OnlineBattleReportSubmissionStatuses.Rejected;
    public bool IsRetryableFailure => !Accepted && !IsRejected;
    public string Message { get; set; } = string.Empty;
    public OnlineBattleReportReceipt? Receipt { get; set; }

    public static OnlineBattleReportSubmissionResult Submitted(OnlineBattleReportReceipt receipt) =>
        new()
        {
            Accepted = true,
            Status = OnlineBattleReportSubmissionStatuses.Submitted,
            Message = receipt.Duplicate ? "Battle report was already submitted." : "Battle report submitted.",
            Receipt = receipt,
        };

    public static OnlineBattleReportSubmissionResult Unavailable(string message) =>
        new()
        {
            Accepted = false,
            Status = OnlineBattleReportSubmissionStatuses.Unavailable,
            Message = message,
            Receipt = null,
        };

    public static OnlineBattleReportSubmissionResult Rejected(string errorCode, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        return new OnlineBattleReportSubmissionResult
        {
            Accepted = false,
            Status = OnlineBattleReportSubmissionStatuses.Rejected,
            ErrorCode = errorCode.Trim(),
            Message = string.IsNullOrWhiteSpace(message) ? "Online battle report was rejected." : message.Trim(),
            Receipt = null,
        };
    }
}

public static class OnlineBattleReportPayloadSources
{
    public const string Local = "local";
    public const string Activity = "activity";
}

public sealed record OnlineBattleReportPayload
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public required string IdempotencyKey { get; set; }
    public required string RunId { get; set; }
    public required string BattleId { get; set; }
    public string? EncounterId { get; set; }
    public string? ActivityId { get; set; }
    public required string PayloadSource { get; set; }
    public required string WorldviewId { get; set; }
    public required string Outcome { get; set; }
    public required string BattleSource { get; set; }
    public OnlineClockSnapshot StartedAt { get; set; } = OnlineClockSnapshot.Empty;
    public OnlineClockSnapshot CompletedAt { get; set; } = OnlineClockSnapshot.Empty;
    public IReadOnlyList<string> SelectedCharacterIds { get; set; } = [];
    public OnlineBattleSettlementPayload? Settlement { get; set; }
    public OnlineBattleProjectionPayload? Projection { get; set; }
    public OnlineBattleSessionPayload? Session { get; set; }
    public IReadOnlyList<long> EntryNumbers { get; set; } = [];
}

public sealed record OnlineClockSnapshot(
    int Year,
    int Month,
    int Day,
    string TimeSlot)
{
    public static OnlineClockSnapshot Empty { get; } = new(1, 1, 1, string.Empty);
}

public sealed record OnlineBattleSettlementPayload(
    int ExperiencePerMember,
    int Silver,
    int Gold,
    IReadOnlyList<OnlineBattleRewardDropPayload> Drops);

public sealed record OnlineBattleRewardDropPayload(
    string Kind,
    string ContentId,
    int Quantity,
    IReadOnlyList<OnlineBattleEquipmentAffixRollPayload> Rolls);

public sealed record OnlineBattleEquipmentAffixRollPayload(
    string Key,
    string Kind);

public sealed record OnlineBattleProjectionPayload(
    bool HasProjection,
    string? FlowType,
    string? FlowTargetId,
    string? JournalLog,
    int EffectCount);

public sealed record OnlineBattleSessionPayload(
    int GridWidth,
    int GridHeight,
    string Topology,
    long Tick,
    long ActionCount,
    int EventCount,
    int CommandCount,
    IReadOnlyList<OnlineBattleUnitSnapshotPayload> InitialUnits,
    IReadOnlyList<OnlineBattleUnitSnapshotPayload> FinalUnits,
    IReadOnlyList<OnlineBattleEventCountPayload> EventCounts,
    IReadOnlyList<OnlineBattleEventTracePayload> EventTrace,
    IReadOnlyList<OnlineBattleCommandTracePayload> CommandTrace,
    int RandomSeed = 0);

public sealed record OnlineBattleUnitSnapshotPayload(
    string UnitId,
    string CharacterId,
    string Name,
    int Team,
    OnlineBattleGridPositionPayload Position,
    string Facing,
    int MaxHp,
    int Hp,
    int MaxMp,
    int Mp,
    int Rage,
    bool IsAlive,
    double ActionGauge,
    IReadOnlyList<string> BuffIds);

public sealed record OnlineBattleEventCountPayload(
    string Kind,
    int Count);

public sealed record OnlineBattleEventTracePayload(
    int Index,
    string Kind,
    string UnitId,
    string? Detail,
    string? Timing,
    string? SkillId,
    string? SkillName,
    int? Damage,
    bool IsCritical,
    int? RestoredHp,
    int? RestoredMp);

public sealed record OnlineBattleCommandTracePayload(
    long Index,
    long Tick,
    long ActionSerial,
    string Kind,
    string UnitId,
    OnlineBattleGridPositionPayload? SourcePosition,
    OnlineBattleGridPositionPayload? TargetPosition,
    string? TargetUnitId,
    string? SkillId,
    string? ResolvedSkillId,
    string? ItemId,
    string? BattleObjectId,
    IReadOnlyList<OnlineBattleGridPositionPayload> Path,
    int EventStartIndex,
    int EventCount);

public sealed record OnlineBattleGridPositionPayload(int X, int Y);

public sealed class OnlineBattleReportPayloadBuilder
{
    private readonly GameSession _session;

    public OnlineBattleReportPayloadBuilder(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public OnlineBattleReportPayload Build(string runId, string? activityId = null) =>
        Build(_session.BattleReportService.GetReport(runId), activityId);

    public OnlineBattleReportPayload Build(BattleReport report, string? activityId = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        var normalizedActivityId = string.IsNullOrWhiteSpace(activityId) ? null : activityId.Trim();
        var worldviewId = string.IsNullOrWhiteSpace(_session.State.Adventure.WorldviewId)
            ? _session.WorldviewService.ActiveWorldviewId
            : _session.State.Adventure.WorldviewId;

        return new OnlineBattleReportPayload
        {
            IdempotencyKey = CreateIdempotencyKey(worldviewId, report.RunId, normalizedActivityId),
            RunId = report.RunId,
            BattleId = report.BattleId,
            EncounterId = report.EncounterId,
            ActivityId = normalizedActivityId,
            PayloadSource = normalizedActivityId is null
                ? OnlineBattleReportPayloadSources.Local
                : OnlineBattleReportPayloadSources.Activity,
            WorldviewId = worldviewId,
            Outcome = report.Outcome,
            BattleSource = report.Source,
            StartedAt = ToPayload(report.StartedAt),
            CompletedAt = ToPayload(report.CompletedAt),
            SelectedCharacterIds = report.SelectedCharacterIds.ToArray(),
            Settlement = report.Settlement is null ? null : ToPayload(report.Settlement),
            Projection = report.Projection is null ? null : ToPayload(report.Projection),
            Session = report.Session is null ? null : ToPayload(report.Session),
            EntryNumbers = report.Entries.Select(static entry => entry.EntryNumber).ToArray(),
        };
    }

    public static string CreateIdempotencyKey(
        string worldviewId,
        string runId,
        string? activityId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worldviewId);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        var normalizedWorldviewId = worldviewId.Trim();
        var normalizedRunId = runId.Trim();
        var normalizedActivityId = string.IsNullOrWhiteSpace(activityId)
            ? null
            : activityId.Trim();
        return normalizedActivityId is null
            ? $"{normalizedWorldviewId}:battle:{normalizedRunId}"
            : $"{normalizedWorldviewId}:activity:{normalizedActivityId}:battle:{normalizedRunId}";
    }

    private static OnlineClockSnapshot ToPayload(Game.Core.Persistence.ClockRecord clock) =>
        new(clock.Year, clock.Month, clock.Day, clock.TimeSlot.ToString());

    private static OnlineBattleSettlementPayload ToPayload(Game.Core.Model.BattleHistorySettlement settlement) =>
        new(
            settlement.ExperiencePerMember,
            settlement.Silver,
            settlement.Gold,
            settlement.Drops.Select(ToPayload).ToArray());

    private static OnlineBattleRewardDropPayload ToPayload(Game.Core.Model.BattleHistoryRewardDrop drop) =>
        new(
            drop.Kind,
            drop.ContentId,
            drop.Quantity,
            drop.Rolls.Select(static roll => new OnlineBattleEquipmentAffixRollPayload(roll.Key, roll.Kind)).ToArray());

    private static OnlineBattleProjectionPayload ToPayload(Game.Core.Model.BattleHistoryProjection projection) =>
        new(
            projection.HasProjection,
            projection.FlowType,
            projection.FlowTargetId,
            projection.JournalLog,
            projection.EffectCount);

    private static OnlineBattleSessionPayload ToPayload(Game.Core.Model.BattleHistorySessionSummary session) =>
        new(
            session.GridWidth,
            session.GridHeight,
            session.Topology,
            session.Tick,
            session.ActionCount,
            session.EventCount,
            session.CommandTrace.Count,
            session.InitialUnits.Select(ToPayload).ToArray(),
            session.FinalUnits.Select(ToPayload).ToArray(),
            session.EventCounts.Select(ToPayload).ToArray(),
            session.EventTrace.Select(ToPayload).ToArray(),
            session.CommandTrace.Select(ToPayload).ToArray(),
            session.RandomSeed);

    private static OnlineBattleUnitSnapshotPayload ToPayload(Game.Core.Model.BattleHistoryUnitSnapshot unit) =>
        new(
            unit.UnitId,
            unit.CharacterId,
            unit.Name,
            unit.Team,
            ToPayload(unit.Position),
            unit.Facing,
            unit.MaxHp,
            unit.Hp,
            unit.MaxMp,
            unit.Mp,
            unit.Rage,
            unit.IsAlive,
            unit.ActionGauge,
            unit.BuffIds.ToArray());

    private static OnlineBattleEventCountPayload ToPayload(Game.Core.Model.BattleHistoryEventCount count) =>
        new(count.Kind, count.Count);

    private static OnlineBattleEventTracePayload ToPayload(Game.Core.Model.BattleHistoryEventTrace trace) =>
        new(
            trace.Index,
            trace.Kind,
            trace.UnitId,
            trace.Detail,
            trace.Timing,
            trace.SkillId,
            trace.SkillName,
            trace.Damage,
            trace.IsCritical,
            trace.RestoredHp,
            trace.RestoredMp);

    private static OnlineBattleCommandTracePayload ToPayload(Game.Core.Model.BattleHistoryCommandTrace command) =>
        new(
            command.Index,
            command.Tick,
            command.ActionSerial,
            command.Kind,
            command.UnitId,
            command.SourcePosition is null ? null : ToPayload(command.SourcePosition.Value),
            command.TargetPosition is null ? null : ToPayload(command.TargetPosition.Value),
            command.TargetUnitId,
            command.SkillId,
            command.ResolvedSkillId,
            command.ItemId,
            command.BattleObjectId,
            command.Path.Select(ToPayload).ToArray(),
            command.EventStartIndex,
            command.EventCount);

    private static OnlineBattleGridPositionPayload ToPayload(Game.Core.Model.GridPosition position) =>
        new(position.X, position.Y);
}
