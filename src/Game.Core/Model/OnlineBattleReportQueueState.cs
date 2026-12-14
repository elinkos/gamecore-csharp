using Game.Core.Persistence;

namespace Game.Core.Model;

public static class OnlineBattleReportQueueStatuses
{
    public const string Pending = "pending";
    public const string Submitted = "submitted";
    public const string Failed = "failed";
    public const string Rejected = "rejected";
}

public sealed class OnlineBattleReportQueueState
{
    private readonly List<OnlineBattleReportQueueEntry> _entries = [];
    private long _nextEntryNumber = 1;

    public IReadOnlyList<OnlineBattleReportQueueEntry> Entries => _entries;

    public IReadOnlyList<OnlineBattleReportQueueEntry> PendingEntries =>
        _entries
            .Where(static entry => entry.Status is OnlineBattleReportQueueStatuses.Pending or OnlineBattleReportQueueStatuses.Failed)
            .OrderBy(static entry => entry.EntryNumber)
            .ToArray();

    public static OnlineBattleReportQueueState Restore(OnlineBattleReportQueueRecord? record)
    {
        var state = new OnlineBattleReportQueueState();
        if (record is null)
        {
            return state;
        }

        foreach (var entryRecord in record.Entries)
        {
            state._entries.Add(OnlineBattleReportQueueEntry.Restore(entryRecord));
        }

        var nextFromEntries = state._entries.Count == 0
            ? 1
            : state._entries.Max(static entry => entry.EntryNumber) + 1;
        state._nextEntryNumber = Math.Max(record.NextEntryNumber, nextFromEntries);
        return state;
    }

    public OnlineBattleReportQueueEntry Enqueue(
        string runId,
        string? activityId,
        string idempotencyKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);

        var normalizedRunId = runId.Trim();
        var normalizedActivityId = string.IsNullOrWhiteSpace(activityId) ? null : activityId.Trim();
        var normalizedIdempotencyKey = idempotencyKey.Trim();
        if (_entries.FirstOrDefault(entry => string.Equals(entry.IdempotencyKey, normalizedIdempotencyKey, StringComparison.Ordinal)) is { } existing)
        {
            return existing;
        }

        var entry = new OnlineBattleReportQueueEntry(
            _nextEntryNumber++,
            normalizedRunId,
            normalizedActivityId,
            normalizedIdempotencyKey,
            OnlineBattleReportQueueStatuses.Pending,
            attemptCount: 0,
            lastAttemptAtUtc: null,
            submittedAtUtc: null,
            lastError: null);
        _entries.Add(entry);
        return entry;
    }

    public void MarkSubmitted(
        long entryNumber,
        DateTimeOffset submittedAtUtc,
        bool duplicate)
    {
        var entry = GetEntry(entryNumber);
        entry.MarkSubmitted(submittedAtUtc, duplicate);
    }

    public void MarkFailed(
        long entryNumber,
        DateTimeOffset attemptedAtUtc,
        string error)
    {
        var entry = GetEntry(entryNumber);
        entry.MarkFailed(attemptedAtUtc, error);
    }

    public void MarkRejected(
        long entryNumber,
        DateTimeOffset attemptedAtUtc,
        string error)
    {
        var entry = GetEntry(entryNumber);
        entry.MarkRejected(attemptedAtUtc, error);
    }

    public OnlineBattleReportQueueRecord ToRecord() =>
        new(_entries.Select(static entry => entry.ToRecord()).ToArray(), _nextEntryNumber);

    private OnlineBattleReportQueueEntry GetEntry(long entryNumber) =>
        _entries.FirstOrDefault(entry => entry.EntryNumber == entryNumber)
        ?? throw new InvalidOperationException($"Online battle report queue entry '{entryNumber}' was not found.");
}

public sealed class OnlineBattleReportQueueEntry
{
    public OnlineBattleReportQueueEntry(
        long entryNumber,
        string runId,
        string? activityId,
        string idempotencyKey,
        string status,
        int attemptCount,
        DateTimeOffset? lastAttemptAtUtc,
        DateTimeOffset? submittedAtUtc,
        string? lastError)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entryNumber, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        ArgumentOutOfRangeException.ThrowIfNegative(attemptCount);

        EntryNumber = entryNumber;
        RunId = runId.Trim();
        ActivityId = string.IsNullOrWhiteSpace(activityId) ? null : activityId.Trim();
        IdempotencyKey = idempotencyKey.Trim();
        Status = NormalizeStatus(status);
        AttemptCount = attemptCount;
        LastAttemptAtUtc = lastAttemptAtUtc;
        SubmittedAtUtc = submittedAtUtc;
        LastError = string.IsNullOrWhiteSpace(lastError) ? null : lastError.Trim();
    }

    public long EntryNumber { get; }

    public string RunId { get; }

    public string? ActivityId { get; }

    public string IdempotencyKey { get; }

    public string Status { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTimeOffset? LastAttemptAtUtc { get; private set; }

    public DateTimeOffset? SubmittedAtUtc { get; private set; }

    public string? LastError { get; private set; }

    public static OnlineBattleReportQueueEntry Restore(OnlineBattleReportQueueEntryRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new OnlineBattleReportQueueEntry(
            record.EntryNumber,
            record.RunId,
            record.ActivityId,
            record.IdempotencyKey,
            record.Status,
            record.AttemptCount,
            record.LastAttemptAtUtc,
            record.SubmittedAtUtc,
            record.LastError);
    }

    public void MarkSubmitted(DateTimeOffset submittedAtUtc, bool duplicate)
    {
        AttemptCount++;
        LastAttemptAtUtc = submittedAtUtc;
        SubmittedAtUtc = submittedAtUtc;
        Status = OnlineBattleReportQueueStatuses.Submitted;
        LastError = duplicate ? "duplicate" : null;
    }

    public void MarkFailed(DateTimeOffset attemptedAtUtc, string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        AttemptCount++;
        LastAttemptAtUtc = attemptedAtUtc;
        Status = OnlineBattleReportQueueStatuses.Failed;
        LastError = error.Trim();
    }

    public void MarkRejected(DateTimeOffset attemptedAtUtc, string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        AttemptCount++;
        LastAttemptAtUtc = attemptedAtUtc;
        SubmittedAtUtc = null;
        Status = OnlineBattleReportQueueStatuses.Rejected;
        LastError = error.Trim();
    }

    public OnlineBattleReportQueueEntryRecord ToRecord() =>
        new(
            EntryNumber,
            RunId,
            ActivityId,
            IdempotencyKey,
            Status,
            AttemptCount,
            LastAttemptAtUtc,
            SubmittedAtUtc,
            LastError);

    private static string NormalizeStatus(string status)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        var normalized = status.Trim();
        return normalized switch
        {
            OnlineBattleReportQueueStatuses.Pending or
            OnlineBattleReportQueueStatuses.Submitted or
            OnlineBattleReportQueueStatuses.Failed or
            OnlineBattleReportQueueStatuses.Rejected => normalized,
            _ => throw new InvalidOperationException($"Unsupported online battle report queue status '{status}'."),
        };
    }
}
