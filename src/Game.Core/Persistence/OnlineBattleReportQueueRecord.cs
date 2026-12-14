namespace Game.Core.Persistence;

public sealed record OnlineBattleReportQueueRecord(
    IReadOnlyList<OnlineBattleReportQueueEntryRecord> Entries,
    long NextEntryNumber);

public sealed record OnlineBattleReportQueueEntryRecord(
    long EntryNumber,
    string RunId,
    string? ActivityId,
    string IdempotencyKey,
    string Status,
    int AttemptCount,
    DateTimeOffset? LastAttemptAtUtc,
    DateTimeOffset? SubmittedAtUtc,
    string? LastError);
