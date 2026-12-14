namespace Game.Application;

public sealed record GmtoolTask(
    int Id,
    string TaskId,
    string Name,
    string Description,
    string Category,
    string TriggerEvent,
    string TriggerConditionsJson,
    string CompletionConditionsJson,
    int MaxProgress,
    string RewardsJson,
    int SortOrder,
    bool IsActive,
    DateTimeOffset? StartTime,
    DateTimeOffset? EndTime);

public sealed record GmtoolTaskProgress(
    int Id,
    int PlayerId,
    string TaskId,
    int CurrentProgress,
    string Status,
    DateTimeOffset? ClaimedAt,
    string? CycleKey,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record GmtoolTaskPage(
    IReadOnlyList<GmtoolTask> Items,
    long Total,
    int Page,
    int PageSize);

public sealed record GmtoolEventResult(bool Success, string Message);

public sealed record GmtoolClaimResult(bool Success, string Message);
